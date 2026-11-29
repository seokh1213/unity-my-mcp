using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace UnityOpenMcpBridge
{
    internal sealed class BridgeJobHandlerEntry
    {
        internal MethodInfo Method { get; }

        internal BridgeJobHandlerEntry(MethodInfo method)
        {
            Method = method;
        }

        internal BridgeJobStepResult Invoke(BridgeJobContext context)
        {
            return Method.Invoke(null, new object[] { context }) as BridgeJobStepResult;
        }
    }

    internal static class BridgeJobRegistry
    {
        private static readonly Dictionary<string, BridgeJobHandlerEntry> Handlers = new();

        internal static void Scan(bool includeTestAssemblies = false)
        {
            Handlers.Clear();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!includeTestAssemblies && IsTestAssembly(assembly)) continue;
                try
                {
                    ScanAssembly(assembly);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning(
                        $"[BridgeJobRegistry] Error scanning {assembly.GetName().Name}: {exception.Message}");
                }
            }
        }

        internal static bool TryGet(string kind, out BridgeJobHandlerEntry entry)
        {
            return Handlers.TryGetValue(kind, out entry);
        }

        // Enqueue can run before the registry's own [InitializeOnLoad] scan
        // (a project handler enqueuing from its own init). Scan only when
        // nothing was ever registered, so a deliberate test-assembly scan is
        // not overwritten.
        internal static void EnsureScanned()
        {
            if (Handlers.Count == 0) Scan();
        }

        private static void ScanAssembly(Assembly assembly)
        {
            foreach (var type in assembly.GetTypes())
            {
                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                foreach (var method in type.GetMethods(flags))
                {
                    var attribute = method.GetCustomAttribute<BridgeJobHandlerAttribute>();
                    if (attribute == null) continue;
                    if (!IsValidHandler(method))
                    {
                        Debug.LogWarning(
                            $"[BridgeJobRegistry] Ignoring invalid handler {type.FullName}.{method.Name}");
                        continue;
                    }
                    if (!Handlers.ContainsKey(attribute.Kind))
                        Handlers[attribute.Kind] = new BridgeJobHandlerEntry(method);
                }
            }
        }

        private static bool IsValidHandler(MethodInfo method)
        {
            var parameters = method.GetParameters();
            return method.IsStatic
                && method.ReturnType == typeof(BridgeJobStepResult)
                && parameters.Length == 1
                && parameters[0].ParameterType == typeof(BridgeJobContext);
        }

        private static bool IsTestAssembly(Assembly assembly)
        {
            try
            {
                return assembly.GetReferencedAssemblies()
                    .Any(reference => reference?.Name == "nunit.framework");
            }
            catch
            {
                return false;
            }
        }
    }
}
