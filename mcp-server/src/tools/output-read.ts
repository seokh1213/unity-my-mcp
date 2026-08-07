import type { Tool } from "@modelcontextprotocol/sdk/types.js";

export const outputRead: Tool = {
  name: "unity_open_mcp_output_read",
  description:
    "Read a bounded character chunk from one file-backed MCP output. Follow " +
    "nextOffsetChars until null; avoid loading the entire output unless needed.",
  inputSchema: {
    type: "object",
    properties: {
      id: {
        type: "string",
        description: "UUID returned by output_capture or output_list.",
      },
      offset_chars: { type: "integer", minimum: 0, default: 0 },
      max_chars: {
        type: "integer",
        minimum: 1,
        maximum: 131072,
        default: 32768,
      },
    },
    required: ["id"],
    additionalProperties: false,
  },
};
