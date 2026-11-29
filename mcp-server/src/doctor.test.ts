import test from "node:test";
import assert from "node:assert/strict";
import { mkdtemp, mkdir, rm, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { tmpdir } from "node:os";
import { SHARED_VERSION } from "./compat.js";
import { buildDoctorReport } from "./doctor.js";

// The bridge package must carry the server's own version for alignment checks
// to pass; the fixture follows the server instead of a hardcoded release.
const MISMATCHED_VERSION = "0.0.1";

async function makeProject(verifyVersion = SHARED_VERSION) {
  const root = await mkdtemp(join(tmpdir(), "seokh-uomcp-doctor-"));
  const packages = join(root, "Packages");
  await mkdir(join(root, "ProjectSettings"), { recursive: true });
  await mkdir(join(root, "Library"), { recursive: true });
  await mkdir(join(packages, "com.seokh1213.unity-open-mcp-bridge"), {
    recursive: true,
  });
  await mkdir(join(packages, "com.seokh1213.unity-open-mcp-verify"), {
    recursive: true,
  });
  await writeFile(join(root, "ProjectSettings/ProjectVersion.txt"),
    "m_EditorVersion: 6000.5.2f1\n");
  await writeFile(join(packages, "manifest.json"), JSON.stringify({
    dependencies: {
      "com.seokh1213.unity-open-mcp-bridge":
        "file:com.seokh1213.unity-open-mcp-bridge",
      "com.seokh1213.unity-open-mcp-verify":
        "file:com.seokh1213.unity-open-mcp-verify",
    },
  }));
  await writeFile(join(
    packages, "com.seokh1213.unity-open-mcp-bridge/package.json"),
  JSON.stringify({ version: SHARED_VERSION }));
  await writeFile(join(
    packages, "com.seokh1213.unity-open-mcp-verify/package.json"),
  JSON.stringify({ version: verifyVersion }));
  return root;
}

test("doctor validates an aligned private project while bridge is offline", async () => {
  const root = await makeProject();
  try {
    const report = await buildDoctorReport({
      projectPath: root,
      port: 23456,
      bridge: { reachable: false },
    });
    assert.equal(report.status, "warning");
    assert.equal(report.counts.fail, 0);
    assert.ok(report.checks.some((check) =>
      check.id === "package_alignment" && check.status === "pass"));
    assert.ok(report.checks.some((check) =>
      check.id === "live_bridge" && check.status === "warn"));
  } finally {
    await rm(root, { recursive: true, force: true });
  }
});

test("doctor fails when bridge and verify package versions differ", async () => {
  const root = await makeProject(MISMATCHED_VERSION);
  try {
    const report = await buildDoctorReport({
      projectPath: root,
      port: 23456,
      bridge: {
        reachable: true,
        connected: true,
        compiling: false,
        bridgeVersion: SHARED_VERSION,
      },
    });
    assert.equal(report.status, "error");
    assert.ok(report.checks.some((check) =>
      check.id === "package_alignment" && check.status === "fail"));
  } finally {
    await rm(root, { recursive: true, force: true });
  }
});

test("doctor detects two package-ID families installed at once", async () => {
  const root = await makeProject();
  try {
    const manifestPath = join(root, "Packages/manifest.json");
    await writeFile(manifestPath, JSON.stringify({
      dependencies: {
        "com.seokh1213.unity-open-mcp-bridge":
          "file:com.seokh1213.unity-open-mcp-bridge",
        "com.seokh1213.unity-open-mcp-verify":
          "file:com.seokh1213.unity-open-mcp-verify",
        "com.alexeyperov.unity-open-mcp-bridge": "0.9.0",
      },
    }));
    const report = await buildDoctorReport({
      projectPath: root,
      port: 23456,
      bridge: { reachable: false },
    });
    assert.ok(report.checks.some((check) =>
      check.id === "package_identity" && check.status === "fail"));
  } finally {
    await rm(root, { recursive: true, force: true });
  }
});

test("doctor resolves the upstream package IDs", async () => {
  const root = await makeProject();
  try {
    const manifestPath = join(root, "Packages/manifest.json");
    await writeFile(manifestPath, JSON.stringify({
      dependencies: {
        "com.alexeyperov.unity-open-mcp-bridge":
          "file:/tmp/unity-open-mcp/packages/bridge",
        "com.alexeyperov.unity-open-mcp-verify":
          "file:/tmp/unity-open-mcp/packages/verify",
      },
    }));
    const report = await buildDoctorReport({
      projectPath: root,
      port: 23456,
      bridge: { reachable: false },
    });
    assert.equal(report.packages.bridge.id, "com.alexeyperov.unity-open-mcp-bridge");
    assert.equal(report.packages.verify.id, "com.alexeyperov.unity-open-mcp-verify");
    assert.ok(report.checks.some((check) =>
      check.id === "package_identity" && check.status === "pass"));
  } finally {
    await rm(root, { recursive: true, force: true });
  }
});
