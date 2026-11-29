// Input System — play-mode input recording + replay (InputEventTrace).
//
// Compile-gated by UNITY_OPEN_MCP_EXT_INPUTSYSTEM. Recordings are bounded
// .inputtrace files under Library/UnityOpenMCP/InputRecordings, so they never
// enter source control. Replay reconstructs devices by default (the trace maps
// every recorded device to a new instance) so a capture taken on one machine's
// layout replays on another.
//
// Runtime-only and gate-free. A recording left open when play mode exits is
// auto-stopped and persisted instead of being lost.
#if UNITY_OPEN_MCP_EXT_INPUTSYSTEM
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine.InputSystem.LowLevel;

namespace UnityOpenMcpBridge.Extensions.InputSystemExt
{
    [InitializeOnLoad]
    internal static class InputRecordingService
    {
        private const string RecordingDirectory = "Library/UnityOpenMCP/InputRecordings";
        private static InputEventTrace activeTrace;
        private static string activeRecordingId;
        private static string activeDevicePath;
        private static InputEventTrace replayTrace;
        private static InputEventTrace.ReplayController replayController;
        private static string replayRecordingId;
        private static string replayMode;

        static InputRecordingService()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += Cleanup;
        }

        internal static string Start(string recordingId, string devicePath, int bufferMb)
        {
            if (!EditorApplication.isPlaying)
                return InputSystemJson.Error("play_mode_required",
                    "Enter Play Mode before recording input.");
            if (activeTrace != null)
                return InputSystemJson.Error("input_recording_active",
                    $"Recording '{activeRecordingId}' is already active.");
            if (!TryNormalizeId(recordingId, out var id, out var error)) return error;
            var path = FullPath(id);
            if (File.Exists(path))
                return InputSystemJson.Error("input_recording_exists",
                    $"Recording '{id}' already exists.");

            bufferMb = Math.Max(1, Math.Min(bufferMb, 64));
            try
            {
                var bytes = (long)bufferMb * 1024 * 1024;
                if (!string.IsNullOrWhiteSpace(devicePath))
                {
                    // A device/control filter narrows the trace to that device.
                    if (!InputSimulationService.TryResolveControl(
                        devicePath, out var control, out var code))
                        return InputSystemJson.Error(code,
                            $"Could not resolve device/control path '{devicePath}'.");
                    activeTrace = new InputEventTrace(control.device, bytes);
                }
                else
                {
                    activeTrace = new InputEventTrace(bytes);
                }
                activeTrace.recordFrameMarkers = true;
                activeTrace.Enable();
                activeRecordingId = id;
                activeDevicePath = devicePath;
                return InputSystemJson.Ok(
                    "\"recordingId\":" + InputSystemJson.Esc(id)
                    + ",\"devicePath\":" + NullableJson(devicePath)
                    + ",\"bufferMb\":" + bufferMb
                    + ",\"recording\":true");
            }
            catch (Exception exception)
            {
                DisposeActiveTrace();
                return InputSystemJson.Error("input_recording_start_failed", exception.Message);
            }
        }

        internal static string Stop()
        {
            if (activeTrace == null)
                return InputSystemJson.Error("input_recording_not_active",
                    "No input recording is active.");
            return StopActive(autoStopped: false);
        }

        internal static string List(int maxResults)
        {
            maxResults = Math.Max(1, Math.Min(maxResults, 500));
            var directory = FullDirectory();
            var files = Directory.Exists(directory)
                ? new DirectoryInfo(directory).GetFiles("*.inputtrace")
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .Take(maxResults).ToArray()
                : Array.Empty<FileInfo>();
            var sb = new StringBuilder(512);
            sb.Append("\"count\":").Append(files.Length).Append(",\"recordings\":[");
            for (var index = 0; index < files.Length; index++)
            {
                if (index > 0) sb.Append(',');
                var file = files[index];
                sb.Append("{\"recordingId\":")
                    .Append(InputSystemJson.Esc(Path.GetFileNameWithoutExtension(file.Name)));
                sb.Append(",\"path\":").Append(InputSystemJson.Esc(RelativePath(file.Name)));
                sb.Append(",\"bytes\":").Append(file.Length);
                sb.Append(",\"modifiedUtc\":")
                    .Append(InputSystemJson.Esc(file.LastWriteTimeUtc.ToString("O"))).Append('}');
            }
            sb.Append(']');
            return InputSystemJson.Ok(sb.ToString());
        }

        internal static string Replay(string recordingId, string mode, bool mapToNewDevices)
        {
            if (!EditorApplication.isPlaying)
                return InputSystemJson.Error("play_mode_required",
                    "Enter Play Mode before replaying input.");
            if (replayController != null)
                return InputSystemJson.Error("input_replay_active",
                    $"Recording '{replayRecordingId}' is already replaying.");
            if (!TryNormalizeId(recordingId, out var id, out var error)) return error;
            var path = FullPath(id);
            if (!File.Exists(path) || !HasExactFileName(id))
                return InputSystemJson.Error("input_recording_not_found",
                    $"No recording named '{id}'.");
            var normalizedMode = (mode ?? "timed").Trim().ToLowerInvariant();
            if (normalizedMode != "timed" && normalizedMode != "frames"
                && normalizedMode != "immediate")
                return InputSystemJson.Error("invalid_replay_mode",
                    "mode must be timed, frames, or immediate.");

            try
            {
                replayTrace = new InputEventTrace();
                replayTrace.ReadFrom(path);
                var eventCount = replayTrace.eventCount;
                replayController = replayTrace.Replay();
                if (mapToNewDevices)
                    replayController.WithAllDevicesMappedToNewInstances();
                replayRecordingId = id;
                replayMode = normalizedMode;
                replayController.OnFinished(FinishReplay);
                if (normalizedMode == "frames") replayController.PlayAllFramesOneByOne();
                else if (normalizedMode == "immediate") replayController.PlayAllEvents();
                else replayController.PlayAllEventsAccordingToTimestamps();

                return InputSystemJson.Ok(
                    "\"recordingId\":" + InputSystemJson.Esc(id)
                    + ",\"mode\":" + InputSystemJson.Esc(normalizedMode)
                    + ",\"eventCount\":" + eventCount
                    + ",\"mapToNewDevices\":" + (mapToNewDevices ? "true" : "false")
                    + ",\"replaying\":" + (replayController != null ? "true" : "false"));
            }
            catch (Exception exception)
            {
                DisposeReplay();
                return InputSystemJson.Error("input_replay_failed", exception.Message);
            }
        }

        internal static string StopReplay()
        {
            var id = replayRecordingId;
            if (replayController == null)
                return InputSystemJson.Ok("\"stopped\":false,\"reason\":\"no_active_replay\"");
            DisposeReplay();
            return InputSystemJson.Ok("\"stopped\":true,\"recordingId\":"
                + InputSystemJson.Esc(id));
        }

        internal static string StatusJson()
        {
            var sb = new StringBuilder(192);
            sb.Append("\"recording\":").Append(activeTrace != null ? "true" : "false");
            sb.Append(",\"recordingId\":").Append(NullableJson(activeRecordingId));
            sb.Append(",\"recordingDevicePath\":").Append(NullableJson(activeDevicePath));
            sb.Append(",\"recordedEventCount\":")
                .Append(activeTrace?.eventCount ?? 0);
            sb.Append(",\"replaying\":").Append(replayController != null ? "true" : "false");
            sb.Append(",\"replayRecordingId\":").Append(NullableJson(replayRecordingId));
            sb.Append(",\"replayMode\":").Append(NullableJson(replayMode));
            sb.Append(",\"replayPosition\":").Append(replayController?.position ?? 0);
            return sb.ToString();
        }

        private static string StopActive(bool autoStopped)
        {
            var trace = activeTrace;
            var id = activeRecordingId;
            var path = FullPath(id);
            long eventCount;
            try
            {
                trace.Disable();
                // Read the count while the trace is alive; Dispose() runs in
                // the finally below and owns the native buffer.
                eventCount = trace.eventCount;
                Directory.CreateDirectory(FullDirectory());
                trace.WriteTo(path);
            }
            catch (Exception exception)
            {
                return InputSystemJson.Error("input_recording_save_failed", exception.Message);
            }
            finally
            {
                DisposeActiveTrace();
            }

            // The trace is already on disk; a failing stat must not turn that
            // into a save failure the caller would retry (and cannot, since the
            // trace was disposed).
            long? bytes;
            try { bytes = new FileInfo(path).Length; }
            catch { bytes = null; }

            return InputSystemJson.Ok(
                "\"recordingId\":" + InputSystemJson.Esc(id)
                + ",\"path\":" + InputSystemJson.Esc(RelativePath(id + ".inputtrace"))
                + ",\"eventCount\":" + eventCount.ToString(CultureInfo.InvariantCulture)
                + ",\"bytes\":" + (bytes?.ToString(CultureInfo.InvariantCulture) ?? "null")
                + ",\"autoStopped\":" + (autoStopped ? "true" : "false"));
        }

        private static readonly string[] ReservedNames =
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        private static bool TryNormalizeId(
            string requested, out string recordingId, out string error)
        {
            recordingId = string.IsNullOrWhiteSpace(requested)
                ? "recording_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff",
                    CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N")
                : requested.Trim();
            if (recordingId.Length > 80 || recordingId.Any(character =>
                !char.IsLetterOrDigit(character) && character != '-'
                && character != '_' && character != '.'))
            {
                error = InputSystemJson.Error("invalid_recording_id",
                    "recording_id may contain only letters, digits, '.', '-', and '_' (max 80).");
                return false;
            }
            // A leading or trailing dot produces a hidden file or a name the
            // shell and some platforms treat specially.
            if (recordingId.StartsWith(".", StringComparison.Ordinal)
                || recordingId.EndsWith(".", StringComparison.Ordinal))
            {
                error = InputSystemJson.Error("invalid_recording_id",
                    "recording_id must not start or end with '.'.");
                return false;
            }
            // Windows reserves these names with any extension: "NUL" would open
            // the null device and the trace would be silently discarded.
            var stem = recordingId.Split('.')[0];
            if (ReservedNames.Contains(stem, StringComparer.OrdinalIgnoreCase))
            {
                error = InputSystemJson.Error("invalid_recording_id",
                    $"recording_id '{stem}' is a reserved device name.");
                return false;
            }
            error = null;
            return true;
        }

        private static string FullDirectory()
        {
            return Path.GetFullPath(RecordingDirectory);
        }

        // macOS and Windows filesystems match names case-insensitively, so
        // File.Exists("FOO") would open "foo.inputtrace" and replay someone
        // else's recording. Require the stored name to match exactly.
        private static bool HasExactFileName(string recordingId)
        {
            try
            {
                var expected = recordingId + ".inputtrace";
                foreach (var file in Directory.GetFiles(FullDirectory(), "*.inputtrace"))
                    if (string.Equals(Path.GetFileName(file), expected, StringComparison.Ordinal))
                        return true;
            }
            catch
            {
                // A missing directory is reported as "not found" by the caller.
            }
            return false;
        }

        private static string FullPath(string recordingId)
        {
            return Path.Combine(FullDirectory(), recordingId + ".inputtrace");
        }

        private static string RelativePath(string fileName)
        {
            return RecordingDirectory + "/" + fileName;
        }

        private static string NullableJson(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "null" : InputSystemJson.Esc(value);
        }

        private static void FinishReplay()
        {
            DisposeReplay();
        }

        private static void DisposeActiveTrace()
        {
            activeTrace?.Dispose();
            activeTrace = null;
            activeRecordingId = null;
            activeDevicePath = null;
        }

        private static void DisposeReplay()
        {
            var controller = replayController;
            replayController = null;
            controller?.Dispose();
            replayTrace?.Dispose();
            replayTrace = null;
            replayRecordingId = null;
            replayMode = null;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingPlayMode) return;
            Cleanup();
        }

        private static void Cleanup()
        {
            if (activeTrace != null) StopActive(autoStopped: true);
            DisposeReplay();
        }
    }
}
#endif
