import test from "node:test";
import assert from "node:assert/strict";
import { csharpQuery } from "./csharp-query.js";

test("csharp_query exposes only bounded read-only query arguments", () => {
  assert.equal(csharpQuery.name, "unity_open_mcp_csharp_query");
  assert.deepEqual(csharpQuery.inputSchema.required, ["expression"]);
  assert.equal(csharpQuery.inputSchema.additionalProperties, false);

  const properties = (csharpQuery.inputSchema.properties ?? {}) as Record<
    string,
    Record<string, unknown>
  >;
  assert.deepEqual(Object.keys(properties).sort(), [
    "expression",
    "max_depth",
    "max_items",
    "timeout_ms",
  ]);
  assert.equal(properties.expression.maxLength, 4000);
  assert.equal(properties.max_depth.maximum, 6);
  assert.equal(properties.max_items.maximum, 500);
  assert.equal("gate" in properties, false);
  assert.equal("paths_hint" in properties, false);
});
