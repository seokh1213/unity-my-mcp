import type { Tool } from "@modelcontextprotocol/sdk/types.js";
import { CAPTURABLE_OUTPUT_TOOLS } from "../output-store.js";

export const outputCapture: Tool = {
  name: "unity_open_mcp_output_capture",
  description:
    "Run one allow-listed read-only Unity tool and persist its complete MCP " +
    "result under Library/SeokhUnityOpenMCP/Outputs. Returns compact metadata " +
    "instead of the potentially large result. Use output_read to retrieve only " +
    "the chunks needed for analysis.",
  inputSchema: {
    type: "object",
    properties: {
      tool: {
        type: "string",
        enum: [...CAPTURABLE_OUTPUT_TOOLS],
        description: "Read-only tool to execute and capture.",
      },
      arguments: {
        type: "object",
        description: "Arguments forwarded to the captured tool.",
        additionalProperties: true,
      },
      label: {
        type: "string",
        maxLength: 120,
        description: "Optional human-readable label.",
      },
    },
    required: ["tool"],
    additionalProperties: false,
  },
};
