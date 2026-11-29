using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace UnityOpenMcpBridge
{
    internal static class BridgeJobRunner
    {
        // Incremented per invocation. A job that keeps yielding Continue is
        // legitimate, so the cap only catches a pathological restart loop (a
        // domain reload inside a synchronous handler, repeatedly).
        private const int MaximumAttempts = 1000;
        private static double _nextPollAt;

        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            if (Application.isBatchMode) return;
            BridgeJobRegistry.Scan();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < _nextPollAt) return;
            _nextPollAt = EditorApplication.timeSinceStartup + 0.25;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

            var record = BridgeJobStore.NextRunnable();
            if (record == null) return;
            if (!BridgeJobRegistry.TryGet(record.kind, out var handler))
            {
                // Retrying forever hides a job whose handler no longer exists.
                BridgeJobStore.Apply(record, BridgeJobStepResult.Fail(
                    "unknown_job_kind: no [BridgeJobHandler] for '" + record.kind + "'."));
                return;
            }
            if (record.attempts >= MaximumAttempts)
            {
                BridgeJobStore.Apply(record, BridgeJobStepResult.Fail(
                    "job_attempt_limit: the job restarted " + record.attempts
                    + " times without finishing (domain reload loop?)."));
                return;
            }

            try
            {
                BridgeJobStore.MarkRunning(record);
                var result = handler.Invoke(new BridgeJobContext(record));
                BridgeJobStore.Apply(record, result);
            }
            catch (TargetInvocationException exception)
            {
                var message = exception.InnerException?.Message ?? exception.Message;
                BridgeJobStore.Apply(record, BridgeJobStepResult.Fail(message));
            }
            catch (Exception exception)
            {
                BridgeJobStore.Apply(record, BridgeJobStepResult.Fail(exception.Message));
            }
        }
    }
}
