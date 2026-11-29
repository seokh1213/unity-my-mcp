#if UNITY_OPEN_MCP_EXT_VFX
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace UnityOpenMcpBridge.Extensions.VFXExt
{
    internal static class VFXContextApi
    {
        private static readonly IReadOnlyDictionary<string, string> Aliases =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["spawn"] = "VFXBasicSpawner",
                ["spawner"] = "VFXBasicSpawner",
                ["initialize"] = "VFXBasicInitialize",
                ["init"] = "VFXBasicInitialize",
                ["update"] = "VFXBasicUpdate",
                ["event"] = "VFXBasicEvent",
                ["output event"] = "VFXOutputEvent",
                ["point output"] = "VFXPointOutput",
                ["line output"] = "VFXLineOutput",
                ["mesh output"] = "VFXMeshOutput",
                ["static mesh output"] = "VFXStaticMeshOutput",
                ["cube output"] = "VFXBasicCubeOutput",
                // The menu names for particle outputs: "Output Particle Quad"
                // is VFXPlanarPrimitiveOutput, the Shader Graph variant is
                // VFXComposedParticleOutput.
                ["quad output"] = "VFXPlanarPrimitiveOutput",
                ["output particle quad"] = "VFXPlanarPrimitiveOutput",
                ["particle quad output"] = "VFXPlanarPrimitiveOutput",
                ["planar output"] = "VFXPlanarPrimitiveOutput",
                ["output particle shader graph quad"] = "VFXComposedParticleOutput",
                ["shader graph quad output"] = "VFXComposedParticleOutput",
                ["shader graph output"] = "VFXComposedParticleOutput",
                ["quad strip output"] = "VFXQuadStripOutput",
                ["line strip output"] = "VFXLineStripOutput",
                ["decal output"] = "VFXDecalOutput",
            };

        internal static bool TryAdd(
            string assetPath, string contextType, string position, string label,
            out string error, out string contextId, out string resolvedType)
        {
            contextId = null;
            resolvedType = null;
            if (!VFXGraphAccess.TryLoad(
                assetPath, out var resource, out var graph, out error)) return false;
            var type = VFXGraphAccess.ResolveModelType(
                contextType, VFXGraphAccess.ContextType, Aliases);
            if (type == null) return VFXGraphAccess.Fail("vfx_context_type_not_found", out error);
            try
            {
                if (!AddAndSave(assetPath, ref resource, ref graph, type, position,
                    label, out error, out contextId)) return false;
                // One retry when the save did not reach the asset (a freshly
                // created graph can still be importing on the first write).
                if (!VFXGraphAccess.IsPersisted(
                    assetPath, contextId, VFXGraphAccess.ContextType))
                {
                    if (!VFXGraphAccess.TryLoad(assetPath, out resource, out graph, out error))
                        return false;
                    if (!AddAndSave(assetPath, ref resource, ref graph, type, position,
                        label, out error, out contextId)) return false;
                }
                if (!VFXGraphAccess.IsPersisted(
                    assetPath, contextId, VFXGraphAccess.ContextType))
                    return VFXGraphAccess.Fail("vfx_context_not_persisted", out error);
                resolvedType = type.FullName;
                return true;
            }
            catch (Exception exception)
            {
                return VFXGraphAccess.Fail("vfx_context_add_failed", exception, out error);
            }
        }

        private static bool AddAndSave(
            string assetPath, ref object resource, ref object graph, Type type,
            string position, string label, out string error, out string contextId)
        {
            contextId = null;
            var context = VFXGraphAccess.CreateModel(type);
            if (context == null)
                return VFXGraphAccess.Fail("vfx_context_create_failed", out error);
            SetPosition(context, position);
            if (!string.IsNullOrWhiteSpace(label)) SetProperty(context, "label", label);
            AddChild(graph, context);
            if (!VFXGraphAccess.TrySave(assetPath, resource, graph, out error))
                return false;
            contextId = VFXGraphAccess.GetModelId(context);
            return true;
        }

        internal static bool TryRemove(
            string assetPath, string contextId, out string error)
        {
            if (!VFXGraphAccess.TryLoad(
                assetPath, out var resource, out var graph, out error)) return false;
            var context = VFXGraphAccess.FindModel(
                graph, contextId, VFXGraphAccess.ContextType);
            if (context == null) return VFXGraphAccess.Fail("vfx_context_not_found", out error);
            try
            {
                context.GetType().GetMethod("UnlinkAll", VFXGraphAccess.InstanceFlags)
                    ?.Invoke(context, null);
                RemoveChild(graph, context);
                return VFXGraphAccess.TrySave(assetPath, resource, graph, out error);
            }
            catch (Exception exception)
            {
                return VFXGraphAccess.Fail("vfx_context_remove_failed", exception, out error);
            }
        }

        // Patch one CONTEXT-level [VFXSetting] by context id. Contexts carry
        // authoring knobs that are settings, not input slots — VFXBasicSpawner's
        // loopDuration / loopCount (LoopMode enums), delayBeforeLoop /
        // delayAfterLoop (DelayMode enums), output blend modes, and so on — so
        // neither block_set_property (which only resolves blocks) nor
        // block_set_input reaches them.
        //
        // The write goes through VFXModel.SetSettingValue, which raises
        // kSettingChanged; VFXSlotContainerModel.OnInvalidate answers that with
        // ResyncSlots, so a setting that adds or removes input slots leaves the
        // graph consistent before TrySave persists the resource + sub-assets.
        internal static bool TrySetProperty(
            string assetPath, string contextId, string property, string valueJson,
            out string error, out string valueType)
        {
            valueType = null;
            if (!VFXGraphAccess.TryLoad(
                assetPath, out var resource, out var graph, out error)) return false;
            var context = VFXGraphAccess.FindModel(
                graph, contextId, VFXGraphAccess.ContextType);
            if (context == null) return VFXGraphAccess.Fail("vfx_context_not_found", out error);
            var field = VFXGraphAccess.FindSettingField(context.GetType(), property)
                ?? VFXGraphAccess.FindField(context.GetType(), property);
            if (field == null) return VFXGraphAccess.Fail("vfx_setting_not_found", out error);
            // Enum-typed settings must be coerced to the DECLARED enum type;
            // a raw JSON number/string would not assign.
            if (!VFXGraphAccess.TryParseValue(valueJson, field.FieldType, out var parsed))
                return VFXGraphAccess.Fail("vfx_value_type_unsupported", out error);
            try
            {
                if (!TrySetSettingValue(context, field, parsed))
                {
                    field.SetValue(context, parsed);
                    MarkSettingChanged(context);
                }
                valueType = field.FieldType.FullName;
                return VFXGraphAccess.TrySave(assetPath, resource, graph, out error);
            }
            catch (Exception exception)
            {
                return VFXGraphAccess.Fail(
                    "vfx_context_property_set_failed", exception, out error);
            }
        }

        internal static bool TryLink(
            string assetPath, string sourceId, int sourceSlot,
            string destinationId, int destinationSlot,
            out string error, out bool changed)
        {
            changed = false;
            if (!TryLoadPair(assetPath, sourceId, destinationId,
                out var resource, out var graph, out var source, out var destination,
                out error)) return false;
            try
            {
                if (HasLink(source, destination)) return true;
                InvokeFlow(source, "LinkTo", destination, sourceSlot, destinationSlot);
                changed = true;
                return VFXGraphAccess.TrySave(assetPath, resource, graph, out error);
            }
            catch (Exception exception)
            {
                return VFXGraphAccess.Fail("vfx_context_link_failed", exception, out error);
            }
        }

        internal static bool TryUnlink(
            string assetPath, string sourceId, int sourceSlot,
            string destinationId, int destinationSlot,
            out string error, out bool changed)
        {
            changed = false;
            if (!TryLoadPair(assetPath, sourceId, destinationId,
                out var resource, out var graph, out var source, out var destination,
                out error)) return false;
            try
            {
                changed = HasLink(source, destination);
                if (changed)
                    InvokeFlow(source, "UnlinkTo", destination, sourceSlot, destinationSlot);
                return !changed || VFXGraphAccess.TrySave(
                    assetPath, resource, graph, out error);
            }
            catch (Exception exception)
            {
                return VFXGraphAccess.Fail("vfx_context_unlink_failed", exception, out error);
            }
        }

        private static bool TryLoadPair(
            string assetPath, string sourceId, string destinationId,
            out object resource, out object graph,
            out object source, out object destination, out string error)
        {
            source = null;
            destination = null;
            if (!VFXGraphAccess.TryLoad(assetPath, out resource, out graph, out error))
                return false;
            source = VFXGraphAccess.FindModel(
                graph, sourceId, VFXGraphAccess.ContextType);
            destination = VFXGraphAccess.FindModel(
                graph, destinationId, VFXGraphAccess.ContextType);
            return source != null && destination != null
                || VFXGraphAccess.Fail("vfx_context_not_found", out error);
        }

        // Preferred write path: VFXModel.SetSettingValue(name, value). It runs
        // OnSettingModified + Invalidate(kSettingChanged) for us. Returns false
        // when the model's own GetSetting cannot see the field (Unity's lookup
        // misses privates declared on a base type) so the caller can fall back
        // to a direct field write plus an explicit invalidation.
        private static bool TrySetSettingValue(object context, FieldInfo field, object value)
        {
            var setter = context.GetType().GetMethod("SetSettingValue",
                VFXGraphAccess.InstanceFlags, null,
                new[] { typeof(string), typeof(object) }, null);
            if (setter == null) return false;
            var setting = context.GetType().GetMethod("GetSetting",
                VFXGraphAccess.InstanceFlags, null, new[] { typeof(string) }, null)
                ?.Invoke(context, new object[] { field.Name });
            var resolved = setting == null ? null : VFXGraphAccess
                .FindField(setting.GetType(), "field")?.GetValue(setting) as FieldInfo;
            if (resolved == null) return false;
            setter.Invoke(context, new[] { field.Name, value });
            return true;
        }

        private static void MarkSettingChanged(object context)
        {
            if (context is UnityEngine.Object unityObject)
                UnityEditor.EditorUtility.SetDirty(unityObject);
            var causeType = VFXGraphAccess.ResolveEditor(
                "UnityEditor.VFX.VFXModel+InvalidationCause");
            if (causeType == null) return;
            var cause = Enum.Parse(causeType, "kSettingChanged");
            context.GetType().GetMethod("Invalidate", VFXGraphAccess.InstanceFlags,
                null, new[] { causeType }, null)?.Invoke(context, new[] { cause });
        }

        private static void AddChild(object parent, object child)
        {
            var method = FindModelMethod(parent.GetType(), "AddChild");
            method.Invoke(parent, new[] { child, (object)(-1), true });
        }

        private static void RemoveChild(object parent, object child)
        {
            var method = FindModelMethod(parent.GetType(), "RemoveChild");
            method.Invoke(parent, new[] { child, true });
        }

        private static MethodInfo FindModelMethod(Type type, string name)
        {
            return type.GetMethods(VFXGraphAccess.InstanceFlags).First(method =>
                method.Name == name && method.GetParameters().Length >= 2
                && VFXGraphAccess.ResolveEditor("UnityEditor.VFX.VFXModel")
                    .IsAssignableFrom(method.GetParameters()[0].ParameterType));
        }

        private static void InvokeFlow(
            object source, string methodName, object destination,
            int sourceSlot, int destinationSlot)
        {
            var method = source.GetType().GetMethods(VFXGraphAccess.InstanceFlags)
                .First(candidate => candidate.Name == methodName
                    && candidate.GetParameters().Length == 3
                    && candidate.GetParameters()[0].ParameterType
                        .IsInstanceOfType(destination));
            method.Invoke(source, new[] { destination, (object)sourceSlot, destinationSlot });
        }

        private static bool HasLink(object source, object destination)
        {
            var contexts = VFXGraphAccess.FindProperty(source.GetType(), "outputContexts")
                ?.GetValue(source) as IEnumerable;
            return contexts != null && contexts.Cast<object>()
                .Any(context => ReferenceEquals(context, destination));
        }

        private static void SetPosition(UnityEngine.Object context, string value)
        {
            var position = ParsePosition(value);
            SetProperty(context, "position", position);
        }

        private static Vector2 ParsePosition(string value)
        {
            var parts = (value ?? "").Split(',');
            return parts.Length == 2
                && float.TryParse(parts[0], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var x)
                && float.TryParse(parts[1], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var y)
                ? new Vector2(x, y)
                : Vector2.zero;
        }

        private static void SetProperty(object instance, string property, object value)
        {
            VFXGraphAccess.FindProperty(instance.GetType(), property)
                ?.SetValue(instance, value);
        }
    }
}
#endif
