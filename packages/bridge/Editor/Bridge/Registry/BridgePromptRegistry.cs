using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace UnityOpenMcpBridge
{
    public static class BridgePromptRegistry
    {
        private static readonly Dictionary<string, BridgePromptEntry> _prompts = new();

        public static int Count => _prompts.Count;

        public static void Scan()
        {
            Scan(includeTestAssemblies: false);
        }

        internal static void Scan(bool includeTestAssemblies)
        {
            _prompts.Clear();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!includeTestAssemblies && IsTestAssembly(assembly)) continue;
                try
                {
                    ScanAssembly(assembly);
                }
                catch (Exception e)
                {
                    Debug.LogWarning(
                        $"[BridgePromptRegistry] Error scanning assembly {assembly.GetName().Name}: {e.Message}");
                }
            }

            Debug.Log($"[BridgePromptRegistry] Registered {_prompts.Count} prompt(s)");
        }

        public static List<BridgePromptEntry> All()
        {
            return _prompts.Values.OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
        }

        public static bool TryGet(string name, out BridgePromptEntry entry)
        {
            return _prompts.TryGetValue(name, out entry);
        }

        private static void ScanAssembly(Assembly assembly)
        {
            foreach (var type in assembly.GetTypes())
            {
                if (!type.IsClass) continue;
                if (type.GetCustomAttribute<BridgePromptTypeAttribute>() == null) continue;

                var flags = BindingFlags.Public | BindingFlags.NonPublic
                    | BindingFlags.Static | BindingFlags.Instance;
                foreach (var method in type.GetMethods(flags))
                {
                    var attribute = method.GetCustomAttribute<BridgePromptAttribute>();
                    if (attribute == null || !attribute.Enabled) continue;
                    if (_prompts.ContainsKey(attribute.Name))
                    {
                        Debug.LogWarning(
                            $"[BridgePromptRegistry] Duplicate prompt '{attribute.Name}' — keeping first registered");
                        continue;
                    }

                    _prompts[attribute.Name] = new BridgePromptEntry(attribute, method);
                }
            }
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
