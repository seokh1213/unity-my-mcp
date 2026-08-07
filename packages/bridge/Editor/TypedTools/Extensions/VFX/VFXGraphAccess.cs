#if UNITY_OPEN_MCP_EXT_VFX
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityOpenMcpBridge.Extensions.VFXExt
{
    internal static class VFXGraphAccess
    {
        internal const BindingFlags InstanceFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        internal const BindingFlags StaticFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        internal static readonly Assembly EditorAssembly = LoadEditorAssembly();
        internal static readonly Type GraphType = ResolveEditor("UnityEditor.VFX.VFXGraph");
        internal static readonly Type ContextType = ResolveEditor("UnityEditor.VFX.VFXContext");
        internal static readonly Type BlockType = ResolveEditor("UnityEditor.VFX.VFXBlock");

        internal static bool TryCreate(string assetPath, out string error)
        {
            error = null;
            if (EditorAssembly == null) return Fail("vfx_assembly_not_found", out error);
            try
            {
                var utility = ResolveEditor("UnityEditor.VisualEffectAssetEditorUtility");
                var create = utility?.GetMethod("CreateNewAsset", StaticFlags, null,
                    new[] { typeof(string) }, null);
                if (create == null) return Fail("vfx_create_api_unavailable", out error);
                if (create.Invoke(null, new object[] { assetPath }) == null)
                    return Fail("vfx_create_failed", out error);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                return TryLoad(assetPath, out _, out _, out error);
            }
            catch (Exception exception)
            {
                return Fail("vfx_create_failed", exception, out error);
            }
        }

        internal static bool TryLoad(
            string assetPath, out object resource, out object graph, out string error)
        {
            resource = null;
            graph = null;
            error = null;
            if (EditorAssembly == null || GraphType == null)
                return Fail("vfx_api_unavailable", out error);
            try
            {
                var resourceType = ResolveLoaded(
                    "UnityEditor.VFX.VisualEffectResource");
                var getResource = resourceType?.GetMethod(
                    "GetResourceAtPath", StaticFlags, null, new[] { typeof(string) }, null);
                resource = getResource?.Invoke(null, new object[] { assetPath });
                if (resource == null) return Fail("vfx_resource_not_found", out error);

                var extensions = ResolveEditor(
                    "UnityEditor.VFX.VisualEffectResourceExtensions");
                var getGraph = extensions?.GetMethod("GetOrCreateGraph", StaticFlags);
                graph = getGraph?.Invoke(null, new[] { resource });
                return graph != null || Fail("vfx_graph_not_found", out error);
            }
            catch (Exception exception)
            {
                return Fail("vfx_graph_load_failed", exception, out error);
            }
        }

        internal static bool TrySave(
            string assetPath, object resource, object graph, out string error)
        {
            error = null;
            try
            {
                graph.GetType().GetMethod("UpdateSubAssets", InstanceFlags)
                    ?.Invoke(graph, null);
                resource.GetType().GetMethod("WriteAsset", InstanceFlags)
                    ?.Invoke(resource, null);
                if (graph is Object graphObject) EditorUtility.SetDirty(graphObject);
                if (resource is Object resourceObject) EditorUtility.SetDirty(resourceObject);
                AssetDatabase.SaveAssets();
                return true;
            }
            catch (Exception exception)
            {
                return Fail("vfx_save_failed", exception, out error);
            }
        }

        internal static bool TrySave(string assetPath, out string error)
        {
            if (!TryLoad(assetPath, out var resource, out var graph, out error))
                return false;
            return TrySave(assetPath, resource, graph, out error);
        }

        internal static object FindModel(object graph, string modelId, Type expectedType)
        {
            foreach (var model in EnumerateModels(graph))
            {
                if (expectedType != null && !expectedType.IsInstanceOfType(model)) continue;
                if (string.Equals(GetModelId(model), modelId,
                    StringComparison.OrdinalIgnoreCase)) return model;
            }
            return null;
        }

        internal static IEnumerable<object> EnumerateModels(object graph)
        {
            var pending = new Stack<object>();
            foreach (var child in ReadChildren(graph)) pending.Push(child);
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                if (current == null) continue;
                yield return current;
                foreach (var child in ReadChildren(current)) pending.Push(child);
            }
        }

        internal static IEnumerable<object> ReadChildren(object model)
        {
            var children = model == null ? null : FindProperty(model.GetType(), "children")
                ?.GetValue(model) as IEnumerable;
            return children?.Cast<object>() ?? Enumerable.Empty<object>();
        }

        internal static string GetModelId(object model)
        {
            if (model is Object unityObject)
            {
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(
                    unityObject, out _, out long localId) && localId != 0)
                    return localId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return "entity:" + unityObject.GetEntityId();
            }
            return null;
        }

        internal static Type ResolveModelType(
            string requested, Type baseType, IReadOnlyDictionary<string, string> aliases = null)
        {
            if (string.IsNullOrWhiteSpace(requested) || baseType == null) return null;
            var lookup = requested.Trim();
            if (aliases != null && aliases.TryGetValue(lookup, out var alias)) lookup = alias;
            var candidates = SafeTypes(EditorAssembly)
                .Where(type => type != null && !type.IsAbstract
                    && baseType.IsAssignableFrom(type)).ToArray();
            var exact = candidates.FirstOrDefault(type =>
                string.Equals(type.FullName, lookup, StringComparison.OrdinalIgnoreCase)
                || string.Equals(type.Name, lookup, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;
            var normalized = Normalize(lookup);
            var matches = candidates.Where(type =>
                Normalize(type.Name) == normalized
                || Normalize(type.Name).Contains(normalized)).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        internal static Object CreateModel(Type modelType)
        {
            return modelType == null ? null : ScriptableObject.CreateInstance(modelType);
        }

        internal static string BuildModelJson(object graph)
        {
            var contexts = EnumerateModels(graph)
                .Where(model => ContextType.IsInstanceOfType(model)).ToArray();
            var sb = new StringBuilder(1024);
            sb.Append("{\"contexts\":[");
            for (var index = 0; index < contexts.Length; index++)
            {
                if (index > 0) sb.Append(',');
                AppendContext(sb, contexts[index]);
            }
            sb.Append("],\"edges\":[");
            var firstEdge = true;
            foreach (var context in contexts)
                AppendEdges(sb, context, ref firstEdge);
            sb.Append("]}");
            return sb.ToString();
        }

        private static void AppendContext(StringBuilder sb, object context)
        {
            sb.Append('{');
            sb.Append("\"id\":").Append(VFXJson.Esc(GetModelId(context) ?? "")).Append(',');
            sb.Append("\"type\":").Append(VFXJson.Esc(context.GetType().FullName)).Append(',');
            sb.Append("\"name\":").Append(VFXJson.Esc(ReadString(context, "name"))).Append(',');
            sb.Append("\"label\":").Append(VFXJson.Esc(ReadString(context, "label"))).Append(',');
            var position = ReadPosition(context);
            sb.Append("\"position\":[")
                .Append(position.x.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                .Append(position.y.ToString("R", CultureInfo.InvariantCulture));
            sb.Append("],\"blocks\":[");
            var blocks = ReadChildren(context).Where(model => BlockType.IsInstanceOfType(model)).ToArray();
            for (var index = 0; index < blocks.Length; index++)
            {
                if (index > 0) sb.Append(',');
                var block = blocks[index];
                sb.Append("{\"id\":").Append(VFXJson.Esc(GetModelId(block) ?? ""));
                sb.Append(",\"type\":").Append(VFXJson.Esc(block.GetType().FullName));
                sb.Append(",\"name\":").Append(VFXJson.Esc(ReadString(block, "name"))).Append('}');
            }
            sb.Append("]}");
        }

        private static void AppendEdges(StringBuilder sb, object context, ref bool first)
        {
            var slots = FindProperty(context.GetType(), "outputFlowSlot")
                ?.GetValue(context) as IEnumerable;
            if (slots == null) return;
            var sourceSlot = 0;
            foreach (var slot in slots)
            {
                var links = slot.GetType().GetField("link", InstanceFlags)?.GetValue(slot)
                    as IEnumerable;
                if (links != null)
                {
                    foreach (var link in links)
                    {
                        var destination = link.GetType().GetField("context", InstanceFlags)
                            ?.GetValue(link);
                        var destinationSlot = link.GetType().GetField("slotIndex", InstanceFlags)
                            ?.GetValue(link) ?? 0;
                        if (!first) sb.Append(',');
                        first = false;
                        sb.Append("{\"sourceContextId\":")
                            .Append(VFXJson.Esc(GetModelId(context) ?? ""));
                        sb.Append(",\"sourceSlot\":").Append(sourceSlot);
                        sb.Append(",\"destinationContextId\":")
                            .Append(VFXJson.Esc(GetModelId(destination) ?? ""));
                        sb.Append(",\"destinationSlot\":").Append(destinationSlot).Append('}');
                    }
                }
                sourceSlot++;
            }
        }

        private static string ReadString(object model, string property)
        {
            return FindProperty(model.GetType(), property)
                ?.GetValue(model)?.ToString() ?? "";
        }

        private static Vector2 ReadPosition(object model)
        {
            var value = FindProperty(model.GetType(), "position")?.GetValue(model);
            return value is Vector2 position ? position : Vector2.zero;
        }

        internal static PropertyInfo FindProperty(Type type, string name)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                var property = current.GetProperty(name,
                    InstanceFlags | BindingFlags.DeclaredOnly);
                if (property != null) return property;
            }
            return null;
        }

        internal static Type ResolveEditor(string fullName)
        {
            return EditorAssembly?.GetType(fullName);
        }

        private static Type ResolveLoaded(string fullName)
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType(fullName))
                .FirstOrDefault(type => type != null);
        }

        private static Assembly LoadEditorAssembly()
        {
            return AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(
                assembly => assembly.GetName().Name == "Unity.VisualEffectGraph.Editor");
        }

        private static IEnumerable<Type> SafeTypes(Assembly assembly)
        {
            if (assembly == null) return Enumerable.Empty<Type>();
            try { return assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception)
            {
                return exception.Types.Where(type => type != null);
            }
        }

        private static string Normalize(string value)
        {
            return new string(value.Where(char.IsLetterOrDigit)
                .Select(char.ToLowerInvariant).ToArray());
        }

        internal static bool Fail(string code, out string error)
        {
            error = code;
            return false;
        }

        internal static bool Fail(string code, Exception exception, out string error)
        {
            Debug.LogWarning($"[unity-open-mcp] {code}: {exception}");
            error = code;
            return false;
        }
    }
}
#endif
