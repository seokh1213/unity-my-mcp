// Input System — play-mode runtime input simulation (send + scheduled sequences).
//
// Compile-gated by UNITY_OPEN_MCP_EXT_INPUTSYSTEM (see InputSystemTools.cs for
// the gate rationale). Sibling of the authoring tools in this folder: it queues
// live control values during Play Mode instead of editing .inputactions assets.
//
// Runtime-only and gate-free. `unity_open_mcp_inputsystem_input_send` queues one
// value with an optional timed zero/release; `..._sequence_play` schedules a
// bounded timeline (<=256 events, <=300s) that EditorApplication.update drains
// so the next Input System update consumes it. A control path that is not bound
// yet (e.g. '<Keyboard>/space' before the keyboard was used) is resolved by
// creating the device from its layout, tracked for cleanup on play-mode exit.
#if UNITY_OPEN_MCP_EXT_INPUTSYSTEM
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace UnityOpenMcpBridge.Extensions.InputSystemExt
{
    [InitializeOnLoad]
    internal static class InputSimulationService
    {
        [Serializable]
        private sealed class SequenceEnvelope
        {
            public SequenceEvent[] events = Array.Empty<SequenceEvent>();
        }

        [Serializable]
        private sealed class SequenceEvent
        {
            public double at_seconds;
            public string control_path;
            public string value_json;
        }

        private sealed class RuntimeSequence
        {
            public string Id;
            public double StartedAt;
            public SequenceEvent[] Events;
            public int NextIndex;
            public bool Cancelled;
            public string Error;
            // Controls this sequence pressed, or was created to release (the
            // hold_seconds release). Cancelling or failing must let them go.
            public readonly HashSet<InputControl> Owned = new();
            public bool Finished => Cancelled || Error != null || NextIndex >= Events.Length;
        }

        private const int MaximumEvents = 256;
        private const double MaximumDurationSeconds = 300;
        private const int MaximumLiveSequences = 32;
        private const int MaximumRetainedSequences = 100;
        private static readonly List<InputDevice> CreatedDevices = new();
        private static readonly List<RuntimeSequence> Sequences = new();
        // Controls this service moved, with the value that releases them. A
        // timed release is itself a scheduled event, so exiting play mode would
        // otherwise cancel the release and leave the control held.
        private static readonly Dictionary<InputControl, string> HeldControls = new();
        private static string LastError;
        private static bool WasPaused;
        private static double PausedAt;

        static InputSimulationService()
        {
            EditorApplication.update += Update;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += Cleanup;
        }

        internal static string Send(string controlPath, string valueJson, double holdSeconds)
        {
            if (!EnsurePlayMode(out var error)) return error;
            if (double.IsNaN(holdSeconds) || double.IsInfinity(holdSeconds)
                || holdSeconds < 0 || holdSeconds > MaximumDurationSeconds)
                return InputSystemJson.Error("invalid_input_duration",
                    $"hold_seconds must be in 0..{MaximumDurationSeconds}.");
            if (!TryResolveControl(controlPath, out var control, out var code))
                return InputSystemJson.Error(code, $"Could not resolve '{controlPath}'.");
            // The capacity check runs before the press is queued: failing after
            // the queue would leave the control held with no scheduled release.
            if (holdSeconds > 0 && SequenceLimitReached())
                return InputSystemJson.Error("input_sequence_limit",
                    "Too many input sequences are running; wait or cancel one.");
            if (!TryQueue(control, valueJson, out code))
                return InputSystemJson.Error(code, $"Unsupported value for '{controlPath}'.");

            string sequenceId = null;
            if (holdSeconds > 0)
            {
                if (!TrySchedule(new[]
                {
                    new SequenceEvent
                    {
                        at_seconds = holdSeconds,
                        control_path = controlPath,
                        value_json = ZeroJson(control)
                    }
                }, out sequenceId, out code))
                    return InputSystemJson.Error(code, "Too many input sequences are running.");
                // The press happened here, but the release lives in this
                // sequence; cancelling it must not strand the pressed control.
                Sequences[Sequences.Count - 1].Owned.Add(control);
            }

            var sb = new StringBuilder(160);
            sb.Append("\"queued\":true,\"controlPath\":")
                .Append(InputSystemJson.Esc(controlPath));
            sb.Append(",\"valueType\":").Append(InputSystemJson.Esc(control.valueType.Name));
            sb.Append(",\"releaseSequenceId\":")
                .Append(sequenceId == null ? "null" : InputSystemJson.Esc(sequenceId));
            return InputSystemJson.Ok(sb.ToString());
        }

        internal static string PlaySequence(string eventsJson)
        {
            if (!EnsurePlayMode(out var error)) return error;
            var envelope = ParseEvents(eventsJson);
            if (envelope?.events == null || envelope.events.Length == 0)
                return InputSystemJson.Error("invalid_events_json",
                    "events_json must be an array of at_seconds/control_path/value_json objects.");
            if (envelope.events.Length > MaximumEvents)
                return InputSystemJson.Error("input_sequence_too_large",
                    $"A sequence may contain at most {MaximumEvents} events.");

            foreach (var item in envelope.events)
            {
                if (item == null || item.at_seconds < 0
                    || item.at_seconds > MaximumDurationSeconds
                    || string.IsNullOrWhiteSpace(item.control_path))
                    return InputSystemJson.Error("invalid_sequence_event",
                        $"Each event needs a control path and at_seconds in 0..{MaximumDurationSeconds}.");
                if (!TryResolveControl(item.control_path, out var control, out var code))
                    return InputSystemJson.Error(code,
                        $"Could not resolve '{item.control_path}'.");
                if (!CanParse(control, item.value_json))
                    return InputSystemJson.Error("input_value_unsupported",
                        $"Unsupported value for '{item.control_path}'.");
            }

            var ordered = envelope.events.OrderBy(item => item.at_seconds).ToArray();
            if (!TrySchedule(ordered, out var id, out var scheduleError))
                return InputSystemJson.Error(scheduleError,
                    "Too many input sequences are running; wait or cancel one.");
            return InputSystemJson.Ok("\"sequenceId\":" + InputSystemJson.Esc(id)
                + ",\"eventCount\":" + ordered.Length
                + ",\"durationSeconds\":"
                + ordered.Last().at_seconds.ToString("R", CultureInfo.InvariantCulture));
        }

        internal static string Cancel(string sequenceId)
        {
            var sequence = Sequences.LastOrDefault(item => item.Id == sequenceId);
            if (sequence == null)
                return InputSystemJson.Error("input_sequence_not_found",
                    $"No input sequence named '{sequenceId}'.");
            sequence.Cancelled = true;
            ReleaseOwned(sequence);
            return InputSystemJson.Ok("\"sequenceId\":" + InputSystemJson.Esc(sequenceId)
                + ",\"cancelled\":true");
        }

        internal static string StatusJson()
        {
            var active = Sequences.Where(item => !item.Finished).ToArray();
            var sb = new StringBuilder(224);
            sb.Append("\"isPlaying\":").Append(EditorApplication.isPlaying ? "true" : "false");
            sb.Append(",\"activeSequenceCount\":").Append(active.Length);
            sb.Append(",\"createdDeviceCount\":").Append(CreatedDevices.Count);
            sb.Append(",\"heldControlCount\":").Append(HeldControls.Count);
            sb.Append(",\"lastError\":")
                .Append(LastError == null ? "null" : InputSystemJson.Esc(LastError));
            sb.Append(",\"failedSequenceCount\":")
                .Append(Sequences.Count(item => item.Error != null));
            sb.Append(",\"sequences\":[");
            for (var index = 0; index < active.Length; index++)
            {
                if (index > 0) sb.Append(',');
                var sequence = active[index];
                sb.Append("{\"id\":").Append(InputSystemJson.Esc(sequence.Id));
                sb.Append(",\"nextEvent\":").Append(sequence.NextIndex);
                sb.Append(",\"eventCount\":").Append(sequence.Events.Length).Append('}');
            }
            sb.Append(']');
            return sb.ToString();
        }

        internal static bool TryResolveControl(
            string controlPath, out InputControl control, out string error)
        {
            control = null;
            error = null;
            if (string.IsNullOrWhiteSpace(controlPath))
            {
                error = "missing_control_path";
                return false;
            }
            control = InputSystem.FindControl(controlPath);
            if (control != null) return true;

            // Layout form '<Keyboard>' / '<Gamepad>': materialize the device so a
            // control that was never touched still resolves. Anything that is not
            // a whole-device layout is an invalid path, not a missing device.
            var open = controlPath.IndexOf('<');
            var close = controlPath.IndexOf('>');
            if (open != 0 || close <= 1)
            {
                error = "invalid_control_path";
                return false;
            }
            InputDevice device = null;
            try
            {
                var layout = controlPath.Substring(1, close - 1);
                device = InputSystem.AddDevice(layout);
                CreatedDevices.Add(device);
                device.MakeCurrent();
                control = InputSystem.FindControl(controlPath);
                if (control != null) return true;
                RemoveCreatedDevice(device);
                error = "input_control_not_found";
                return false;
            }
            catch
            {
                RemoveCreatedDevice(device);
                error = "input_device_layout_not_found";
                return false;
            }
        }

        private static SequenceEnvelope ParseEvents(string eventsJson)
        {
            if (string.IsNullOrWhiteSpace(eventsJson)) return null;
            try
            {
                // The wire form is a bare array; JsonUtility needs an object root.
                return JsonUtility.FromJson<SequenceEnvelope>(
                    "{\"events\":" + eventsJson + "}");
            }
            catch
            {
                return null;
            }
        }

        private static bool SequenceLimitReached()
        {
            return Sequences.Count(item => !item.Finished) >= MaximumLiveSequences;
        }

        private static bool TrySchedule(
            SequenceEvent[] events, out string id, out string error)
        {
            id = null;
            error = null;
            if (SequenceLimitReached())
            {
                error = "input_sequence_limit";
                return false;
            }
            id = "seq_" + Guid.NewGuid().ToString("N");
            Sequences.Add(new RuntimeSequence
            {
                Id = id,
                StartedAt = EditorApplication.timeSinceStartup,
                Events = events
            });
            TrimHistory();
            return true;
        }

        private static void Update()
        {
            if (!EditorApplication.isPlaying)
            {
                WasPaused = false;
                return;
            }

            // Editor pause freezes the update loop, not the wall clock. Without
            // this shift every sequence would fire all of its overdue events on
            // resume in a single frame, collapsing press/release pairs.
            if (EditorApplication.isPaused)
            {
                if (!WasPaused)
                {
                    WasPaused = true;
                    PausedAt = EditorApplication.timeSinceStartup;
                }
                return;
            }
            if (WasPaused)
            {
                var shift = EditorApplication.timeSinceStartup - PausedAt;
                foreach (var sequence in Sequences) sequence.StartedAt += shift;
                WasPaused = false;
            }

            var now = EditorApplication.timeSinceStartup;
            for (var index = 0; index < Sequences.Count; index++)
            {
                var sequence = Sequences[index];
                if (sequence.Finished) continue;

                // At most one event per editor update. Draining the backlog in
                // one pass forces several Input System changes into the same
                // frame, where the game only observes the last value.
                if (now - sequence.StartedAt < sequence.Events[sequence.NextIndex].at_seconds)
                    continue;

                var item = sequence.Events[sequence.NextIndex++];
                if (!TryResolveControl(item.control_path, out var control, out var code)
                    || !TryQueue(control, item.value_json, out code))
                {
                    sequence.Error = code ?? "input_sequence_failed";
                    LastError = sequence.Error + " at '" + item.control_path + "'";
                    // A sequence that dies halfway keeps whatever it already
                    // pressed; let those controls go now.
                    ReleaseOwned(sequence);
                    continue;
                }
                if (!IsZeroValue(control, item.value_json))
                    sequence.Owned.Add(control);
            }
            TrimHistory();
        }

        private static bool TryQueue(InputControl control, string json, out string error)
        {
            error = null;
            if (!TryParseValue(control, json, out var value))
            {
                error = "input_value_unsupported";
                return false;
            }
            try
            {
                if (control is InputControl<float> floatControl)
                    floatControl.QueueValueChange((float)value);
                else if (control is InputControl<Vector2> vector2Control)
                    vector2Control.QueueValueChange((Vector2)value);
                else if (control is InputControl<Vector3> vector3Control)
                    vector3Control.QueueValueChange((Vector3)value);
                else if (control is InputControl<Quaternion> quaternionControl)
                    quaternionControl.QueueValueChange((Quaternion)value);
                else if (control is InputControl<int> integerControl)
                    integerControl.QueueValueChange((int)value);
                else
                {
                    error = "input_control_type_unsupported";
                    return false;
                }
                // Track only controls that are actually held. Recording the
                // zero value too made heldControlCount grow to every control
                // ever touched and re-queued zeros that were already released.
                if (IsZero(value)) HeldControls.Remove(control);
                else HeldControls[control] = ZeroJson(control);
                return true;
            }
            catch
            {
                error = "input_event_queue_failed";
                return false;
            }
        }

        private static bool IsZeroValue(InputControl control, string json)
        {
            return TryParseValue(control, json, out var value) && IsZero(value);
        }

        private static bool IsZero(object value)
        {
            switch (value)
            {
                case float number: return number == 0f;
                case int integer: return integer == 0;
                case Vector2 vector2: return vector2 == Vector2.zero;
                case Vector3 vector3: return vector3 == Vector3.zero;
                case Quaternion quaternion:
                    return quaternion.x == 0f && quaternion.y == 0f
                        && quaternion.z == 0f && quaternion.w == 0f;
                default: return false;
            }
        }

        // Let go of the controls this sequence is responsible for, unless
        // another live sequence still owns one of them.
        private static void ReleaseOwned(RuntimeSequence sequence)
        {
            foreach (var control in sequence.Owned)
            {
                if (control?.device?.added != true) continue;
                if (!HeldControls.ContainsKey(control)) continue;
                var otherOwner = Sequences.Any(other =>
                    other != sequence && !other.Finished && other.Owned.Contains(control));
                if (otherOwner) continue;
                TryQueue(control, ZeroJson(control), out _);
            }
        }

        private static bool CanParse(InputControl control, string json)
        {
            return TryParseValue(control, json, out _);
        }

        private static bool TryParseValue(InputControl control, string json, out object value)
        {
            value = null;
            var scalar = (json ?? "").Trim().Trim('"');
            if (control is InputControl<float>)
            {
                if (string.Equals(scalar, "true", StringComparison.OrdinalIgnoreCase)) scalar = "1";
                if (string.Equals(scalar, "false", StringComparison.OrdinalIgnoreCase)) scalar = "0";
                if (!float.TryParse(scalar, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var number)) return false;
                value = number;
                return true;
            }
            var values = ParseNumbers(json);
            if (control is InputControl<Vector2> && values.Length >= 2)
                value = new Vector2(values[0], values[1]);
            else if (control is InputControl<Vector3> && values.Length >= 3)
                value = new Vector3(values[0], values[1], values[2]);
            else if (control is InputControl<Quaternion> && values.Length >= 4)
                value = new Quaternion(values[0], values[1], values[2], values[3]);
            else if (control is InputControl<int>
                && int.TryParse(scalar, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var integer)) value = integer;
            return value != null;
        }

        private static float[] ParseNumbers(string json)
        {
            return (json ?? "").Trim().Trim('[', ']').Split(',')
                .Select(part => float.TryParse(part.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var value) ? value : float.NaN)
                .Where(value => !float.IsNaN(value)).ToArray();
        }

        private static string ZeroJson(InputControl control)
        {
            if (control is InputControl<Vector2>) return "[0,0]";
            if (control is InputControl<Vector3>) return "[0,0,0]";
            if (control is InputControl<Quaternion>) return "[0,0,0,0]";
            return "0";
        }

        private static bool EnsurePlayMode(out string error)
        {
            error = EditorApplication.isPlaying ? null : InputSystemJson.Error(
                "play_mode_required", "Enter Play Mode before sending or replaying input.");
            return error == null;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingPlayMode) return;
            Cleanup();
        }

        private static void Cleanup()
        {
            // Release before cancelling: the zero event for a hold_seconds send
            // lives in a scheduled sequence, and cancelling first would strand
            // the control in its pressed state. Iterate a copy: queueing the
            // zero value removes the entry from the dictionary.
            var held = HeldControls.ToArray();
            HeldControls.Clear();
            foreach (var item in held)
            {
                if (item.Key == null || item.Key.device?.added != true) continue;
                TryQueue(item.Key, item.Value, out _);
            }
            LastError = null;
            WasPaused = false;

            foreach (var sequence in Sequences) sequence.Cancelled = true;
            foreach (var device in CreatedDevices.ToArray())
                RemoveCreatedDevice(device);
            CreatedDevices.Clear();
        }

        private static void RemoveCreatedDevice(InputDevice device)
        {
            if (device?.added == true) InputSystem.RemoveDevice(device);
            CreatedDevices.Remove(device);
        }

        private static void TrimHistory()
        {
            while (Sequences.Count > MaximumRetainedSequences)
            {
                var index = Sequences.FindIndex(item => item.Finished);
                if (index < 0) break;
                Sequences.RemoveAt(index);
            }
        }
    }
}
#endif
