import type { Tool } from "@modelcontextprotocol/sdk/types.js";

export const outputDelete: Tool = {
  name: "unity_open_mcp_output_delete",
  description:
    "Delete one generated file-backed MCP output from " +
    "Library/SeokhUnityOpenMCP/Outputs. Requires confirm=true and cannot " +
    "address files outside that directory.",
  inputSchema: {
    type: "object",
    properties: {
      id: {
        type: "string",
        description: "UUID returned by output_capture or output_list.",
      },
      confirm: {
        type: "boolean",
        description: "Must be true to delete the output.",
      },
    },
    required: ["id", "confirm"],
    additionalProperties: false,
  },
};
