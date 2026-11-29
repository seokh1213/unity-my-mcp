import assert from "node:assert/strict";
import { mkdtemp, readFile, rm, utimes, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import test from "node:test";
import type { CallToolResult } from "@modelcontextprotocol/sdk/types.js";
import { OutputStore } from "./output-store.js";

const RESULT: CallToolResult = {
  content: [{ type: "text", text: JSON.stringify({ items: [1, 2, 3] }) }],
  isError: false,
};

test("output store writes, lists, chunks, and deletes a captured result", async () => {
  const projectPath = await mkdtemp(join(tmpdir(), "mcp-output-store-"));
  try {
    const store = new OutputStore(projectPath);
    const metadata = await store.write(
      "unity_open_mcp_scene_get_data",
      { max_depth: 2 },
      RESULT,
      "scene snapshot",
    );

    const listed = await store.list();
    assert.equal(listed.length, 1);
    assert.equal(listed[0]?.id, metadata.id);
    assert.equal(listed[0]?.label, "scene snapshot");

    const first = await store.read(metadata.id, 0, 24);
    assert.ok(first);
    assert.equal(first.returnedChars, 24);
    assert.equal(first.nextOffsetChars, 24);
    const rest = await store.read(metadata.id, first.nextOffsetChars!, 1000);
    assert.ok(rest);
    assert.equal(rest.nextOffsetChars, null);
    assert.equal(first.text + rest.text, JSON.stringify({
      tool: "unity_open_mcp_scene_get_data",
      arguments: { max_depth: 2 },
      result: RESULT,
    }));

    assert.equal(await store.delete(metadata.id), true);
    assert.equal(await store.read(metadata.id), null);
    assert.equal(await store.delete(metadata.id), false);
  } finally {
    await rm(projectPath, { recursive: true, force: true });
  }
});

test("output store rejects path-shaped ids", async () => {
  const projectPath = await mkdtemp(join(tmpdir(), "mcp-output-store-"));
  try {
    const store = new OutputStore(projectPath);
    await assert.rejects(store.read("../../manifest.json"), /UUID/);
    await assert.rejects(store.delete("not-an-id"), /UUID/);
  } finally {
    await rm(projectPath, { recursive: true, force: true });
  }
});

test("output store deletes an orphaned data file with no metadata", async () => {
  const projectPath = await mkdtemp(join(tmpdir(), "mcp-output-store-"));
  try {
    const store = new OutputStore(projectPath);
    const metadata = await store.write("unity_open_mcp_read_asset", {}, RESULT);
    // Simulate a crash between the data write and the metadata write by
    // removing the metadata file afterwards.
    const metadataPath = join(
      projectPath,
      "Library/SeokhUnityOpenMCP/Outputs",
      `${metadata.id}.meta.json`,
    );
    await rm(metadataPath, { force: true });

    assert.equal(await store.list().then((items) => items.length), 0);
    assert.equal(await store.delete(metadata.id), true);
    assert.equal(await store.delete(metadata.id), false);
  } finally {
    await rm(projectPath, { recursive: true, force: true });
  }
});

test("output store keeps the newest entries within its retention budget", async () => {
  const projectPath = await mkdtemp(join(tmpdir(), "mcp-output-store-"));
  try {
    const store = new OutputStore(projectPath);
    const ids: string[] = [];
    for (let index = 0; index < 205; index++) {
      ids.push((await store.write("unity_open_mcp_read_asset", { index }, RESULT)).id);
    }
    const listed = await store.list(100);
    assert.equal(listed.length, 100);
    assert.equal(await store.read(ids[0]!), null, "oldest entry should be pruned");
    assert.ok(await store.read(ids[ids.length - 1]!), "newest entry must survive");
  } finally {
    await rm(projectPath, { recursive: true, force: true });
  }
});

test("output store prunes a stale data-only file left by a crash", async () => {
  const projectPath = await mkdtemp(join(tmpdir(), "mcp-output-store-"));
  try {
    const store = new OutputStore(projectPath);
    await store.write("unity_open_mcp_read_asset", {}, RESULT);
    const directory = join(projectPath, "Library/SeokhUnityOpenMCP/Outputs");
    const orphan = join(
      directory,
      "11111111-2222-3333-4444-555555555555.result.json",
    );
    await writeFile(orphan, "{}");
    // Backdate it past the in-flight window.
    const oldSeconds = (Date.now() - 60 * 60 * 1000) / 1000;
    await utimes(orphan, oldSeconds, oldSeconds);

    // The next capture runs prune.
    await store.write("unity_open_mcp_read_asset", {}, RESULT);
    await assert.rejects(readFile(orphan, "utf8"), /ENOENT/);
  } finally {
    await rm(projectPath, { recursive: true, force: true });
  }
});

test("output store leaves a fresh data-only file alone (write in flight)", async () => {
  const projectPath = await mkdtemp(join(tmpdir(), "mcp-output-store-"));
  try {
    const store = new OutputStore(projectPath);
    await store.write("unity_open_mcp_read_asset", {}, RESULT);
    const directory = join(projectPath, "Library/SeokhUnityOpenMCP/Outputs");
    const inFlight = join(
      directory,
      "66666666-7777-8888-9999-000000000000.result.json",
    );
    await writeFile(inFlight, "{}");

    await store.write("unity_open_mcp_read_asset", {}, RESULT);
    assert.equal((await readFile(inFlight, "utf8")), "{}");
  } finally {
    await rm(projectPath, { recursive: true, force: true });
  }
});
