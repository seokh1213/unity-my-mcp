#if UNITY_OPEN_MCP_EXT_INPUTSYSTEM
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityOpenMcpBridge.Extensions.InputSystemExt;

namespace UnityOpenMcpBridge.Tests.Extensions.InputSystemExt
{
    public class InputRuntimeToolsTests
    {
        private const string RecordingId = "test_input_runtime_roundtrip";

        [UnityTest]
        public IEnumerator PlayMode_SendRecordAndReplayRoundTrip()
        {
            yield return new EnterPlayMode();

            var invalidDuration = InputRuntimeTools.InputSend(
                "<Keyboard>/space", "1", 301);
            StringAssert.Contains("invalid_input_duration", invalidDuration);
            yield return null;
            Assert.Less(Keyboard.current.spaceKey.ReadValue(), 0.5f,
                "Rejected input must not queue a partial key press.");

            var invalidControl = InputRuntimeTools.InputSend(
                "<Keyboard>/notAControl", "1");
            StringAssert.Contains("input_control_not_found", invalidControl);
            StringAssert.Contains("\"createdDeviceCount\":0",
                InputRuntimeTools.RuntimeStatus());

            var record = InputRuntimeTools.RecordStart(RecordingId, "<Keyboard>", 1);
            StringAssert.Contains("\"status\":\"ok\"", record);
            var send = InputRuntimeTools.InputSend("<Keyboard>/space", "1", 0.1);
            StringAssert.Contains("\"queued\":true", send);

            yield return null;
            Assert.Greater(Keyboard.current.spaceKey.ReadValue(), 0.5f);
            yield return new WaitForSecondsRealtime(0.2f);
            yield return null;
            Assert.Less(Keyboard.current.spaceKey.ReadValue(), 0.5f);

            var stop = InputRuntimeTools.RecordStop();
            StringAssert.Contains(RecordingId, stop);
            StringAssert.Contains(".inputtrace", stop);
            StringAssert.Contains(RecordingId, InputRuntimeTools.RecordingsList());

            var replay = InputRuntimeTools.Replay(RecordingId, "immediate", false);
            StringAssert.Contains("\"status\":\"ok\"", replay);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            InputRuntimeTools.ReplayStop();
            if (EditorApplication.isPlaying) yield return new ExitPlayMode();
            var path = Path.GetFullPath(
                "Library/UnityOpenMCP/InputRecordings/" + RecordingId + ".inputtrace");
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
#endif
