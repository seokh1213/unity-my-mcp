using System.ComponentModel;
using System.Text;

namespace UnityOpenMcpBridge
{
    [BridgeToolType]
    public static class BridgeJobTools
    {
        [BridgeTool("unity_open_mcp_job_get",
            Title = "Get Durable Job",
            IsMutating = false,
            ReadOnlyHint = true,
            Gate = GateMode.Off)]
        [Description("Read one durable Unity Editor job by its job_id (dashed or 32-character GUID).")]
        public static string Get(string job_id = null)
        {
            if (string.IsNullOrEmpty(job_id))
                return Error("missing_parameter", "job_id is required.");
            var record = BridgeJobStore.Get(job_id);
            return record == null
                ? Error("job_not_found", $"Unknown job: {job_id}")
                : "{\"job\":" + BridgeJobStore.ToJson(record) + "}";
        }

        [BridgeTool("unity_open_mcp_job_list",
            Title = "List Durable Jobs",
            IsMutating = false,
            ReadOnlyHint = true,
            Gate = GateMode.Off)]
        [Description("List durable Unity Editor jobs, optionally filtered by status.")]
        public static string List(string status = null, int max_results = 50)
        {
            var records = BridgeJobStore.List(status, max_results);
            var sb = new StringBuilder(256);
            sb.Append("{\"count\":").Append(records.Count).Append(",\"jobs\":[");
            for (int i = 0; i < records.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(BridgeJobStore.ToJson(records[i]));
            }
            sb.Append("]}");
            return sb.ToString();
        }

        [BridgeTool("unity_open_mcp_job_cancel",
            Title = "Cancel Durable Job",
            IsMutating = false,
            ReadOnlyHint = false,
            IdempotentHint = true,
            Gate = GateMode.Off)]
        [Description("Cancel a queued or running durable Unity Editor job. Unknown ids return job_not_found; cancelled:false means the job was already terminal.")]
        public static string Cancel(string job_id = null)
        {
            if (string.IsNullOrEmpty(job_id))
                return Error("missing_parameter", "job_id is required.");
            if (!BridgeJobStore.Exists(job_id))
                return Error("job_not_found", $"Unknown job: {job_id}");
            var cancelled = BridgeJobStore.Cancel(job_id);
            return "{\"jobId\":" + BridgeJson.EscapeString(job_id)
                + ",\"cancelled\":" + (cancelled ? "true" : "false") + "}";
        }

        private static string Error(string code, string message)
        {
            return "{\"error\":{\"code\":" + BridgeJson.EscapeString(code)
                + ",\"message\":" + BridgeJson.EscapeString(message) + "}}";
        }
    }
}
