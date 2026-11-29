using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace UnityOpenMcpBridge
{
    internal static class BridgeCatalogJson
    {
        internal static string ToolDefinition(BridgeToolEntry entry)
        {
            var description = entry.Method
                .GetCustomAttribute<DescriptionAttribute>()?.Description;
            var sb = new StringBuilder(512);
            sb.Append('{');
            Property(sb, "name", entry.Name, first: true);
            Property(sb, "title", entry.Title);
            Property(sb, "description", description);
            sb.Append(",\"isMutating\":").Append(entry.IsMutating ? "true" : "false");
            Property(sb, "group", entry.Group);
            Property(sb, "lifecycle", entry.Lifecycle.ToString());
            sb.Append(",\"inputSchema\":").Append(InputSchema(entry));
            sb.Append(",\"annotations\":{");
            sb.Append("\"readOnlyHint\":").Append(entry.ReadOnlyHint ? "true" : "false");
            sb.Append(",\"idempotentHint\":").Append(entry.IdempotentHint ? "true" : "false");
            sb.Append(",\"destructiveHint\":").Append(entry.DestructiveHint ? "true" : "false");
            sb.Append("}}");
            return sb.ToString();
        }

        internal static string PromptList()
        {
            var prompts = BridgePromptRegistry.All();
            var sb = new StringBuilder(256);
            sb.Append('[');
            for (int i = 0; i < prompts.Count; i++)
            {
                if (i > 0) sb.Append(',');
                var prompt = prompts[i];
                sb.Append('{');
                Property(sb, "name", prompt.Name, first: true);
                Property(sb, "title", prompt.Title);
                Property(sb, "description", prompt.Description);
                Property(sb, "role", prompt.Role);
                sb.Append(",\"arguments\":[");
                AppendPromptArguments(sb, prompt.Parameters);
                sb.Append("]}");
            }
            sb.Append(']');
            return sb.ToString();
        }

        private static string InputSchema(BridgeToolEntry entry)
        {
            var properties = new List<string>();
            var required = new List<string>();
            foreach (var parameter in entry.Parameters)
            {
                var name = BridgeMethodBinder.ToWireName(parameter.Name);
                properties.Add(ParameterSchema(entry, parameter, name));
                if (!parameter.HasDefaultValue) required.Add(name);
            }

            AddTransportProperties(entry, properties, required);
            var sb = new StringBuilder(384);
            sb.Append("{\"type\":\"object\",\"properties\":{");
            sb.Append(string.Join(",", properties));
            sb.Append('}');
            if (required.Count > 0)
            {
                sb.Append(",\"required\":[");
                for (int i = 0; i < required.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(BridgeJson.EscapeString(required[i]));
                }
                sb.Append(']');
            }
            sb.Append(",\"additionalProperties\":false}");
            return sb.ToString();
        }

        private static string ParameterSchema(
            BridgeToolEntry entry, ParameterInfo parameter, string name)
        {
            var sb = new StringBuilder(96);
            sb.Append(BridgeJson.EscapeString(name)).Append(":{");
            AppendTypeSchema(sb, parameter.ParameterType);
            var description = entry.GetParameterDescription(parameter);
            if (!string.IsNullOrEmpty(description))
                Property(sb, "description", description);
            if (parameter.HasDefaultValue && parameter.DefaultValue != null)
            {
                sb.Append(",\"default\":").Append(DefaultJson(parameter.DefaultValue));
            }
            sb.Append('}');
            return sb.ToString();
        }

        private static void AppendTypeSchema(StringBuilder sb, Type rawType)
        {
            var type = Nullable.GetUnderlyingType(rawType) ?? rawType;
            if (type.IsEnum)
            {
                sb.Append("\"type\":\"string\",\"enum\":[");
                var names = Enum.GetNames(type);
                for (int i = 0; i < names.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(BridgeJson.EscapeString(names[i]));
                }
                sb.Append(']');
                return;
            }

            if (type == typeof(bool)) sb.Append("\"type\":\"boolean\"");
            else if (type == typeof(int))
                sb.Append("\"type\":\"integer\"");
            else if (type == typeof(long))
                sb.Append("\"type\":\"string\",\"pattern\":\"^-?[0-9]+$\"");
            else if (type == typeof(float) || type == typeof(double) || type == typeof(decimal))
                sb.Append("\"type\":\"number\"");
            else if (type == typeof(string[]))
                sb.Append("\"type\":\"array\",\"items\":{\"type\":\"string\"}");
            else sb.Append("\"type\":\"string\"");
        }

        private static void AddTransportProperties(
            BridgeToolEntry entry, List<string> properties, List<string> required)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var parameter in entry.Parameters)
                names.Add(BridgeMethodBinder.ToWireName(parameter.Name));

            var requiresMutationScope = entry.IsMutating && entry.Gate != GateMode.Off;
            if (requiresMutationScope && !names.Contains("paths_hint"))
            {
                properties.Add("\"paths_hint\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"Project paths affected by this mutation.\"}");
                required.Add("paths_hint");
            }
            else if (requiresMutationScope && names.Contains("paths_hint")
                && !required.Contains("paths_hint"))
            {
                required.Add("paths_hint");
            }
            if (!names.Contains("gate"))
                properties.Add("\"gate\":{\"type\":\"string\",\"enum\":[\"off\",\"warn\",\"enforce\"]}");
            if (!names.Contains("timeout_ms"))
                properties.Add("\"timeout_ms\":{\"type\":\"integer\",\"minimum\":1000,\"default\":30000}");
        }

        private static void AppendPromptArguments(StringBuilder sb, ParameterInfo[] parameters)
        {
            for (int i = 0; i < parameters.Length; i++)
            {
                if (i > 0) sb.Append(',');
                var parameter = parameters[i];
                sb.Append('{');
                Property(sb, "name", BridgeMethodBinder.ToWireName(parameter.Name), first: true);
                var description = parameter.GetCustomAttribute<DescriptionAttribute>()?.Description;
                Property(sb, "description", description);
                sb.Append(",\"required\":").Append(parameter.HasDefaultValue ? "false" : "true");
                sb.Append('}');
            }
        }

        private static string DefaultJson(object value)
        {
            if (value is bool boolean) return boolean ? "true" : "false";
            if (value is string text) return BridgeJson.EscapeString(text);
            if (value.GetType().IsEnum) return BridgeJson.EscapeString(value.ToString());
            if (value is IFormattable formattable)
                return formattable.ToString(null, CultureInfo.InvariantCulture);
            return BridgeJson.EscapeString(value.ToString());
        }

        private static void Property(
            StringBuilder sb, string name, string value, bool first = false)
        {
            if (!first) sb.Append(',');
            sb.Append(BridgeJson.EscapeString(name)).Append(':');
            sb.Append(value == null ? "null" : BridgeJson.EscapeString(value));
        }
    }
}
