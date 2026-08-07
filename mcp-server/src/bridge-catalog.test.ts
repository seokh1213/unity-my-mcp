import test from "node:test";
import assert from "node:assert/strict";
import type { Resource, Tool } from "@modelcontextprotocol/sdk/types.js";
import {
  findResourceRoute,
  mergeBridgePrompts,
  mergeBridgeResources,
  mergeBridgeTools,
  parsePromptDefinitions,
  parseResourceDefinitions,
  parseToolDefinitions,
} from "./bridge-catalog.js";

const coreTool: Tool = {
  name: "core_tool",
  description: "Core wins",
  inputSchema: { type: "object", properties: {}, additionalProperties: false },
};

const coreResource: Resource = {
  uri: "unity-open-mcp://core",
  name: "Core resource",
};

test("parseToolDefinitions keeps valid object schemas only", () => {
  const definitions = parseToolDefinitions([
    {
      name: "project_tool",
      inputSchema: { type: "object", properties: {} },
      isMutating: true,
    },
    { name: "bad_schema", inputSchema: { type: "string" } },
    { inputSchema: { type: "object" } },
  ]);
  assert.equal(definitions.length, 1);
  assert.equal(definitions[0].name, "project_tool");
  assert.equal(definitions[0].isMutating, true);
});

test("mergeBridgeTools preserves core definitions on duplicate names", () => {
  const merged = mergeBridgeTools([coreTool], [
    {
      ...coreTool,
      description: "Bridge must not replace core",
    },
    {
      name: "project_tool",
      description: "Project-defined",
      inputSchema: { type: "object", properties: {} },
      group: null,
    },
  ]);
  assert.equal(merged.length, 2);
  assert.equal(merged[0].description, "Core wins");
  assert.equal(merged[1].name, "project_tool");
});

test("mergeBridgeTools honors visibility for known bridge groups", () => {
  const definitions = [
    {
      name: "hidden_tool",
      inputSchema: { type: "object" as const, properties: {} },
      group: "vfx",
    },
    {
      name: "custom_group_tool",
      inputSchema: { type: "object" as const, properties: {} },
      group: "my-game",
    },
  ];
  const merged = mergeBridgeTools([], definitions, (group) => group === "my-game");
  assert.deepEqual(merged.map((tool) => tool.name), ["custom_group_tool"]);
});

test("resource catalog merges by URI and resolves bridge dispatch routes", () => {
  const parsed = parseResourceDefinitions([
    {
      name: "Quest state",
      route: "project://quests/state",
      mimeType: "application/json",
    },
    { name: "Invalid without route" },
  ]);
  const merged = mergeBridgeResources([coreResource], parsed);
  assert.deepEqual(merged.map((resource) => resource.uri), [
    "unity-open-mcp://core",
    "project://quests/state",
  ]);
  assert.equal(
    findResourceRoute("project://quests/state", parsed),
    "project://quests/state",
  );
});

test("core resources win when a bridge resource repeats their URI", () => {
  const merged = mergeBridgeResources([coreResource], [
    { name: "Bridge duplicate", route: "unity-open-mcp://core" },
  ]);
  assert.deepEqual(merged, [coreResource]);
});

test("prompt catalog validates, deduplicates, and strips bridge-only role", () => {
  const parsed = parsePromptDefinitions([
    {
      name: "review-scene",
      title: "Review Scene",
      role: "user",
      arguments: [{ name: "scene", required: true }],
    },
    { title: "Missing name" },
  ]);
  const merged = mergeBridgePrompts([...parsed, ...parsed]);
  assert.equal(merged.length, 1);
  assert.equal(merged[0].name, "review-scene");
  assert.equal("role" in merged[0], false);
});

test("built-in prompts win when a bridge prompt repeats their name", () => {
  const core = {
    name: "unity-safe-change",
    description: "core recipe",
    arguments: [],
  };
  const merged = mergeBridgePrompts([
    {
      name: "unity-safe-change",
      title: "Project duplicate",
      role: "user",
      arguments: [],
    },
    {
      name: "project-review",
      title: "Project review",
      role: "user",
      arguments: [],
    },
  ], [core]);
  assert.equal(merged.length, 2);
  assert.equal(merged[0], core);
  assert.equal(merged[1]?.name, "project-review");
});
