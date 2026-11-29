import { access, readFile, readdir } from "node:fs/promises";
import { constants as fsConstants } from "node:fs";
import { dirname, isAbsolute, resolve } from "node:path";
import { checkBridgeCompat, SHARED_VERSION } from "./compat.js";

// The package IDs this checkout can be installed under. The fork uses the
// upstream IDs so a project keeps one identity; the older com.seokh1213 IDs
// stay recognised so a project migrating from an older checkout still
// diagnoses. Only ONE family may be declared — two bridges means every tool
// is defined twice.
const BRIDGE_PACKAGE_IDS = [
  "com.alexeyperov.unity-open-mcp-bridge",
  "com.seokh1213.unity-open-mcp-bridge",
];
const VERIFY_PACKAGE_IDS = [
  "com.alexeyperov.unity-open-mcp-verify",
  "com.seokh1213.unity-open-mcp-verify",
];

export type DoctorCheckStatus = "pass" | "warn" | "fail";

export interface DoctorCheck {
  id: string;
  status: DoctorCheckStatus;
  message: string;
  repair?: string;
}

export interface DoctorBridgeSignal {
  reachable: boolean;
  connected?: boolean | null;
  compiling?: boolean | null;
  bridgeVersion?: string | null;
  unityVersion?: string | null;
}

export interface DoctorOptions {
  projectPath: string;
  port: number;
  authTokenDiscovered?: boolean;
  bridge?: DoctorBridgeSignal | null;
}

interface PackageInfo {
  id: string;
  declared: string | null;
  resolvedVersion: string | null;
  packagePath: string | null;
  embedded: boolean;
}

interface PackageManifest {
  dependencies?: Record<string, string>;
}

interface PackageLock {
  dependencies?: Record<string, { version?: string }>;
}

export async function buildDoctorReport(options: DoctorOptions) {
  const projectPath = resolve(options.projectPath);
  const checks: DoctorCheck[] = [];
  const manifestPath = resolve(projectPath, "Packages/manifest.json");
  const lockPath = resolve(projectPath, "Packages/packages-lock.json");
  const manifest = await readJson<PackageManifest>(manifestPath);
  const packageLock = await readJson<PackageLock>(lockPath);

  if (manifest) {
    checks.push(pass("project_layout", "Unity package manifest is readable."));
  } else {
    checks.push(fail(
      "project_layout",
      "Packages/manifest.json is missing or invalid.",
      "Pass the Unity project root with --project or UNITY_PROJECT_PATH.",
    ));
  }

  checks.push(await checkWritableProject(projectPath));
  const unityVersion = await readUnityVersion(projectPath);
  checks.push(checkUnityVersion(unityVersion));

  const installed = await installedPackages(projectPath, manifest);
  const bridgePackage = await resolvePackageInfo(
    projectPath, manifest, packageLock,
    declaredId(BRIDGE_PACKAGE_IDS, manifest, installed.names), installed);
  const verifyPackage = await resolvePackageInfo(
    projectPath, manifest, packageLock,
    declaredId(VERIFY_PACKAGE_IDS, manifest, installed.names), installed);
  checks.push(checkRequiredPackage(bridgePackage, "bridge_package"));
  checks.push(checkRequiredPackage(verifyPackage, "verify_package"));
  checks.push(checkDuplicatePackageFamily(manifest, installed.names));

  checks.push(checkPackageAlignment(bridgePackage, verifyPackage));
  checks.push(checkServerAlignment(bridgePackage));
  checks.push(checkBridgeSignal(options.bridge));
  checks.push(checkLiveBridgeVersion(options.bridge));

  const counts = checks.reduce(
    (result, check) => ({ ...result, [check.status]: result[check.status] + 1 }),
    { pass: 0, warn: 0, fail: 0 },
  );
  const status = counts.fail > 0 ? "error" : counts.warn > 0 ? "warning" : "ok";

  return {
    status,
    checkedAt: new Date().toISOString(),
    projectPath,
    serverVersion: SHARED_VERSION,
    port: options.port,
    authTokenDiscovered: options.authTokenDiscovered ?? null,
    unityVersion,
    packages: {
      bridge: bridgePackage,
      verify: verifyPackage,
    },
    bridge: options.bridge ?? { reachable: false },
    counts,
    checks,
    nextSteps: checks
      .filter((check) => check.status !== "pass" && check.repair)
      .map((check) => ({ check: check.id, action: check.repair })),
  };
}

function declaredId(
  ids: readonly string[],
  manifest: PackageManifest | null,
  onDisk?: Set<string>,
): string {
  return ids.find((id) => manifest?.dependencies?.[id] !== undefined)
    // An embedded package needs no manifest entry; use the family that is
    // actually on disk so the required-package check agrees with
    // package_identity instead of reporting the other family as missing.
    ?? ids.find((id) => onDisk?.has(id))
    ?? ids[0]!;
}

function checkDuplicatePackageFamily(
  manifest: PackageManifest | null,
  onDisk: Set<string>,
): DoctorCheck {
  const duplicated: string[] = [];
  for (const family of [BRIDGE_PACKAGE_IDS, VERIFY_PACKAGE_IDS]) {
    // Unity loads Packages/<id>/ as an embedded package without any manifest
    // entry, so the installed set must include what is on disk or a vendored
    // second copy stays invisible.
    const installed = family.filter(
      (id) => manifest?.dependencies?.[id] !== undefined || onDisk.has(id),
    );
    if (installed.length > 1) duplicated.push(installed.join(" + "));
  }
  return duplicated.length === 0
    ? pass("package_identity", "Exactly one package-ID family is installed.")
    : fail(
      "package_identity",
      `Two package-ID families are installed: ${duplicated.join("; ")}.`,
      "Keep one family (the upstream com.alexeyperov.* IDs) and remove the other; " +
        "both define the same tools.",
    );
}

// Every package that Unity will actually load: manifest entries plus embedded
// Packages/<dir>/package.json names.
interface InstalledPackages {
  names: Set<string>;
  /** package.json name (or folder name as fallback) -> package directory. */
  paths: Map<string, string>;
}

async function installedPackages(
  projectPath: string,
  manifest: PackageManifest | null,
): Promise<InstalledPackages> {
  const names = new Set(Object.keys(manifest?.dependencies ?? {}));
  const paths = new Map<string, string>();
  try {
    const packages = resolve(projectPath, "Packages");
    for (const entry of await readdir(packages, { withFileTypes: true })) {
      // A symlinked checkout is still a package Unity loads; readdir reports
      // a link as a link, not a directory, so accept both.
      if (!entry.isDirectory() && !entry.isSymbolicLink()) continue;
      const directory = resolve(packages, entry.name);
      const json = await readJson<{ name?: string }>(
        resolve(directory, "package.json"));
      // The folder name is the fallback: a broken embedded copy without a
      // package.json name is still a second copy Unity will try to load.
      const name = json?.name ?? entry.name;
      names.add(name);
      if (!paths.has(name)) paths.set(name, directory);
    }
  } catch {
    // No Packages directory: the manifest set is all there is.
  }
  return { names, paths };
}

async function resolvePackageInfo(
  projectPath: string,
  manifest: PackageManifest | null,
  packageLock: PackageLock | null,
  id: string,
  installed?: InstalledPackages,
): Promise<PackageInfo> {
  const declared = manifest?.dependencies?.[id] ?? null;
  const candidates: string[] = [];
  const embedded = resolve(projectPath, "Packages", id);
  candidates.push(embedded);
  // The on-disk directory may not be named after the package (a vendored copy
  // can sit in Packages/bridge with name com.alexeyperov...); follow the name
  // found in package.json as well.
  const onDisk = installed?.paths.get(id);
  if (onDisk && onDisk !== embedded) candidates.push(onDisk);
  if (declared?.startsWith("file:")) {
    const raw = declared.slice("file:".length);
    candidates.unshift(isAbsolute(raw)
      ? raw
      : resolve(dirname(resolve(projectPath, "Packages/manifest.json")), raw));
  }

  for (const packagePath of candidates) {
    const packageJson = await readJson<{ version?: string }>(
      resolve(packagePath, "package.json"));
    if (packageJson?.version) {
      return {
        id,
        declared,
        resolvedVersion: packageJson.version,
        packagePath,
        // An embedded Packages/<id> directory needs no manifest entry; Unity
        // still loads it, so it is a valid install.
        embedded: packagePath === embedded || packagePath === onDisk,
      };
    }
  }

  const locked = packageLock?.dependencies?.[id]?.version;
  const resolvedVersion = locked && /^\d+\.\d+\.\d+/.test(locked)
    ? locked
    : declared && /^\d+\.\d+\.\d+/.test(declared)
      ? declared
      : null;
  return {
    id,
    declared,
    resolvedVersion,
    packagePath: null,
    embedded: false,
  };
}

function checkRequiredPackage(info: PackageInfo, checkId: string): DoctorCheck {
  if (!info.declared && !info.embedded) {
    return fail(
      checkId,
      `${info.id} is not declared in Packages/manifest.json.`,
      `Add ${info.id} from the same custom checkout and version as the server.`,
    );
  }
  if (!info.resolvedVersion) {
    return warn(
      checkId,
      `${info.id} is declared as '${info.declared}', but its version could not be resolved.`,
      "Let Unity finish package resolution, then rerun doctor.",
    );
  }
  return pass(checkId, `${info.id} ${info.resolvedVersion} is resolved.`);
}

function checkPackageAlignment(bridge: PackageInfo, verify: PackageInfo): DoctorCheck {
  if (!bridge.resolvedVersion || !verify.resolvedVersion) {
    return warn(
      "package_alignment",
      "Bridge/verify version alignment could not be proven.",
      "Resolve both custom packages and rerun doctor.",
    );
  }
  return bridge.resolvedVersion === verify.resolvedVersion
    ? pass("package_alignment",
      `Bridge and verify versions match at ${bridge.resolvedVersion}.`)
    : fail(
      "package_alignment",
      `Bridge ${bridge.resolvedVersion} and verify ${verify.resolvedVersion} do not match.`,
      "Point both packages at the same custom release or local checkout.",
    );
}

function checkServerAlignment(bridge: PackageInfo): DoctorCheck {
  if (!bridge.resolvedVersion) {
    return warn(
      "server_alignment",
      "Server/bridge version alignment could not be proven.",
      "Resolve the bridge package and rerun doctor.",
    );
  }
  const compat = checkBridgeCompat(bridge.resolvedVersion);
  if (!compat.ok) {
    return fail("server_alignment", compat.message,
      `Use the MCP server build that matches bridge ${bridge.resolvedVersion}.`);
  }
  return compat.message
    ? warn("server_alignment", compat.message,
      "Align the server and custom Unity packages to the exact same patch version.")
    : pass("server_alignment", `Server and package versions match at ${SHARED_VERSION}.`);
}

function checkBridgeSignal(signal?: DoctorBridgeSignal | null): DoctorCheck {
  if (!signal?.reachable) {
    return warn(
      "live_bridge",
      "The live Unity bridge is not reachable; disk checks still completed.",
      "Open the project in Unity, start the bridge, and rerun doctor.",
    );
  }
  if (signal.compiling) {
    return warn("live_bridge", "Unity is compiling.",
      "Wait for compilation to finish, then rerun doctor.");
  }
  if (signal.connected === false) {
    return warn("live_bridge", "Bridge listener is reachable but not connected.",
      "Open the bridge window and start/reconnect the session.");
  }
  return pass("live_bridge", "Live Unity bridge is reachable and idle.");
}

function checkLiveBridgeVersion(signal?: DoctorBridgeSignal | null): DoctorCheck {
  if (!signal?.bridgeVersion) {
    return warn("live_bridge_version", "Live bridge version is unavailable.",
      "Start the bridge and rerun doctor to verify runtime compatibility.");
  }
  const compat = checkBridgeCompat(signal.bridgeVersion);
  if (!compat.ok) {
    return fail("live_bridge_version", compat.message,
      `Restart Unity with bridge ${SHARED_VERSION}, matching this server.`);
  }
  return compat.message
    ? warn("live_bridge_version", compat.message,
      "Restart with exactly matched server and bridge patch versions.")
    : pass("live_bridge_version", `Running bridge matches server ${SHARED_VERSION}.`);
}

async function checkWritableProject(projectPath: string): Promise<DoctorCheck> {
  try {
    await access(resolve(projectPath, "Library"), fsConstants.W_OK);
    return pass("library_writable", "Project Library directory is writable.");
  } catch {
    try {
      await access(projectPath, fsConstants.W_OK);
      return warn("library_writable",
        "Library does not exist yet, but the project root is writable.",
        "Open the project once in Unity so Library can be created.");
    } catch {
      return fail("library_writable", "Project output directories are not writable.",
        "Fix filesystem permissions before starting the bridge.");
    }
  }
}

async function readUnityVersion(projectPath: string): Promise<string | null> {
  try {
    const text = await readFile(resolve(
      projectPath, "ProjectSettings/ProjectVersion.txt"), "utf-8");
    return /^m_EditorVersion:\s*(\S+)/m.exec(text)?.[1] ?? null;
  } catch {
    return null;
  }
}

function checkUnityVersion(version: string | null): DoctorCheck {
  if (!version) {
    return fail("unity_version", "Unity editor version could not be read.",
      "Restore ProjectSettings/ProjectVersion.txt.");
  }
  const match = /^(\d+)\.(\d+)/.exec(version);
  const supported = match !== null
    && (Number(match[1]) > 2022
      || (Number(match[1]) === 2022 && Number(match[2]) >= 3));
  return supported
    ? pass("unity_version", `Unity ${version} is supported.`)
    : fail("unity_version", `Unity ${version} is below the 2022.3 minimum.`,
      "Upgrade the project to Unity 2022.3 LTS or Unity 6.");
}

async function readJson<T>(path: string): Promise<T | null> {
  try {
    return JSON.parse(await readFile(path, "utf-8")) as T;
  } catch {
    return null;
  }
}

function pass(id: string, message: string): DoctorCheck {
  return { id, status: "pass", message };
}

function warn(id: string, message: string, repair?: string): DoctorCheck {
  return { id, status: "warn", message, ...(repair ? { repair } : {}) };
}

function fail(id: string, message: string, repair: string): DoctorCheck {
  return { id, status: "fail", message, repair };
}
