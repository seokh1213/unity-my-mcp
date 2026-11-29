import type { Tool } from "@modelcontextprotocol/sdk/types.js";

export const doctor: Tool = {
  name: "unity_open_mcp_doctor",
  description:
    "Run one non-mutating installation and runtime diagnostic. Checks the " +
    "Unity project layout/version, private bridge and verify package IDs, " +
    "resolved package alignment, server compatibility, writable Library, " +
    "official-package conflicts, and the live bridge when available. Returns " +
    "machine-readable pass/warn/fail checks with repair actions. Works while " +
    "the bridge is offline because package checks read the project from disk.",
  inputSchema: {
    type: "object",
    properties: {},
    additionalProperties: false,
  },
};
