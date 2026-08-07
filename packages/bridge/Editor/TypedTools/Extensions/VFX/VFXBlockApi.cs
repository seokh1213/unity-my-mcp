#if UNITY_OPEN_MCP_EXT_VFX
using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityOpenMcpBridge.Extensions.VFXExt
{
    internal static class VFXBlockApi
    {
        internal static bool TryAdd(
            string assetPath, string contextId, string blockType, int index,
            out string error, out string blockId, out string resolvedType)
        {
            blockId = null;
            resolvedType = null;
            if (!VFXGraphAccess.TryLoad(
                assetPath, out var resource, out var graph, out error)) return false;
            var context = VFXGraphAccess.FindModel(
                graph, contextId, VFXGraphAccess.ContextType);
            if (context == null) return VFXGraphAccess.Fail("vfx_context_not_found", out error);
            var type = VFXGraphAccess.ResolveModelType(
                blockType, VFXGraphAccess.BlockType);
            if (type == null) return VFXGraphAccess.Fail("vfx_block_type_not_found", out error);
            try
            {
                var block = VFXGraphAccess.CreateModel(type);
                if (block == null) return VFXGraphAccess.Fail("vfx_block_create_failed", out error);
                AddChild(context, block, index);
                if (!VFXGraphAccess.TrySave(assetPath, resource, graph, out error))
                    return false;
                blockId = VFXGraphAccess.GetModelId(block);
                resolvedType = type.FullName;
                return true;
            }
            catch (Exception exception)
            {
                return VFXGraphAccess.Fail("vfx_block_add_failed", exception, out error);
            }
        }

        internal static bool TryRemove(
            string assetPath, string blockId, out string error)
        {
            if (!VFXGraphAccess.TryLoad(
                assetPath, out var resource, out var graph, out error)) return false;
            var block = VFXGraphAccess.FindModel(graph, blockId, VFXGraphAccess.BlockType);
            if (block == null) return VFXGraphAccess.Fail("vfx_block_not_found", out error);
            var parent = block.GetType().GetMethod(
                "GetParent", VFXGraphAccess.InstanceFlags)?.Invoke(block, null);
            if (parent == null) return VFXGraphAccess.Fail("vfx_block_parent_not_found", out error);
            try
            {
                RemoveChild(parent, block);
                return VFXGraphAccess.TrySave(assetPath, resource, graph, out error);
            }
            catch (Exception exception)
            {
                return VFXGraphAccess.Fail("vfx_block_remove_failed", exception, out error);
            }
        }

        internal static bool TrySetProperty(
            string assetPath, string blockId, string property, string valueJson,
            out string error)
        {
            if (!VFXGraphAccess.TryLoad(
                assetPath, out var resource, out var graph, out error)) return false;
            var block = VFXGraphAccess.FindModel(graph, blockId, VFXGraphAccess.BlockType);
            if (block == null) return VFXGraphAccess.Fail("vfx_block_not_found", out error);
            if (FindField(block.GetType(), property) == null)
                return VFXGraphAccess.Fail("vfx_property_not_found", out error);
            try
            {
                var patch = "{\"" + EscapeProperty(property) + "\":" + valueJson + "}";
                EditorJsonUtility.FromJsonOverwrite(patch, block);
                MarkChanged(block);
                return VFXGraphAccess.TrySave(assetPath, resource, graph, out error);
            }
            catch (Exception exception)
            {
                return VFXGraphAccess.Fail("vfx_block_property_set_failed", exception, out error);
            }
        }

        internal static bool TrySetInput(
            string assetPath, string blockId, string inputName, string valueJson,
            out string error, out string valueType)
        {
            valueType = null;
            if (!VFXGraphAccess.TryLoad(
                assetPath, out var resource, out var graph, out error)) return false;
            var block = VFXGraphAccess.FindModel(graph, blockId, VFXGraphAccess.BlockType);
            if (block == null) return VFXGraphAccess.Fail("vfx_block_not_found", out error);
            try
            {
                var slots = VFXGraphAccess.FindProperty(block.GetType(), "inputSlots")
                    ?.GetValue(block) as IEnumerable;
                var slot = slots?.Cast<object>().FirstOrDefault(candidate =>
                    string.Equals(ReadName(candidate), inputName,
                        StringComparison.OrdinalIgnoreCase));
                if (slot == null) return VFXGraphAccess.Fail("vfx_input_not_found", out error);
                var valueProperty = VFXGraphAccess.FindProperty(slot.GetType(), "value");
                var current = valueProperty?.GetValue(slot);
                var targetType = current?.GetType() ?? ReadSlotValueType(slot);
                if (!TryParseValue(valueJson, targetType, out var parsed))
                    return VFXGraphAccess.Fail("vfx_value_type_unsupported", out error);
                valueProperty.SetValue(slot, parsed);
                valueType = targetType.FullName;
                return VFXGraphAccess.TrySave(assetPath, resource, graph, out error);
            }
            catch (Exception exception)
            {
                return VFXGraphAccess.Fail("vfx_block_input_set_failed", exception, out error);
            }
        }

        internal static bool TryEditFirstMatching(
            string assetPath, string selector, string property, string valueJson,
            out string error, out string blockId)
        {
            blockId = null;
            if (!VFXGraphAccess.TryLoad(assetPath, out _, out var graph, out error))
                return false;
            var block = VFXGraphAccess.EnumerateModels(graph).FirstOrDefault(model =>
                VFXGraphAccess.BlockType.IsInstanceOfType(model)
                && (model.GetType().Name.IndexOf(selector, StringComparison.OrdinalIgnoreCase) >= 0
                    || ReadName(model).IndexOf(selector, StringComparison.OrdinalIgnoreCase) >= 0));
            if (block == null) return VFXGraphAccess.Fail("vfx_block_not_found", out error);
            blockId = VFXGraphAccess.GetModelId(block);
            return TrySetProperty(assetPath, blockId, property, valueJson, out error);
        }

        private static void AddChild(object parent, object child, int index)
        {
            var method = FindChildMethod(parent.GetType(), "AddChild", 3);
            method.Invoke(parent, new[] { child, (object)index, true });
        }

        private static void RemoveChild(object parent, object child)
        {
            var method = FindChildMethod(parent.GetType(), "RemoveChild", 2);
            method.Invoke(parent, new[] { child, true });
        }

        private static MethodInfo FindChildMethod(Type type, string name, int parameterCount)
        {
            return type.GetMethods(VFXGraphAccess.InstanceFlags).First(method =>
                method.Name == name && method.GetParameters().Length == parameterCount);
        }

        private static FieldInfo FindField(Type type, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            for (var current = type; current != null; current = current.BaseType)
            {
                var field = current.GetField(name,
                    VFXGraphAccess.InstanceFlags | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }
            return null;
        }

        private static void MarkChanged(object model)
        {
            if (model is Object unityObject) EditorUtility.SetDirty(unityObject);
            var causeType = VFXGraphAccess.ResolveEditor(
                "UnityEditor.VFX.VFXModel+InvalidationCause");
            var cause = Enum.Parse(causeType, "kSettingChanged");
            model.GetType().GetMethod("Invalidate", VFXGraphAccess.InstanceFlags,
                null, new[] { causeType }, null)?.Invoke(model, new[] { cause });
        }

        private static Type ReadSlotValueType(object slot)
        {
            var property = VFXGraphAccess.FindProperty(slot.GetType(), "property")
                ?.GetValue(slot);
            return property == null ? null : VFXGraphAccess.FindProperty(
                property.GetType(), "type")?.GetValue(property) as Type;
        }

        private static string ReadName(object model)
        {
            return VFXGraphAccess.FindProperty(model.GetType(), "name")
                ?.GetValue(model)?.ToString() ?? "";
        }

        private static bool TryParseValue(string json, Type type, out object value)
        {
            value = null;
            if (type == null) return false;
            var scalar = (json ?? "").Trim().Trim('"');
            if (type == typeof(string)) { value = scalar; return true; }
            if (type == typeof(bool) && bool.TryParse(scalar, out var boolean))
            { value = boolean; return true; }
            if (type.IsEnum) { value = Enum.Parse(type, scalar, true); return true; }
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
            var vectorField = type.GetField("vector", VFXGraphAccess.InstanceFlags);
            if (vectorField?.FieldType == typeof(Vector3) && numbers.Length >= 3)
            {
                value = Activator.CreateInstance(type);
                vectorField.SetValue(value, new Vector3(numbers[0], numbers[1], numbers[2]));
                return true;
            }
            return false;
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

        private static string EscapeProperty(string value)
        {
            return (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
#endif
