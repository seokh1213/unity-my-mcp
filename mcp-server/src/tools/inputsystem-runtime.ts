// Input System — play-mode runtime input: send / sequence / record / replay.
//
// Compile-gated in the bridge on com.unity.inputsystem
// (UNITY_OPEN_MCP_EXT_INPUTSYSTEM). Sibling surface of the .inputactions
// authoring tools in this folder: these drive a running game instead of an
// asset. All gate-free (the bridge declares Gate = Off — live input state and
// Library traces, no Assets/ writes, so no paths_hint) and play-mode-only
// (refuse with `play_mode_required`). A bridge without the package or without
// the recompiled subset simply does not advertise them; the server reconciles
// from GET /tools.
import type { Tool } from "@modelcontextprotocol/sdk/types.js";
import { makeTool } from "./schema-fragments.js";

export const inputsystemInputSend = makeTool(
  "unity_open_mcp_inputsystem_input_send",
  "Queue one Input System value in Play Mode, with optional timed release. " +
    "control_path uses Input System syntax such as '<Keyboard>/space', " +
    "'<Mouse>/position', or '<Gamepad>/leftStick'; value_json is a number, " +
    "boolean, or vector array matching the control value type; hold_seconds " +
    "schedules an automatic zero/release (0 leaves the value set). Play-mode " +
    "only — refuses with `play_mode_required` otherwise. Gate-free.",
  {
    required: ["control_path"],
    properties: {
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
  },
);

export const inputsystemSequencePlay = makeTool(
  "unity_open_mcp_inputsystem_sequence_play",
  "Schedule a deterministic PlayMode input timeline (up to 256 events / 300 " +
    "seconds). events_json is a bare JSON array of {at_seconds, control_path, " +
    "value_json} objects; value_json is a string. Events are queued on Editor " +
    "updates and consumed by the next Input System update. Play-mode only. " +
    "Gate-free.",
  {
    required: ["events_json"],
    properties: {
      events_json: {
        type: "string",
        description:
          "JSON array of {at_seconds,control_path,value_json} objects; value_json is a string.",
      },
    },
  },
);

export const inputsystemSequenceCancel = makeTool(
  "unity_open_mcp_inputsystem_sequence_cancel",
  "Cancel a scheduled PlayMode input sequence.",
  {
    required: ["sequence_id"],
    properties: {
      sequence_id: { type: "string" },
    },
  },
);

export const inputsystemRuntimeStatus = makeTool(
  "unity_open_mcp_inputsystem_runtime_status",
  "Read PlayMode input sequences plus active recording/replay progress. " +
    "Read-only, gate-free; safe to poll from Edit Mode.",
  {
    properties: {},
  },
);

export const inputsystemRecordStart = makeTool(
  "unity_open_mcp_inputsystem_record_start",
  "Start a bounded InputEventTrace in Play Mode; stopping persists it under " +
    "Library/UnityOpenMCP/InputRecordings. Optionally filter the trace to one " +
    "device or control path (device_path, e.g. '<Keyboard>'). A recording left " +
    "open when play mode exits is auto-stopped and saved. Play-mode only. " +
    "Gate-free.",
  {
    properties: {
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
  },
);

export const inputsystemRecordStop = makeTool(
  "unity_open_mcp_inputsystem_record_stop",
  "Stop the active input trace and write its .inputtrace file under Library.",
  {
    properties: {},
  },
);

export const inputsystemRecordingsList = makeTool(
  "unity_open_mcp_inputsystem_recordings_list",
  "List persisted Input System recordings from " +
    "Library/UnityOpenMCP/InputRecordings. Read-only, gate-free.",
  {
    properties: {
      max_results: { type: "integer", minimum: 1, maximum: 500, default: 100 },
    },
  },
);

export const inputsystemReplay = makeTool(
  "unity_open_mcp_inputsystem_replay",
  "Replay a persisted input recording in Play Mode using timed (original event " +
    "timestamps), frames (recorded frame markers), or immediate (queue all " +
    "events now) mode. map_to_new_devices (default true) maps every recorded " +
    "device to a new instance so a capture replays on another layout. Play-mode " +
    "only. Gate-free.",
  {
    required: ["recording_id"],
    properties: {
      recording_id: { type: "string" },
      mode: { enum: ["timed", "frames", "immediate"], default: "timed" },
      map_to_new_devices: { type: "boolean", default: true },
    },
  },
);

export const inputsystemReplayStop = makeTool(
  "unity_open_mcp_inputsystem_replay_stop",
  "Stop the active input replay and remove temporary replay devices.",
  {
    properties: {},
  },
);

// Registry slice for tools/index.ts — spread into the input-system group's
// array so the runtime tools ship with the authoring ones (one array keeps the
// wiring diff to a single spread).
export const inputsystemRuntimeTools: Tool[] = [
  inputsystemInputSend,
  inputsystemSequencePlay,
  inputsystemSequenceCancel,
  inputsystemRuntimeStatus,
  inputsystemRecordStart,
  inputsystemRecordStop,
  inputsystemRecordingsList,
  inputsystemReplay,
  inputsystemReplayStop,
];
