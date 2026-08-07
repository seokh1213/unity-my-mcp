using System;
using System.Reflection;

namespace UnityOpenMcpBridge
{
    internal static class BridgeMethodBinder
    {
        internal static object[] Bind(ParameterInfo[] parameters, string body)
        {
            if (parameters.Length == 0)
                return Array.Empty<object>();

            var arguments = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i];
                var name = ToWireName(parameter.Name);
                var rawValue = JsonBody.GetRawValue(body, name);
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

        internal static string ToWireName(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            return char.ToLowerInvariant(name[0]) + name.Substring(1);
        }
    }
}
