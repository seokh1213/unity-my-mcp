import { test } from "node:test";
import assert from "node:assert/strict";
import type { CallToolResult, Tool } from "@modelcontextprotocol/sdk/types.js";
import { attachStructuredContent } from "./structured-output.js";
import { agentCapabilities } from "./tools/agent-capabilities.js";
import { editorStatus } from "./tools/editor-status.js";
import { manageTools } from "./tools/manage-tools.js";

const structuredTool = {
  name: "status",
  description: "test",
  inputSchema: { type: "object" },
  outputSchema: { type: "object" },
} satisfies Tool;

test("attachStructuredContent preserves text and adds parsed JSON", () => {
  const result: CallToolResult = {
    content: [{ type: "text", text: JSON.stringify({ connected: true }) }],
  };

  const shaped = attachStructuredContent(structuredTool, result);

  assert.deepEqual(shaped.structuredContent, { connected: true });
  assert.deepEqual(shaped.content, result.content);
});

test("attachStructuredContent leaves errors and non-objects unchanged", () => {
  const error: CallToolResult = {
    isError: true,
    content: [{ type: "text", text: JSON.stringify({ error: "nope" }) }],
  };
  const array: CallToolResult = {
    content: [{ type: "text", text: "[]" }],
  };

  assert.equal(attachStructuredContent(structuredTool, error), error);
  assert.equal(attachStructuredContent(structuredTool, array), array);
});

test("high-value discovery tools publish output schemas", () => {
  for (const tool of [agentCapabilities, manageTools, editorStatus]) {
    assert.equal(tool.outputSchema?.type, "object", tool.name);
  }
});
