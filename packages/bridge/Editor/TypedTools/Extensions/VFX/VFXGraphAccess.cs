#if UNITY_OPEN_MCP_EXT_VFX
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
        internal static readonly Type ParameterType =
            ResolveEditor("UnityEditor.VFX.VFXParameter");
        // [VFXSetting] marks the serialized fields the VFX Graph inspector shows
        // as "settings" (as opposed to input slots). Contexts carry their
        // authoring knobs there — VFXBasicSpawner.loopDuration / loopCount /
        // delayBeforeLoop / delayAfterLoop, output blend modes, and so on.
        internal static readonly Type SettingAttributeType =
            ResolveEditor("UnityEditor.VFX.VFXSettingAttribute");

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
                // CreateNewAsset writes the file directly, so a missing folder
                // throws DirectoryNotFoundException instead of failing cleanly.
                var directory = Path.GetDirectoryName(assetPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    Directory.CreateDirectory(directory);
                if (create.Invoke(null, new object[] { assetPath }) == null)
                    return Fail("vfx_create_failed", out error);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                if (!TryLoad(assetPath, out var resource, out var graph, out error))
                    return false;
                // The first write to a brand-new asset is dropped while the
                // resource has no serialized graph yet; one save here makes
                // every later add persist.
                return TrySave(assetPath, resource, graph, out error);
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

                // Unity 6.6 dropped GetOrCreateGraph and split the work between
                // the resource's graph property, GetGraph and CreateGraph. Ask
                // in that order so an already-loaded graph is never recreated.
                var extensions = ResolveEditor(
                    "UnityEditor.VFX.VisualEffectResourceExtensions");
                var getOrCreate = extensions?.GetMethod("GetOrCreateGraph", StaticFlags);
                if (getOrCreate != null)
                    graph = getOrCreate.Invoke(null, new object[] { resource });
                if (graph == null)
                    graph = resource.GetType().GetProperty("graph", InstanceFlags)
                        ?.GetValue(resource);
                if (graph == null)
                    graph = extensions?.GetMethod("GetGraph", StaticFlags)
                        ?.Invoke(null, new object[] { resource });
                if (graph == null)
                    graph = extensions?.GetMethod("CreateGraph", StaticFlags)
                        ?.Invoke(null, new object[] { resource });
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
                // Both calls are reflection targets. Missing them used to be
                // silently skipped, which reported a save that never happened.
                var update = graph.GetType().GetMethod("UpdateSubAssets", InstanceFlags);
                var write = resource.GetType().GetMethod("WriteAsset", InstanceFlags);
                if (update == null || write == null)
                    return Fail("vfx_save_api_unavailable", out error);

                update.Invoke(graph, null);
                write.Invoke(resource, null);

                // Save the two objects this write touched. AssetDatabase.SaveAssets()
                // flushes every dirty asset in the project, so an unrelated scene
                // or material the user was editing would be committed by a VFX save.
                if (graph is Object graphAsset)
                {
                    EditorUtility.SetDirty(graphAsset);
                    AssetDatabase.SaveAssetIfDirty(graphAsset);
                }
                if (resource is Object resourceObject)
                {
                    EditorUtility.SetDirty(resourceObject);
                    AssetDatabase.SaveAssetIfDirty(resourceObject);
                }
                if (!File.Exists(assetPath)
                    || AssetDatabase.LoadAssetAtPath<Object>(assetPath) == null)
                    return Fail("vfx_save_failed", out error);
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

        // A save only counts once the asset agrees. Adding to a graph whose
        // resource is still importing writes a stale snapshot, leaving the new
        // context or block out of the .vfx — and such a model carries a
        // transient "entity:<id>" instead of an asset-local file id, which is
        // itself the tell that nothing was serialized.
        internal static bool IsPersisted(string assetPath, string modelId, Type modelType)
        {
            if (string.IsNullOrEmpty(modelId)
                || modelId.StartsWith("entity:", StringComparison.Ordinal)) return false;
            return TryLoad(assetPath, out _, out var graph, out _)
                && FindModel(graph, modelId, modelType) != null;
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
            sb.Append("],\"settings\":");
            AppendSettings(sb, context);
            sb.Append(",\"blocks\":[");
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

        // Emit a model's [VFXSetting] fields as a flat `{name: value}` map.
        // This is the READ side of context_set_property / block_set_property:
        // without it an agent has no way to see the current value of a
        // context-level knob before writing one. Values are rendered as JSON
        // scalars (enums as their member name, numbers/bools bare, everything
        // else as a string) — the same spellings `value_json` accepts.
        private static void AppendSettings(StringBuilder sb, object model)
        {
            sb.Append('{');
            var first = true;
            foreach (var field in EnumerateSettingFields(model.GetType()))
            {
                object value;
                try { value = field.GetValue(model); }
                catch { continue; }
                if (!first) sb.Append(',');
                first = false;
                sb.Append(VFXJson.Esc(field.Name)).Append(':');
                AppendSettingValue(sb, value);
            }
            sb.Append('}');
        }

        private static void AppendSettingValue(StringBuilder sb, object value)
        {
            switch (value)
            {
                case null:
                    sb.Append("null");
                    return;
                case bool flag:
                    sb.Append(flag ? "true" : "false");
                    return;
                case Enum enumeration:
                    // Name, not ordinal — `value_json` accepts either, and the
                    // name is the readable half of the pair.
                    sb.Append(VFXJson.Esc(enumeration.ToString()));
                    return;
                case float number:
                    sb.Append(number.ToString("R", CultureInfo.InvariantCulture));
                    return;
                case double number:
                    sb.Append(number.ToString("R", CultureInfo.InvariantCulture));
                    return;
                case int or uint or long or ulong or short or ushort or byte or sbyte:
                    sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                    return;
                default:
                    sb.Append(VFXJson.Esc(value.ToString()));
                    return;
            }
        }

        // Walk the whole hierarchy with DeclaredOnly so PRIVATE settings
        // declared on a base type are visible too — Type.GetFields with
        // NonPublic only reports privates declared on that exact type, which is
        // why VFXModel.GetSettings can miss inherited ones.
        internal static IEnumerable<FieldInfo> EnumerateSettingFields(Type type)
        {
            if (SettingAttributeType == null) yield break;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var current = type; current != null; current = current.BaseType)
            {
                foreach (var field in current.GetFields(InstanceFlags | BindingFlags.DeclaredOnly))
                {
                    if (!seen.Add(field.Name)) continue;
                    bool isSetting;
                    try { isSetting = field.GetCustomAttributes(SettingAttributeType, true).Length > 0; }
                    catch { continue; }
                    if (isSetting) yield return field;
                }
            }
        }

        // Resolve a [VFXSetting] field by name (case-insensitive fallback so an
        // agent copying a label out of the inspector still lands).
        internal static FieldInfo FindSettingField(Type type, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            FieldInfo loose = null;
            foreach (var field in EnumerateSettingFields(type))
            {
                if (field.Name == name) return field;
                if (loose == null && string.Equals(field.Name, name,
                    StringComparison.OrdinalIgnoreCase)) loose = field;
            }
            return loose;
        }

        // Any serialized instance field, settings or not (block_set_property
        // patches `m_UICollapsed` and friends this way).
        internal static FieldInfo FindField(Type type, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            for (var current = type; current != null; current = current.BaseType)
            {
                var field = current.GetField(name, InstanceFlags | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }
            return null;
        }

        // Exposed graph parameters (the `properties` an agent can drive on a
        // VisualEffect component at runtime). Read off the editor graph model —
        // VFXParameter.exposed / .exposedName — because the runtime
        // VisualEffectAsset carries no reflectable property catalogue.
        internal static string BuildExposedPropertiesJson(object graph, out int count)
        {
            count = 0;
            var sb = new StringBuilder(128);
            sb.Append('[');
            if (ParameterType == null) { sb.Append(']'); return sb.ToString(); }
            foreach (var parameter in EnumerateModels(graph))
            {
                if (!ParameterType.IsInstanceOfType(parameter)) continue;
                var exposed = FindProperty(parameter.GetType(), "exposed")
                    ?.GetValue(parameter) as bool?;
                if (exposed != true) continue;
                var name = FindProperty(parameter.GetType(), "exposedName")
                    ?.GetValue(parameter)?.ToString();
                if (string.IsNullOrEmpty(name)) name = ReadString(parameter, "name");
                if (string.IsNullOrEmpty(name)) continue;
                if (count > 0) sb.Append(',');
                sb.Append(VFXJson.Esc(name));
                count++;
            }
            sb.Append(']');
            return sb.ToString();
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

        // Coerce a JSON literal to a target CLR type. Shared by the block-input
        // and context-setting write paths so both accept the same spellings:
        // scalars, enum member names OR ordinals, and `[x,y,z,w]` vectors.
        internal static bool TryParseValue(string json, Type type, out object value)
        {
            value = null;
            if (type == null) return false;
            var scalar = (json ?? "").Trim().Trim('"');
            if (type == typeof(string)) { value = scalar; return true; }
            if (type == typeof(bool) && bool.TryParse(scalar, out var boolean))
            { value = boolean; return true; }
            if (type.IsEnum) return TryParseEnum(scalar, type, out value);
            if (TryParseNumber(scalar, type, out value)) return true;
            var numbers = ParseNumbers(json);
            if (type == typeof(Vector2) && numbers.Length >= 2)
            { value = new Vector2(numbers[0], numbers[1]); return true; }
            if (type == typeof(Vector3) && numbers.Length >= 3)
            { value = new Vector3(numbers[0], numbers[1], numbers[2]); return true; }
            if (type == typeof(Vector4) && numbers.Length >= 4)
            { value = new Vector4(numbers[0], numbers[1], numbers[2], numbers[3]); return true; }
            if (type == typeof(Color) && numbers.Length >= 3)
            { value = new Color(numbers[0], numbers[1], numbers[2], numbers.Length > 3 ? numbers[3] : 1); return true; }
            var vectorField = type.GetField("vector", InstanceFlags);
            if (vectorField?.FieldType == typeof(Vector3) && numbers.Length >= 3)
            {
                value = Activator.CreateInstance(type);
                vectorField.SetValue(value, new Vector3(numbers[0], numbers[1], numbers[2]));
                return true;
            }
            return false;
        }

        // Enum settings arrive either as the member name ("Constant") or as the
        // ordinal an agent read out of the serialized YAML (1). Accept both, and
        // never throw — Enum.Parse on an unknown name would otherwise surface as
        // an opaque *_set_failed instead of a value-type error.
        private static bool TryParseEnum(string scalar, Type type, out object value)
        {
            value = null;
            if (long.TryParse(scalar, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var ordinal))
            {
                value = Enum.ToObject(type, ordinal);
                return true;
            }
            try { value = Enum.Parse(type, scalar, true); return true; }
            catch (ArgumentException) { return false; }
            catch (OverflowException) { return false; }
        }

        private static bool TryParseNumber(string scalar, Type type, out object value)
        {
            value = null;
            if (!double.TryParse(scalar, NumberStyles.Float,
                CultureInfo.InvariantCulture, out var number)) return false;
            if (type == typeof(float)) value = (float)number;
            else if (type == typeof(double)) value = number;
            else if (type == typeof(int)) value = (int)number;
            else if (type == typeof(uint)) value = (uint)Math.Max(0, number);
            else if (type == typeof(long)) value = (long)number;
            else return false;
            return true;
        }

        private static float[] ParseNumbers(string json)
        {
            var cleaned = (json ?? "").Trim().Trim('[', ']', '{', '}');
            return cleaned.Split(',').Select(part =>
            {
                var value = part.Contains(":") ? part.Substring(part.IndexOf(':') + 1) : part;
                return float.TryParse(value.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var number) ? number : float.NaN;
            }).Where(number => !float.IsNaN(number)).ToArray();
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
