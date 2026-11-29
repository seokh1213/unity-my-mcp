using System;
using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace UnityOpenMcpBridge.MetaTools
{
    public static class RestrictedCSharpTool
    {
        private const long MaximumExecutionMilliseconds = 5000;

        public static ToolDispatchResult Execute(string body)
        {
            var expression = JsonBody.GetString(body, "expression");
            if (!RestrictedCSharpPolicy.Validate(
                expression, out var errorCode, out var policyError))
                return ToolDispatchResult.Fail(errorCode, policyError);

            if (!RoslynHost.Initialize())
                return ToolDispatchResult.Fail("roslyn_unavailable",
                    "Could not load Roslyn compiler assemblies from the Unity installation. "
                    + (RoslynHost.LastInitError ?? "Roslyn compiler files were not found."));

            var source = BuildSource(expression);
            var (pe, errors) = RoslynHost.Compile(source);
            if (pe == null)
                return ToolDispatchResult.Fail("compilation_error",
                    errors ?? "Unknown restricted-query compilation error.");

            try
            {
                // 1.7.1 keeps ExecuteCSharpTool.LoadSnippetAssembly private and
                // source-keyed, so load the fresh PE directly. The resulting
                // assembly has an empty Location, which is outside the Roslyn
                // reference-cache key and therefore cannot force a rebuild.
                var assembly = Assembly.Load(pe);
                var type = assembly.GetType("UnityOpenMcpRestrictedSnippet.Query");
                var method = type?.GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
                if (method == null)
                    return ToolDispatchResult.Fail("execution_error",
                        "Compiled restricted-query entry point was not found.");

                var stopwatch = Stopwatch.StartNew();
                var result = method.Invoke(null, null);
                stopwatch.Stop();
                if (stopwatch.ElapsedMilliseconds > MaximumExecutionMilliseconds)
                    return ToolDispatchResult.Fail("restricted_query_budget_exceeded",
                        $"The bounded query took {stopwatch.ElapsedMilliseconds}ms; "
                        + $"the limit is {MaximumExecutionMilliseconds}ms.");

                var valueJson = OutputSerializer.Serialize(result, BuildOptions(body)) ?? "null";
                if (!BridgeJson.IsValidJsonObject(valueJson))
                    return ToolDispatchResult.Fail("execution_error",
                        "Restricted query output could not be serialized safely.");

                return ToolDispatchResult.Ok(
                    "{\"value\":" + valueJson
                    + ",\"elapsedMs\":" + stopwatch.ElapsedMilliseconds
                    + ",\"policy\":\"read_only_snapshots\"}");
            }
            catch (TargetInvocationException exception)
            {
                return ToolDispatchResult.Fail("execution_error",
                    exception.InnerException?.Message ?? exception.Message);
            }
            catch (Exception exception)
            {
                return ToolDispatchResult.Fail("execution_error", exception.Message);
            }
        }

        private static SerializeOptions BuildOptions(string body)
        {
            return new SerializeOptions
            {
                MaxDepth = Math.Max(1, Math.Min(JsonBody.GetInt(body, "max_depth", 4), 6)),
                MaxListItems = Math.Max(1, Math.Min(JsonBody.GetInt(body, "max_items", 100), 500)),
            };
        }

        private static string BuildSource(string expression)
        {
            var source = new StringBuilder(expression.Length + 480);
            source.AppendLine("using System;");
            source.AppendLine("using System.Linq;");
            source.AppendLine("using System.Collections.Generic;");
            source.AppendLine("using UnityOpenMcpBridge.MetaTools;");
            source.AppendLine("namespace UnityOpenMcpRestrictedSnippet {");
            source.AppendLine("  public static class Query {");
            source.AppendLine("    private static readonly RestrictedCSharpQueryContext Q = new RestrictedCSharpQueryContext();");
            source.AppendLine("    public static object Run() {");
            source.Append("      return (object)(").Append(expression).AppendLine(");");
            source.AppendLine("    }");
            source.AppendLine("  }");
            source.AppendLine("}");
            return source.ToString();
        }
    }
}
