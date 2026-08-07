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
                var context = VFXGraphAccess.CreateModel(type);
                if (context == null)
                    return VFXGraphAccess.Fail("vfx_context_create_failed", out error);
                SetPosition(context, position);
                if (!string.IsNullOrWhiteSpace(label)) SetProperty(context, "label", label);
                AddChild(graph, context);
                if (!VFXGraphAccess.TrySave(assetPath, resource, graph, out error))
                    return false;
                contextId = VFXGraphAccess.GetModelId(context);
                resolvedType = type.FullName;
                return true;
            }
            catch (Exception exception)
            {
                return VFXGraphAccess.Fail("vfx_context_add_failed", exception, out error);
            }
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
