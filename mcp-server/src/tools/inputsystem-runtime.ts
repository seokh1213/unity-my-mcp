import type { Tool } from "@modelcontextprotocol/sdk/types.js";

function runtimeTool(
  suffix: string,
  description: string,
  properties: Record<string, Record<string, unknown>>,
  required: string[] = [],
): Tool {
  return {
    name: `unity_open_mcp_inputsystem_${suffix}`,
    description,
    inputSchema: {
      type: "object",
      properties,
      ...(required.length > 0 ? { required } : {}),
      additionalProperties: false,
    },
  };
}

export const inputsystemRuntimeTools: Tool[] = [
  runtimeTool(
    "input_send",
    "Queue one Input System value in Play Mode, with optional timed release.",
    {
      control_path: {
        type: "string",
        description: "Control path such as <Keyboard>/space or <Gamepad>/leftStick.",
      },
      value_json: {
        type: "string",
        default: "1",
        description: "JSON number, boolean, or vector array matching the control.",
      },
      hold_seconds: {
        type: "number",
        minimum: 0,
        maximum: 300,
        default: 0,
      },
    },
    ["control_path"],
  ),
  runtimeTool(
    "sequence_play",
    "Schedule a deterministic PlayMode input timeline (up to 256 events/300 seconds).",
    {
      events_json: {
        type: "string",
        description:
          "JSON array of {at_seconds,control_path,value_json} objects; value_json is a string.",
      },
    },
    ["events_json"],
  ),
  runtimeTool(
    "sequence_cancel",
    "Cancel a scheduled PlayMode input sequence.",
    { sequence_id: { type: "string" } },
    ["sequence_id"],
  ),
  runtimeTool(
    "runtime_status",
    "Read PlayMode input sequences plus active recording/replay progress.",
    {},
  ),
  runtimeTool(
    "record_start",
    "Start a bounded InputEventTrace in Play Mode; stopping persists it under Library.",
    {
      recording_id: {
        type: "string",
        description: "Optional id using letters, digits, dot, dash, or underscore.",
      },
      device_path: {
        type: "string",
        description: "Optional device/control filter such as <Keyboard>.",
      },
      buffer_mb: { type: "integer", minimum: 1, maximum: 64, default: 4 },
    },
  ),
  runtimeTool(
    "record_stop",
    "Stop the active input trace and write its .inputtrace file under Library.",
    {},
  ),
  runtimeTool(
    "recordings_list",
    "List persisted Input System recordings from Library/UnityOpenMCP/InputRecordings.",
    { max_results: { type: "integer", minimum: 1, maximum: 500, default: 100 } },
  ),
  runtimeTool(
    "replay",
    "Replay a persisted input recording in Play Mode using timed, frames, or immediate mode.",
    {
      recording_id: { type: "string" },
      mode: { enum: ["timed", "frames", "immediate"], default: "timed" },
      map_to_new_devices: { type: "boolean", default: true },
    },
    ["recording_id"],
  ),
  runtimeTool(
    "replay_stop",
    "Stop the active input replay and remove temporary replay devices.",
    {},
  ),
];
