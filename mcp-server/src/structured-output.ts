import type { CallToolResult, Tool } from "@modelcontextprotocol/sdk/types.js";

/**
 * Mirror a tool's JSON text result into MCP structuredContent when the tool
 * declares an output schema. The text block remains for older MCP clients.
 */
export function attachStructuredContent(
  tool: Tool | undefined,
  result: CallToolResult,
): CallToolResult {
  if (!tool?.outputSchema || result.isError || result.structuredContent) {
    return result;
  }

  const textBlock = result.content.find((block) => block.type === "text");
  if (textBlock?.type !== "text") return result;

  try {
    const parsed: unknown = JSON.parse(textBlock.text);
    if (!isRecord(parsed)) return result;
    return { ...result, structuredContent: parsed };
  } catch {
    return result;
  }
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value);
}
