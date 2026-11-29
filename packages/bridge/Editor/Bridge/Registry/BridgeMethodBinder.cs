using System;
using System.Reflection;

namespace UnityOpenMcpBridge
{
    // The one argument-binding path for every wire entry point that invokes a
    // method by reflection: the typed tool registry (BridgeToolRegistry) and
    // project-defined [BridgePrompt] methods (BridgePromptHttp). Both resolve a
    // named wire argument with the same rules, so a missing value, a declared
    // default, a nullable parameter and a JSON type conversion cannot behave
    // differently on the two surfaces.
    internal static class BridgeMethodBinder
    {
        internal static object[] Bind(ParameterInfo[] parameters, string body)
        {
            if (parameters.Length == 0)
                return Array.Empty<object>();

            // A nested patch/condition payload (JsonBody.PatchArrayKeys) may
            // carry keys that share a parameter's name; read from the depth-1
            // projection so a nested key never shadows a top-level one. Bodies
            // without such a key are returned unchanged.
            var scope = JsonBody.SelectorScope(body);

            var arguments = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i];
                var name = ToWireName(parameter.Name);
                var rawValue = ReadRawValue(body, scope, name);
                if (rawValue == null)
                {
                    if (parameter.HasDefaultValue)
                    {
                        arguments[i] = parameter.DefaultValue;
                        continue;
                    }

                    var type = parameter.ParameterType;
                    if (!type.IsValueType || Nullable.GetUnderlyingType(type) != null)
                    {
                        arguments[i] = null;
                        continue;
                    }

                    return null;
                }

                arguments[i] = BridgeToolRegistry.ConvertValue(
                    rawValue.Trim(), parameter.ParameterType);
            }

            return arguments;
        }

        // Verbatim JSON fragment of one argument, or null when the body does
        // not carry it. JsonBody.GetRawValue/GetTopLevelRawValue wrap the key in
        // quotes themselves, so the bare wire name is passed.
        internal static string ReadRawValue(string body, string scope, string name)
        {
            if (string.IsNullOrEmpty(body)) return null;
            return JsonBody.IsPatchArrayKey(name)
                ? JsonBody.GetTopLevelRawValue(body, name)
                : JsonBody.GetRawValue(scope ?? body, name);
        }

        internal static string ToWireName(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            return char.ToLowerInvariant(name[0]) + name.Substring(1);
        }
    }
}
