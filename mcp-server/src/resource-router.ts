import { readFile, stat } from "node:fs/promises";
import { resolve } from "node:path";
import type { ReadResourceResult } from "@modelcontextprotocol/sdk/types.js";
import type { LiveClient } from "./live-client.js";
import type { PingCache } from "./ping-cache.js";
import { TOOL_GROUPS, DEFAULT_ENABLED_GROUPS } from "./capabilities/tool-groups.js";
import { findResourceRoute } from "./bridge-catalog.js";
import { buildDoctorReport } from "./doctor.js";
import { ALL_PROMPTS } from "./prompts/index.js";
import { OutputStore } from "./output-store.js";

const DEFAULT_BASELINE_PATH = "CI/unity-open-mcp-baseline.json";

export interface ResourceHandlerDeps {
  live: LiveClient;
  pingCache: PingCache;
  projectPath: string;
  port: number;
}

interface BaselineFileData {
  schemaVersion: number;
  platformProfile: string;
  summary: { error: number; warn: number; info: number };
}

interface ParsedBaseline {
  asOf: string;
  schemaVersion: number;
  platformProfile: string;
  summary: { error: number; warn: number; info: number };
}

function toTextResource(
  uri: string,
  json: unknown,
): ReadResourceResult {
  return {
    contents: [
      {
        uri,
        mimeType: "application/json",
        text: JSON.stringify(json),
      },
    ],
  };
}

function noDataSummary() {
  return {
    status: "no_data" as const,
    asOf: null,
    summary: null,
    nextStep:
      "Run unity_open_mcp_scan_paths or a gated mutation to populate the cache.",
  };
}

async function readBaselineFile(
  filePath: string,
): Promise<ParsedBaseline | null> {
  let content: string;
  try {
    content = await readFile(filePath, "utf-8");
  } catch {
    return null;
  }

  let data: BaselineFileData;
  try {
    data = JSON.parse(content) as BaselineFileData;
  } catch {
    return null;
  }

  let mtime: Date;
  try {
    const s = await stat(filePath);
    mtime = s.mtime;
  } catch {
    return null;
  }

  return {
    asOf: mtime.toISOString(),
    schemaVersion: data.schemaVersion,
    platformProfile: data.platformProfile,
    summary: data.summary,
  };
}

export async function handleHealthSummary(
  deps: ResourceHandlerDeps,
): Promise<ReadResourceResult> {
  const json = await deps.live.readResource("unity-open-mcp://health/summary");
  return toTextResource("unity-open-mcp://health/summary", json);
}

export function handleHealthBaseline(
  deps: ResourceHandlerDeps,
): Promise<ReadResourceResult> {
  return (async () => {
    const baselinePath = resolve(deps.projectPath, DEFAULT_BASELINE_PATH);
    const parsed = await readBaselineFile(baselinePath);

    if (parsed === null) {
      return toTextResource("unity-open-mcp://health/baseline", {
        status: "no_baseline",
        asOf: null,
        baselinePath: DEFAULT_BASELINE_PATH,
        nextStep: "Run unity_open_mcp_baseline_create.",
      });
    }

    return toTextResource("unity-open-mcp://health/baseline", {
      status: "ok",
      asOf: parsed.asOf,
      baselinePath: DEFAULT_BASELINE_PATH,
      schemaVersion: parsed.schemaVersion,
      platformProfile: parsed.platformProfile,
      summary: parsed.summary,
    });
  })();
}

export function handleBridgeStatus(
  deps: ResourceHandlerDeps,
): ReadResourceResult {
  const snapshot = deps.pingCache.get();

  if (!snapshot) {
    return toTextResource("unity-open-mcp://bridge/status", {
      status: "no_data",
      asOf: null,
      connected: false,
    });
  }

  return toTextResource("unity-open-mcp://bridge/status", {
    status: "ok",
    asOf: snapshot.asOf,
    connected: snapshot.connected,
    projectPath: snapshot.projectPath,
    bridgePort: deps.port,
    compiling: snapshot.compiling,
    isPlaying: snapshot.isPlaying,
  });
}

// M18 Plan 2 / T18.2.3 — static tool-group catalog resource. Returns the
// catalog entries with default-enabled flags; for compiled-state availability
// and tool rosters, call unity_open_mcp_capabilities; for session activation
// state, call unity_open_mcp_manage_tools(list_groups).
export function handleToolGroups(): ReadResourceResult {
  return toTextResource("unity-open-mcp://tool-groups", {
    status: "ok",
    groups: TOOL_GROUPS.map((g) => ({
      id: g.id,
      description: g.description,
      defaultEnabled: g.defaultEnabled,
      domainDefine: g.domainDefine ?? null,
      unityPackage: g.unityPackage ?? null,
    })),
    defaultEnabledGroups: Array.from(DEFAULT_ENABLED_GROUPS).sort(),
    usageHint:
      "Call unity_open_mcp_manage_tools(action=\"list_groups\") for session " +
      "activation state and compiled-state availability; call " +
      "unity_open_mcp_capabilities for the full tool roster per group.",
  });
}

export async function handleDoctorReport(
  deps: ResourceHandlerDeps,
): Promise<ReadResourceResult> {
  const snapshot = deps.pingCache.get();
  const report = await buildDoctorReport({
    projectPath: deps.projectPath,
    port: deps.port,
    bridge: snapshot
      ? {
          reachable: true,
          connected: snapshot.connected,
          compiling: snapshot.compiling,
          bridgeVersion: snapshot.bridgeVersion,
          unityVersion: snapshot.unityVersion,
        }
      : { reachable: false },
  });
  return toTextResource("unity-open-mcp://diagnostics/doctor", report);
}

export function handleRecipes(): ReadResourceResult {
  return toTextResource("unity-open-mcp://recipes", {
    status: "ok",
    recipes: ALL_PROMPTS,
    usageHint:
      "Call prompts/get with one recipe name and its arguments to render the workflow.",
  });
}

export async function handleProjectPackages(
  deps: ResourceHandlerDeps,
): Promise<ReadResourceResult> {
  const manifestPath = resolve(deps.projectPath, "Packages/manifest.json");
  const versionPath = resolve(
    deps.projectPath, "ProjectSettings/ProjectVersion.txt");
  let manifest: { dependencies?: Record<string, string> } | null = null;
  let unityVersion: string | null = null;
  try {
    manifest = JSON.parse(await readFile(manifestPath, "utf-8")) as {
      dependencies?: Record<string, string>;
    };
  } catch {
    manifest = null;
  }
  try {
    const versionText = await readFile(versionPath, "utf-8");
    unityVersion = /^m_EditorVersion:\s*(\S+)/m.exec(versionText)?.[1] ?? null;
  } catch {
    unityVersion = null;
  }
  const dependencies = manifest?.dependencies ?? null;
  return toTextResource("unity-open-mcp://project/packages", {
    status: manifest ? "ok" : "no_data",
    unityVersion,
    manifestPath: "Packages/manifest.json",
    dependencyCount: dependencies ? Object.keys(dependencies).length : 0,
    dependencies,
    privatePackages: dependencies
      ? {
          bridge: dependencies["com.seokh1213.unity-open-mcp-bridge"] ?? null,
          verify: dependencies["com.seokh1213.unity-open-mcp-verify"] ?? null,
        }
      : null,
  });
}

export async function handleRecentOutputs(
  deps: ResourceHandlerDeps,
): Promise<ReadResourceResult> {
  const outputs = await new OutputStore(deps.projectPath).list(20);
  return toTextResource("unity-open-mcp://outputs/recent", {
    status: "ok",
    count: outputs.length,
    outputs,
    usageHint:
      "Call unity_open_mcp_output_read with an output id to retrieve a bounded chunk.",
  });
}

export class ResourceRouter {
  private deps: ResourceHandlerDeps;

  constructor(deps: ResourceHandlerDeps) {
    this.deps = deps;
  }

  async read(uri: string): Promise<ReadResourceResult> {
    switch (uri) {
      case "unity-open-mcp://health/summary":
        return handleHealthSummary(this.deps);
      case "unity-open-mcp://health/baseline":
        return handleHealthBaseline(this.deps);
      case "unity-open-mcp://bridge/status":
        return handleBridgeStatus(this.deps);
      case "unity-open-mcp://tool-groups":
        return handleToolGroups();
      case "unity-open-mcp://diagnostics/doctor":
        return handleDoctorReport(this.deps);
      case "unity-open-mcp://recipes":
        return handleRecipes();
      case "unity-open-mcp://project/packages":
        return handleProjectPackages(this.deps);
      case "unity-open-mcp://outputs/recent":
        return handleRecentOutputs(this.deps);
      default:
        return this.readBridgeResource(uri);
    }
  }

  private async readBridgeResource(uri: string): Promise<ReadResourceResult> {
    let definitions;
    try {
      definitions = await this.deps.live.listBridgeResources();
    } catch {
      definitions = null;
    }
    const route = findResourceRoute(uri, definitions ?? []);
    if (!route) {
      return toTextResource(uri, {
        status: "no_data",
        error: `Unknown resource URI: ${uri}`,
      });
    }

    const result = await this.deps.live.readBridgeResource(route);
    if (!result) {
      return toTextResource(uri, {
        status: "no_data",
        error: `Bridge resource unavailable: ${uri}`,
      });
    }

    return {
      contents: [{
        uri,
        mimeType: result.mimeType ?? "text/plain",
        text: result.text,
      }],
    };
  }
}

export { DEFAULT_BASELINE_PATH, noDataSummary };
