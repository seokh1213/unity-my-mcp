using System;

namespace UnityOpenMcpBridge
{
    public static class BridgeJobStatus
    {
        public const string Queued = "queued";
        public const string Running = "running";
        public const string Completed = "completed";
        public const string Failed = "failed";
        public const string Cancelled = "cancelled";
    }

    public sealed class BridgeJobContext
    {
        public string Id { get; }
        public string Kind { get; }
        public string PayloadJson { get; }
        public string StateJson { get; }
        public float Progress { get; }

        internal BridgeJobContext(BridgeJobRecord record)
        {
            Id = record.id;
            Kind = record.kind;
            PayloadJson = record.payloadJson;
            StateJson = record.stateJson;
            Progress = record.progress;
        }
    }

    public sealed class BridgeJobStepResult
    {
        internal string Status { get; private set; }
        internal float Progress { get; private set; }
        internal string StateJson { get; private set; }
        internal string ResultJson { get; private set; }
        internal string Message { get; private set; }
        internal double DelaySeconds { get; private set; }

        public static BridgeJobStepResult Continue(
            float progress, string stateJson = null, string message = null,
            double delaySeconds = 0)
        {
            return new BridgeJobStepResult
            {
                Status = BridgeJobStatus.Running,
                Progress = progress,
                StateJson = stateJson,
                Message = message,
                DelaySeconds = Math.Max(0, delaySeconds),
            };
        }

        public static BridgeJobStepResult Complete(
            string resultJson = null, string message = null)
        {
            return new BridgeJobStepResult
            {
                Status = BridgeJobStatus.Completed,
                Progress = 1f,
                ResultJson = resultJson,
                Message = message,
            };
        }

        public static BridgeJobStepResult Fail(string message, string resultJson = null)
        {
            return new BridgeJobStepResult
            {
                Status = BridgeJobStatus.Failed,
                ResultJson = resultJson,
                Message = message,
            };
        }
    }

    [Serializable]
    internal sealed class BridgeJobRecord
    {
        public string id;
        public string kind;
        public string title;
        public string status;
        public float progress;
        public string message;
        public string payloadJson;
        public string stateJson;
        public string resultJson;
        public string createdAt;
        public string updatedAt;
        public string nextRunAt;
        public int attempts;
        // Domain that last ran this job, and how many times it resumed in a
        // different domain. A reload inside every step (new domain each tick)
        // is the restart loop the runner caps; a long job in one domain is not.
        public int domainId;
        public int restarts;
    }

    public static class BridgeJobs
    {
        public static string Enqueue(
            string kind, string payloadJson = null, string title = null)
        {
            return BridgeJobStore.Enqueue(kind, payloadJson, title).id;
        }

        public static bool Cancel(string jobId)
        {
            return BridgeJobStore.Cancel(jobId);
        }
    }
}
