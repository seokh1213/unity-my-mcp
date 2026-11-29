// Input System — play-mode runtime input tools (send / sequence / record / replay).
//
// Compile-gated by UNITY_OPEN_MCP_EXT_INPUTSYSTEM. The authoring half of this
// extension edits .inputactions assets; these eight tools drive a running game
// instead. All are gate-free (Gate = Off) because they write live input state or
// Library traces, never Assets/, so there is no paths_hint to scope. Play Mode is
// required at call time and refused with `play_mode_required` otherwise.
#if UNITY_OPEN_MCP_EXT_INPUTSYSTEM
using UnityOpenMcpBridge;

namespace UnityOpenMcpBridge.Extensions.InputSystemExt
{
    [BridgeToolType]
    public static class InputRuntimeTools
    {
        [BridgeTool("unity_open_mcp_inputsystem_input_send",
            Title = "InputSystem: Send PlayMode Input",
            IsMutating = true, Gate = GateMode.Off,
            IdempotentHint = false, Lifecycle = LifecyclePolicy.None,
            Group = "input-system")]
        [System.ComponentModel.Description(
            "Queue one PlayMode Input System value. control_path uses Input System syntax " +
            "such as '<Keyboard>/space', '<Mouse>/position', or '<Gamepad>/leftStick'. " +
            "value_json is a number, boolean, or vector array. hold_seconds schedules an " +
            "automatic zero/release. Runtime-only and gate-free; Play Mode is required.")]
        public static string InputSend(
            [System.ComponentModel.Description("Input System control path, for example <Keyboard>/space.")]
            string control_path,
            [System.ComponentModel.Description("JSON scalar or vector array matching the control value type.")]
            string value_json = "1",
            [System.ComponentModel.Description("Seconds before an automatic zero/release; 0 leaves the value set.")]
            double hold_seconds = 0)
        {
            return InputSimulationService.Send(control_path, value_json, hold_seconds);
        }

        [BridgeTool("unity_open_mcp_inputsystem_sequence_play",
            Title = "InputSystem: Play Input Sequence",
            IsMutating = true, Gate = GateMode.Off,
            IdempotentHint = false, Lifecycle = LifecyclePolicy.None,
            Group = "input-system")]
        [System.ComponentModel.Description(
            "Schedule up to 256 PlayMode input events over 300 seconds. events_json is " +
            "an array of {at_seconds, control_path, value_json} objects. Events are " +
            "queued on Editor updates and consumed by the next Input System update.")]
        public static string SequencePlay(
            [System.ComponentModel.Description(
                "JSON array, e.g. [{\"at_seconds\":0,\"control_path\":\"<Keyboard>/w\",\"value_json\":\"1\"}].")]
            string events_json)
        {
            return InputSimulationService.PlaySequence(events_json);
        }

        [BridgeTool("unity_open_mcp_inputsystem_sequence_cancel",
            Title = "InputSystem: Cancel Input Sequence",
            IsMutating = true, Gate = GateMode.Off,
            IdempotentHint = true, Lifecycle = LifecyclePolicy.None,
            Group = "input-system")]
        [System.ComponentModel.Description("Cancel a scheduled PlayMode input sequence by sequence_id.")]
        public static string SequenceCancel(string sequence_id)
        {
            return InputSimulationService.Cancel(sequence_id);
        }

        [BridgeTool("unity_open_mcp_inputsystem_runtime_status",
            Title = "InputSystem: Runtime Status",
            IsMutating = false, ReadOnlyHint = true, Gate = GateMode.Off,
            Lifecycle = LifecyclePolicy.None, Group = "input-system")]
        [System.ComponentModel.Description(
            "Read PlayMode input sequences, active recording, and replay progress.")]
        public static string RuntimeStatus()
        {
            return InputSystemJson.Ok(
                "\"simulation\":{" + InputSimulationService.StatusJson() + "},"
                + "\"capture\":{" + InputRecordingService.StatusJson() + "}");
        }

        [BridgeTool("unity_open_mcp_inputsystem_record_start",
            Title = "InputSystem: Start Recording",
            IsMutating = true, Gate = GateMode.Off,
            IdempotentHint = false, Lifecycle = LifecyclePolicy.None,
            Group = "input-system")]
        [System.ComponentModel.Description(
            "Start an InputEventTrace during Play Mode. Optionally filter to one device " +
            "or control path. The bounded trace is saved under Library when stopped.")]
        public static string RecordStart(
            [System.ComponentModel.Description("Optional stable recording id; generated when omitted.")]
            string recording_id = null,
            [System.ComponentModel.Description("Optional device/control filter such as <Keyboard>.")]
            string device_path = null,
            [System.ComponentModel.Description("Bounded trace buffer size in MiB (1-64).")]
            int buffer_mb = 4)
        {
            return InputRecordingService.Start(recording_id, device_path, buffer_mb);
        }

        [BridgeTool("unity_open_mcp_inputsystem_record_stop",
            Title = "InputSystem: Stop Recording",
            IsMutating = true, Gate = GateMode.Off,
            IdempotentHint = false, Lifecycle = LifecyclePolicy.None,
            Group = "input-system")]
        [System.ComponentModel.Description(
            "Stop the active InputEventTrace and persist it under " +
            "Library/UnityOpenMCP/InputRecordings as an .inputtrace file.")]
        public static string RecordStop()
        {
            return InputRecordingService.Stop();
        }

        [BridgeTool("unity_open_mcp_inputsystem_recordings_list",
            Title = "InputSystem: List Recordings",
            IsMutating = false, ReadOnlyHint = true, Gate = GateMode.Off,
            Lifecycle = LifecyclePolicy.None, Group = "input-system")]
        [System.ComponentModel.Description(
            "List persisted .inputtrace recordings under the project's Library folder.")]
        public static string RecordingsList(int max_results = 100)
        {
            return InputRecordingService.List(max_results);
        }

        [BridgeTool("unity_open_mcp_inputsystem_replay",
            Title = "InputSystem: Replay Recording",
            IsMutating = true, Gate = GateMode.Off,
            IdempotentHint = false, Lifecycle = LifecyclePolicy.None,
            Group = "input-system")]
        [System.ComponentModel.Description(
            "Replay a persisted input recording in Play Mode. timed preserves event " +
            "timestamps, frames preserves recorded frame markers, and immediate queues all " +
            "events now. New temporary devices are used by default.")]
        public static string Replay(
            string recording_id,
            string mode = "timed",
            bool map_to_new_devices = true)
        {
            return InputRecordingService.Replay(
                recording_id, mode, map_to_new_devices);
        }

        [BridgeTool("unity_open_mcp_inputsystem_replay_stop",
            Title = "InputSystem: Stop Replay",
            IsMutating = true, Gate = GateMode.Off,
            IdempotentHint = true, Lifecycle = LifecyclePolicy.None,
            Group = "input-system")]
        [System.ComponentModel.Description("Stop the active input replay and remove its temporary devices.")]
        public static string ReplayStop()
        {
            return InputRecordingService.StopReplay();
        }
    }
}
#endif
