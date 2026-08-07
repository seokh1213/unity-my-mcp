using System;
using System.Net;

namespace UnityOpenMcpBridge
{
    internal static class BridgePromptHttp
    {
        internal static void SendList(HttpListenerContext context)
        {
            BridgeHttpResponse.SendJson(context, 200, BridgeCatalogJson.PromptList());
        }

        internal static void Dispatch(HttpListenerContext context, string name)
        {
            if (!BridgePromptRegistry.TryGet(name, out var entry))
            {
                BridgeHttpResponse.SendJsonError(
                    context, 404, "prompt_not_found", $"Unknown prompt: {name}");
                return;
            }

            var body = BridgeRequestBody.ReadRequestBody(context.Request);
            try
            {
                var task = MainThreadDispatcher.EnqueueAsync(() =>
                {
                    var arguments = BridgeMethodBinder.Bind(entry.Parameters, body);
                    if (arguments == null)
                        throw new ArgumentException($"Required argument missing for prompt '{name}'");
                    var result = entry.Method.Invoke(entry.GetInstance(), arguments);
                    return result?.ToString() ?? string.Empty;
                }, BridgeRequestBody.DefaultTimeoutMs);

                var content = task.Result;
                var json = "{\"description\":"
                    + (entry.Description == null ? "null" : BridgeJson.EscapeString(entry.Description))
                    + ",\"role\":" + BridgeJson.EscapeString(entry.Role)
                    + ",\"text\":" + BridgeJson.EscapeString(content) + "}";
                BridgeHttpResponse.SendJson(context, 200, json);
            }
            catch (Exception exception)
            {
                var message = exception is AggregateException aggregate
                    ? aggregate.InnerException?.Message
                    : exception.Message;
                BridgeHttpResponse.SendJsonError(
                    context, 500, "execution_error", message ?? exception.Message);
            }
        }
    }
}
