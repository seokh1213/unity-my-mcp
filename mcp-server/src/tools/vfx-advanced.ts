import type { Tool } from "@modelcontextprotocol/sdk/types.js";

type Properties = Record<string, Record<string, unknown>>;

const assetPath = {
  type: "string",
  description: "Visual Effect Graph asset path ending in .vfx.",
};
const contextId = {
  type: "string",
  description: "Context id returned by context_add or vfx_open.graphModel.",
};
const blockId = {
  type: "string",
  description: "Block id returned by block_add or vfx_open.graphModel.",
};

function mutation(
  suffix: string,
  description: string,
  required: string[],
  properties: Properties,
): Tool {
  return {
    name: `unity_open_mcp_vfx_${suffix}`,
    description,
    inputSchema: {
      type: "object",
      required: [...required, "paths_hint"],
      properties: {
        ...properties,
        paths_hint: {
          type: "array",
          items: { type: "string" },
          description: "Mutation scope containing the .vfx asset path.",
        },
        gate: { enum: ["enforce", "warn", "off"], default: "enforce" },
      },
      additionalProperties: false,
    },
  };
}

const edgeProperties: Properties = {
  asset_path: assetPath,
  source_context_id: contextId,
  source_slot: { type: "integer", default: 0 },
  destination_context_id: contextId,
  destination_slot: { type: "integer", default: 0 },
};

export const vfxAdvancedTools: Tool[] = [
  mutation(
    "create",
    "Create an empty Visual Effect Graph asset.",
    ["asset_path"],
    { asset_path: assetPath },
  ),
  mutation(
    "save",
    "Persist a VFX graph model and all of its sub-assets.",
    ["asset_path"],
    { asset_path: assetPath },
  ),
  mutation(
    "close",
    "Close every VFX Graph window displaying asset_path, optionally saving first.",
    ["asset_path"],
    {
      asset_path: assetPath,
      save_first: { type: "boolean", default: true },
    },
  ),
  mutation(
    "context_add",
    "Add a Spawn, Initialize, Update, Output, or fully-qualified VFX context.",
    ["asset_path", "context_type"],
    {
      asset_path: assetPath,
      context_type: {
        type: "string",
        description: "Friendly name or full UnityEditor.VFX context type.",
      },
      position: { type: "string", description: "Optional position as 'x,y'." },
      label: { type: "string", description: "Optional context label." },
    },
  ),
  mutation(
    "context_remove",
    "Remove a VFX context with its blocks and flow links.",
    ["asset_path", "context_id"],
    { asset_path: assetPath, context_id: contextId },
  ),
  mutation(
    "context_set_property",
    "Patch one context-level VFX setting (e.g. a Spawn context's loopDuration / " +
      "loopCount / delayBeforeLoop / delayAfterLoop) on an exact context id.",
    ["asset_path", "context_id", "property", "value_json"],
    {
      asset_path: assetPath,
      context_id: contextId,
      property: {
        type: "string",
        description:
          "Serialized [VFXSetting] name, e.g. 'loopDuration' or 'loopCount'.",
      },
      value_json: {
        type: "string",
        description:
          "JSON scalar. Enum settings accept the member name ('Constant') or " +
          "its ordinal (1); read current values from vfx_open's " +
          "graphModel.contexts[].settings.",
      },
    },
  ),
  mutation(
    "context_connect",
    "Connect one VFX context flow output to another context flow input.",
    ["asset_path", "source_context_id", "destination_context_id"],
    edgeProperties,
  ),
  mutation(
    "context_disconnect",
    "Disconnect one exact VFX context flow edge; missing edges are a no-op.",
    ["asset_path", "source_context_id", "destination_context_id"],
    edgeProperties,
  ),
  mutation(
    "block_add",
    "Add a block such as Gravity or SetAttribute to a VFX context.",
    ["asset_path", "context_id", "block_type"],
    {
      asset_path: assetPath,
      context_id: contextId,
      block_type: {
        type: "string",
        description: "Friendly class name or full UnityEditor.VFX block type.",
      },
      index: { type: "integer", default: -1, description: "Insertion index; -1 appends." },
    },
  ),
  mutation(
    "block_remove",
    "Remove a VFX block by exact block_id.",
    ["asset_path", "block_id"],
    { asset_path: assetPath, block_id: blockId },
  ),
  mutation(
    "block_set_property",
    "Patch one serialized field on an exact VFX block.",
    ["asset_path", "block_id", "property", "value_json"],
    {
      asset_path: assetPath,
      block_id: blockId,
      property: { type: "string", description: "Serialized field name." },
      value_json: { type: "string", description: "JSON scalar, object, or array." },
    },
  ),
  mutation(
    "block_set_input",
    "Set an unlinked VFX block input slot to a primitive or vector value.",
    ["asset_path", "block_id", "input_name", "value_json"],
    {
      asset_path: assetPath,
      block_id: blockId,
      input_name: { type: "string", description: "Input slot name." },
      value_json: {
        type: "string",
        description: "Primitive JSON or a vector array such as [0,-9.81,0].",
      },
    },
  ),
];
