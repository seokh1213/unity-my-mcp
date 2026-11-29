import type { Tool } from "@modelcontextprotocol/sdk/types.js";
import {
  BRIDGE_DEFAULT_TIMEOUT_MS,
  BRIDGE_HOST_SAFE_TIMEOUT_CAP_MS,
  BRIDGE_MIN_TIMEOUT_MS,
} from "../constants.js";

export const csharpQuery: Tool = {
  name: "unity_open_mcp_csharp_query",
  description:
    "Run one read-only C# expression over bounded Unity snapshot DTOs. " +
    "Use Q.SceneObjects(), Q.Components(), Q.Assets(), Q.Selection(), or " +
    "Q.EditorState(), then pure LINQ/string operations. Unlike execute_csharp, " +
    "this tool exposes no live Unity objects, blocks statements, assignment, " +
    "loops, reflection, I/O, threading, process APIs, and non-allow-listed calls.",
  inputSchema: {
    type: "object",
    required: ["expression"],
    properties: {
      expression: {
        type: "string",
        maxLength: 4000,
        description:
          "One C# expression. Example: " +
          "Q.SceneObjects(null, 200).Where(x => x.ActiveInHierarchy)" +
          ".Select(x => x.Path).ToArray(). Source methods accept a filter and/or " +
          "maxResults and return immutable snapshot DTOs.",
      },
      max_depth: {
        type: "integer",
        default: 4,
        minimum: 1,
        maximum: 6,
        description: "Maximum reflective result depth.",
      },
      max_items: {
        type: "integer",
        default: 100,
        minimum: 1,
        maximum: 500,
        description: "Maximum serialized items per returned collection.",
      },
      timeout_ms: {
        type: "integer",
        default: BRIDGE_DEFAULT_TIMEOUT_MS,
        minimum: BRIDGE_MIN_TIMEOUT_MS,
        maximum: BRIDGE_HOST_SAFE_TIMEOUT_CAP_MS,
      },
    },
    additionalProperties: false,
  },
};
