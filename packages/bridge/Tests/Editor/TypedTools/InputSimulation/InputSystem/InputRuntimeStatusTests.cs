#if UNITY_OPEN_MCP_EXT_INPUTSYSTEM
using NUnit.Framework;
using UnityOpenMcpBridge.Extensions.InputSystemExt;

namespace UnityOpenMcpBridge.Tests.Extensions.InputSimulation
{
    public class InputRuntimeStatusTests
    {
        [Test]
        public void RuntimeStatus_ReportsHeldAndFailureCounters()
        {
            // Recovery paths are invisible without these counters: a sequence
            // that failed mid-flight and a control still held at play-mode exit
            // used to leave no trace in the status payload.
            var json = InputRuntimeTools.RuntimeStatus();
            StringAssert.Contains("\"simulation\":{", json);
            StringAssert.Contains("\"heldControlCount\":", json);
            StringAssert.Contains("\"failedSequenceCount\":", json);
            StringAssert.Contains("\"lastError\":", json);
            StringAssert.Contains("\"capture\":{", json);
        }
    }
}
#endif
