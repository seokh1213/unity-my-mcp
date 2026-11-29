import type { Tool } from "@modelcontextprotocol/sdk/types.js";

type Properties = Record<string, Record<string, unknown>>;

const assetPath = {
  type: "string",
  description: "Shader Graph or Sub Graph asset path.",
};
const nodeId = {
  type: "string",
  description: "Stable node id returned by node_add, node_duplicate, or graph_open.",
};

function mutation(
  suffix: string,
  description: string,
  required: string[],
  properties: Properties,
): Tool {
  return {
    name: `unity_open_mcp_shader_graph_${suffix}`,
    description,
    inputSchema: {
      type: "object",
      required: [...required, "paths_hint"],
      properties: {
        ...properties,
        paths_hint: {
          type: "array",
          items: { type: "string" },
          description: "Mutation scope containing the graph asset path.",
        },
        gate: { enum: ["enforce", "warn", "off"], default: "enforce" },
      },
      additionalProperties: false,
    },
  };
}

export const shaderGraphAdvancedTools: Tool[] = [
  mutation(
    "node_remove",
    "Remove a deletable Shader Graph node by node_id, including its edges.",
    ["asset_path", "node_id"],
    { asset_path: assetPath, node_id: nodeId },
  ),
  mutation(
    "node_disconnect",
    "Remove one exact Shader Graph edge by source/destination node and slot ids.",
    ["asset_path", "source_node_id", "destination_node_id"],
    {
      asset_path: assetPath,
      source_node_id: nodeId,
      source_slot: { type: "integer", default: 0 },
      destination_node_id: nodeId,
      destination_slot: { type: "integer", default: 0 },
    },
  ),
  mutation(
    "node_duplicate",
    "Duplicate a Shader Graph node with its serialized settings and slots.",
    ["asset_path", "node_id"],
    {
      asset_path: assetPath,
      node_id: nodeId,
      position: {
        type: "string",
        description: "Optional graph position as 'x,y'; defaults to a 40px offset.",
      },
    },
  ),
  mutation(
    "node_set_property",
    "Patch serialized fields on one Shader Graph node using a partial Editor JSON object.",
    ["asset_path", "node_id", "properties_json"],
    {
      asset_path: assetPath,
      node_id: nodeId,
      properties_json: {
        type: "string",
        description: "Partial Unity Editor JSON object keyed by serialized field name.",
      },
    },
  ),
  mutation(
    "save",
    "Save a Shader Graph/Sub Graph, using the open graph window when available.",
    ["asset_path"],
    { asset_path: assetPath },
  ),
  mutation(
    "close",
    "Close all Shader Graph windows editing asset_path, optionally saving first.",
    ["asset_path"],
    {
      asset_path: assetPath,
      save_first: { type: "boolean", default: true },
    },
  ),
  mutation(
    "subgraph_create",
    "Create a blank Shader Sub Graph with one Vector4 output.",
    ["subgraph_path"],
    {
      subgraph_path: {
        type: "string",
        description: "Destination path ending in .shadersubgraph.",
      },
    },
  ),
];
