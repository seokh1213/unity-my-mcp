using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace UnityOpenMcpBridge
{
    internal static class BridgeJobRunner
    {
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
                _nextPollAt = EditorApplication.timeSinceStartup + 2;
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
