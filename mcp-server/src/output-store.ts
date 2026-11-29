import { randomUUID } from "node:crypto";
import { access, mkdir, readFile, readdir, rm, stat, writeFile } from "node:fs/promises";
import { join } from "node:path";
import type { CallToolResult } from "@modelcontextprotocol/sdk/types.js";

const OUTPUT_DIRECTORY = "Library/SeokhUnityOpenMCP/Outputs";
const MAX_OUTPUT_BYTES = 16 * 1024 * 1024;
const MAX_OUTPUT_ENTRIES = 200;
const MAX_OUTPUT_TOTAL_BYTES = 512 * 1024 * 1024;
const DEFAULT_READ_CHARS = 32_768;
const MAX_READ_CHARS = 131_072;
const OUTPUT_ID_PATTERN = /^[0-9a-f]{8}-[0-9a-f-]{27}$/;

export const CAPTURABLE_OUTPUT_TOOLS = [
  "unity_open_mcp_csharp_query",
  "unity_open_mcp_component_get",
  "unity_open_mcp_editor_status",
  "unity_open_mcp_gameobject_find",
  "unity_open_mcp_object_get_data",
  "unity_open_mcp_package_list",
  "unity_open_mcp_read_asset",
  "unity_open_mcp_scene_get_data",
  "unity_open_mcp_scene_list_opened",
  "unity_open_mcp_selection_get",
  "unity_open_mcp_shader_graph_open",
  "unity_open_mcp_vfx_open",
  "unity_senses_capture_inline",
  "unity_senses_profiler_capture_frame",
  "unity_senses_read_console",
  "unity_senses_screenshot",
  "unity_senses_spatial_query",
] as const;

export interface OutputMetadata {
  id: string;
  tool: string;
  label: string | null;
  createdAt: string;
  byteLength: number;
  characterLength: number;
  targetIsError: boolean;
  contentTypes: string[];
}

export interface OutputChunk {
  metadata: OutputMetadata;
  offsetChars: number;
  returnedChars: number;
  nextOffsetChars: number | null;
  text: string;
}

export class OutputStore {
  private readonly directory: string;

  constructor(projectPath: string) {
    this.directory = join(projectPath, OUTPUT_DIRECTORY);
  }

  async write(
    tool: string,
    args: Record<string, unknown>,
    result: CallToolResult,
    label?: string,
  ): Promise<OutputMetadata> {
    const id = randomUUID();
    const payload = JSON.stringify({ tool, arguments: args, result });
    const byteLength = Buffer.byteLength(payload, "utf8");
    if (byteLength > MAX_OUTPUT_BYTES) {
      throw new Error(
        `Captured output is ${byteLength} bytes; limit is ${MAX_OUTPUT_BYTES}.`,
      );
    }

    const metadata: OutputMetadata = {
      id,
      tool,
      label: normalizeLabel(label),
      createdAt: new Date().toISOString(),
      byteLength,
      characterLength: payload.length,
      targetIsError: result.isError === true,
      contentTypes: result.content.map((content) => content.type),
    };
    await mkdir(this.directory, { recursive: true });
    await writeFile(this.dataPath(id), payload, { encoding: "utf8", flag: "wx" });
    try {
      await writeFile(
        this.metadataPath(id),
        JSON.stringify(metadata),
        { encoding: "utf8", flag: "wx" },
      );
    } catch (error) {
      await rm(this.dataPath(id), { force: true });
      throw error;
    }
    try {
      await this.prune();
    } catch {
      // The capture is already durably stored; a housekeeping failure must
      // not surface as output_capture_failed and hide the id from the agent.
    }
    return metadata;
  }

  async list(limit = 20): Promise<OutputMetadata[]> {
    let names: string[];
    try {
      names = await readdir(this.directory);
    } catch {
      return [];
    }
    const metadata = await Promise.all(
      names
        .filter((name) => name.endsWith(".meta.json"))
        .map((name) => this.readMetadata(name.slice(0, -10))),
    );
    return metadata
      .filter((item): item is OutputMetadata => item !== null)
      .sort((left, right) => right.createdAt.localeCompare(left.createdAt))
      .slice(0, Math.max(1, Math.min(Math.floor(limit), 100)));
  }

  async read(
    id: string,
    offsetChars = 0,
    maxChars = DEFAULT_READ_CHARS,
  ): Promise<OutputChunk | null> {
    validateOutputId(id);
    const metadata = await this.readMetadata(id);
    if (!metadata) return null;
    let payload: string;
    try {
      payload = await readFile(this.dataPath(id), "utf8");
    } catch {
      return null;
    }
    const offset = Math.max(0, Math.min(Math.floor(offsetChars), payload.length));
    const count = Math.max(1, Math.min(Math.floor(maxChars), MAX_READ_CHARS));
    const text = payload.slice(offset, offset + count);
    const nextOffset = offset + text.length;
    return {
      metadata,
      offsetChars: offset,
      returnedChars: text.length,
      nextOffsetChars: nextOffset < payload.length ? nextOffset : null,
      text,
    };
  }

  async delete(id: string): Promise<boolean> {
    validateOutputId(id);
    // The data and metadata files are written separately, so either one can
    // be left behind by a crash. Delete both and report whether anything was
    // actually there, instead of refusing when metadata is missing.
    const [hadData, hadMetadata] = await Promise.all([
      this.exists(this.dataPath(id)),
      this.exists(this.metadataPath(id)),
    ]);
    if (!hadData && !hadMetadata) return false;
    await Promise.all([
      rm(this.dataPath(id), { force: true }),
      rm(this.metadataPath(id), { force: true }),
    ]);
    return true;
  }

  private async exists(path: string): Promise<boolean> {
    try {
      await access(path);
      return true;
    } catch {
      return false;
    }
  }

  // Captures are unbounded otherwise: a long session keeps every result on
  // disk forever. Keep the newest entries within a total size budget.
  private async prune(): Promise<void> {
    let names: string[];
    try {
      names = await readdir(this.directory);
    } catch {
      return;
    }
    const metadata = (
      await Promise.all(
        names
          .filter((name) => name.endsWith(".meta.json"))
          .map((name) => this.readMetadata(name.slice(0, -10))),
      )
    ).filter((item): item is OutputMetadata => item !== null);
    metadata.sort((left, right) => right.createdAt.localeCompare(left.createdAt));

    let totalBytes = 0;
    const drop: string[] = [];
    for (let index = 0; index < metadata.length; index++) {
      const item = metadata[index]!;
      // Metadata from an older build may lack byteLength; NaN would poison the
      // running total and drop every entry after the first.
      totalBytes += Number.isFinite(item.byteLength) ? item.byteLength : 0;
      if (index < MAX_OUTPUT_ENTRIES && totalBytes <= MAX_OUTPUT_TOTAL_BYTES) continue;
      drop.push(item.id);
    }
    await Promise.all(
      drop.map((id) =>
        Promise.all([
          rm(this.dataPath(id), { force: true }),
          rm(this.metadataPath(id), { force: true }),
        ]),
      ),
    );

    // A crash between the two writes leaves data with no metadata, which the
    // list above cannot see. Remove those once they are old enough that no
    // capture can still be mid-write.
    const withMetadata = new Set(
      names.filter((name) => name.endsWith(".meta.json")),
    );
    const orphanCutoffMs = 10 * 60 * 1000;
    await Promise.all(
      names
        .filter((name) => name.endsWith(".result.json"))
        .map(async (name) => {
          const id = name.slice(0, -".result.json".length);
          if (withMetadata.has(`${id}.meta.json`)) return;
          try {
            const info = await stat(this.dataPath(id));
            if (Date.now() - info.mtimeMs < orphanCutoffMs) return;
            await rm(this.dataPath(id), { force: true });
          } catch {
            // Already gone or unreadable; the next prune retries.
          }
        }),
    );
  }

  private async readMetadata(id: string): Promise<OutputMetadata | null> {
    try {
      validateOutputId(id);
      const parsed = JSON.parse(
        await readFile(this.metadataPath(id), "utf8"),
      ) as OutputMetadata;
      return parsed.id === id
        && typeof parsed.tool === "string"
        && typeof parsed.createdAt === "string"
        ? parsed
        : null;
    } catch {
      return null;
    }
  }

  private dataPath(id: string): string {
    return join(this.directory, `${id}.result.json`);
  }

  private metadataPath(id: string): string {
    return join(this.directory, `${id}.meta.json`);
  }
}

function validateOutputId(id: string): void {
  if (!OUTPUT_ID_PATTERN.test(id)) {
    throw new Error("Output id must be a UUID generated by output_capture.");
  }
}

function normalizeLabel(label: string | undefined): string | null {
  const value = label?.trim();
  return value ? value.slice(0, 120) : null;
}

export {
  DEFAULT_READ_CHARS,
  MAX_OUTPUT_BYTES,
  MAX_READ_CHARS,
  OUTPUT_DIRECTORY,
};
