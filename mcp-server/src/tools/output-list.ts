import type { Tool } from "@modelcontextprotocol/sdk/types.js";

export const outputList: Tool = {
  name: "unity_open_mcp_output_list",
  description:
    "List recent file-backed MCP outputs with ids, source tools, sizes, labels, " +
    "timestamps, and error state. Reads only this project's private Library output directory.",
  inputSchema: {
    type: "object",
    properties: {
      limit: { type: "integer", minimum: 1, maximum: 100, default: 20 },
    },
    additionalProperties: false,
  },
};
