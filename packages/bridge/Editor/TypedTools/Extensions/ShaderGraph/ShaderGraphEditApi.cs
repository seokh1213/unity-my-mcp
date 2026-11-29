#if UNITY_OPEN_MCP_EXT_SHADERGRAPH
using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace UnityOpenMcpBridge.Extensions.ShaderGraphExt
{
    internal static class ShaderGraphEditApi
    {
        private const BindingFlags InstanceFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private const BindingFlags StaticFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        internal static bool TryRemoveNode(
            string assetPath, string nodeId, out string error)
        {
            if (!RefuseIfWindowDirty(assetPath, out error)) return false;
            if (!TryLoad(assetPath, out var graph, out var node, nodeId, out error))
                return false;
            try
            {
                var remove = FindCompatibleMethod(graph.GetType(), "RemoveNode", node.GetType());
                if (remove == null) return Fail("remove_node_not_found", out error);
                remove.Invoke(graph, new[] { node });
                return Save(assetPath, graph, out error);
            }
            catch (Exception exception)
            {
                return Fail("node_remove_failed", exception, out error);
            }
        }

        internal static bool TryDisconnect(
            string assetPath,
            string sourceNodeId, int sourceSlot,
            string destinationNodeId, int destinationSlot,
            out string error, out int removedCount)
        {
            removedCount = 0;
            if (!RefuseIfWindowDirty(assetPath, out error)) return false;
            if (!ShaderGraphApi.TryLoadGraphData(assetPath, out var graph, out error))
                return false;
            try
            {
                var edges = ReadEnumerable(graph, "edges");
                var remove = FindSingleParameterMethod(graph.GetType(), "RemoveEdge");
                if (edges == null || remove == null)
                    return Fail("edge_api_unavailable", out error);

                foreach (var edge in edges)
                {
                    if (!MatchesEdge(
                        edge, sourceNodeId, sourceSlot,
                        destinationNodeId, destinationSlot)) continue;
                    remove.Invoke(graph, new[] { edge });
                    removedCount++;
                    break;
                }
                if (removedCount == 0) return Fail("edge_not_found", out error);
                return Save(assetPath, graph, out error);
            }
            catch (Exception exception)
            {
                return Fail("node_disconnect_failed", exception, out error);
            }
        }

        internal static bool TryDuplicateNode(
            string assetPath, string nodeId, string position,
            out string error, out string newNodeId, out string slotsJson)
        {
            newNodeId = null;
            slotsJson = "[]";
            if (!RefuseIfWindowDirty(assetPath, out error)) return false;
            if (!TryLoad(assetPath, out var graph, out var source, nodeId, out error))
                return false;
            try
            {
                var clone = CloneNode(source, graph);
                if (clone == null) return Fail("node_clone_failed", out error);
                if (!string.IsNullOrWhiteSpace(position))
                    ShaderGraphApi.SetNodePosition(clone, ParsePosition(position));
                else if (TryGetPosition(source, out var sourcePosition))
                    ShaderGraphApi.SetNodePosition(clone, sourcePosition + new Vector2(40, 40));

                InvokeIfPresent(clone, "UpdateNodeAfterDeserialization");
                InvokeIfPresent(clone, "SetupSlots");

                var add = FindCompatibleMethod(graph.GetType(), "AddNode", clone.GetType());
                if (add == null) return Fail("addnode_not_found", out error);
                var parameters = add.GetParameters();
                add.Invoke(graph, parameters.Length == 1
                    ? new[] { clone }
                    : new object[] { clone, true });

                newNodeId = ShaderGraphApi.GetObjectId(clone);
                slotsJson = ShaderGraphApi.ExtractNodeSlotsJson(clone);
                return Save(assetPath, graph, out error);
            }
            catch (Exception exception)
            {
                return Fail("node_duplicate_failed", exception, out error);
            }
        }

        internal static bool TrySetNodeProperties(
            string assetPath, string nodeId, string propertiesJson, out string error,
            out System.Collections.Generic.List<string> ignoredProperties)
        {
            ignoredProperties = new System.Collections.Generic.List<string>();
            if (!RefuseIfWindowDirty(assetPath, out error)) return false;
            if (!TryLoad(assetPath, out var graph, out var node, nodeId, out error))
                return false;
            try
            {
                // Only public CLR properties are patchable, so a key that names
                // a serialized field would otherwise change nothing yet report
                // success.
                var applied = ShaderGraphApi.ApplyPropertyPatches(
                    node, propertiesJson, ignoredProperties);
                if (applied == 0)
                {
                    error = "node_property_not_found";
                    return false;
                }
                ShaderGraphApi.ValidateGraph(graph);
                return Save(assetPath, graph, out error);
            }
            catch (Exception exception)
            {
                return Fail("node_property_set_failed", exception, out error);
            }
        }

        internal static bool TrySave(string assetPath, out string error)
        {
            error = null;
            var windows = FindGraphWindows(assetPath);
            if (windows.Length > 0)
            {
                var save = windows[0].GetType().GetMethod("SaveAsset", InstanceFlags);
                if (save == null) return Fail("save_method_not_found", out error);
                try
                {
                    if (save.Invoke(windows[0], null) is bool saved && saved)
                        return true;
                    return Fail("shadergraph_save_failed", out error);
                }
                catch (Exception exception)
                {
                    return Fail("shadergraph_save_failed", exception, out error);
                }
            }

            if (!ShaderGraphApi.TryLoadGraphData(assetPath, out var graph, out error))
                return false;
            return Save(assetPath, graph, out error);
        }

        internal static bool TryClose(
            string assetPath, bool saveFirst, out string error, out int closedCount)
        {
            error = null;
            closedCount = 0;
            try
            {
                var windows = FindGraphWindows(assetPath);
                foreach (var window in windows)
                {
                    if (saveFirst)
                    {
                        var save = window.GetType().GetMethod("SaveAsset", InstanceFlags);
                        if (save == null || !(save.Invoke(window, null) is bool saved) || !saved)
                            return Fail("shadergraph_save_failed", out error);
                    }
                    ((EditorWindow)window).Close();
                    closedCount++;
                }
                return true;
            }
            catch (Exception exception)
            {
                return Fail("shadergraph_close_failed", exception, out error);
            }
        }

        internal static bool TryCreateSubGraph(string assetPath, out string error)
        {
            error = null;
            if (ShaderGraphApi.GraphDataType == null)
                return Fail("shadergraph_api_unavailable", out error);
            try
            {
                var graph = Activator.CreateInstance(ShaderGraphApi.GraphDataType);
                SetProperty(graph, "isSubGraph", true);
                SetProperty(graph, "path", "Sub Graphs");

                var outputType = ShaderGraphApi.EditorAssembly.GetType(
                    "UnityEditor.ShaderGraph.SubGraphOutputNode");
                var output = Activator.CreateInstance(outputType);
                var add = FindCompatibleMethod(graph.GetType(), "AddNode", outputType);
                var addParameters = add.GetParameters();
                add.Invoke(graph, addParameters.Length == 1
                    ? new[] { output }
                    : new object[] { output, true });
                SetProperty(graph, "outputNode", output);

                var valueType = ShaderGraphApi.EditorAssembly.GetType(
                    "UnityEditor.ShaderGraph.ConcreteSlotValueType");
                var vector4 = Enum.Parse(valueType, "Vector4");
                var addSlot = FindSingleParameterMethod(
                    outputType, "AddSlot", valueType);
                if (addSlot == null)
                    return Fail("subgraph_add_slot_unavailable", out error);
                addSlot.Invoke(output, new[] { vector4 });
                return Save(assetPath, graph, out error);
            }
            catch (Exception exception)
            {
                return Fail("subgraph_create_failed", exception, out error);
            }
        }

        private static bool RefuseIfWindowDirty(string assetPath, out string error)
        {
            // Every edit reloads the graph from disk and overwrites the file, so
            // an open window with unsaved work would silently lose it.
            if (ShaderGraphApi.HasUnsavedWindow(assetPath))
            {
                error = "graph_has_unsaved_changes";
                return false;
            }
            error = null;
            return true;
        }

        private static bool TryLoad(
            string assetPath, out object graph, out object node,
            string nodeId, out string error)
        {
            node = null;
            if (!ShaderGraphApi.TryLoadGraphData(assetPath, out graph, out error))
                return false;
            node = ShaderGraphApi.FindNodeById(graph, nodeId);
            if (node != null) return true;
            return Fail("node_not_found", out error);
        }

        private static object CloneNode(object source, object graph)
        {
            var multiJson = ShaderGraphApi.EditorAssembly.GetType(
                "UnityEditor.ShaderGraph.Serialization.MultiJson");
            var serialize = multiJson?.GetMethod("Serialize", StaticFlags);
            if (serialize == null) return null;
            var json = serialize.Invoke(null, new[] { source }) as string;
            var clone = Activator.CreateInstance(source.GetType());
            foreach (var method in multiJson.GetMethods(StaticFlags))
            {
                if (method.Name != "Deserialize" || !method.IsGenericMethodDefinition)
                    continue;
                var parameters = method.GetParameters();
                if (parameters.Length != 4) continue;
                method.MakeGenericMethod(source.GetType())
                    .Invoke(null, new[] { clone, json, graph, true });
                return clone;
            }
            return null;
        }

        private static bool MatchesEdge(
            object edge, string sourceId, int sourceSlot,
            string destinationId, int destinationSlot)
        {
            var output = edge.GetType().GetProperty("outputSlot")?.GetValue(edge);
            var input = edge.GetType().GetProperty("inputSlot")?.GetValue(edge);
            return MatchesSlot(output, sourceId, sourceSlot)
                && MatchesSlot(input, destinationId, destinationSlot);
        }

        private static bool MatchesSlot(object slot, string nodeId, int slotId)
        {
            if (slot == null) return false;
            var node = slot.GetType().GetProperty("node")?.GetValue(slot);
            var id = slot.GetType().GetProperty("slotId")?.GetValue(slot);
            return ShaderGraphApi.GetObjectId(node) == nodeId
                && id is int value && value == slotId;
        }

        private static IEnumerable ReadEnumerable(object instance, string propertyName)
        {
            return instance.GetType().GetProperty(propertyName, InstanceFlags)
                ?.GetValue(instance) as IEnumerable;
        }

        private static UnityEngine.Object[] FindGraphWindows(string assetPath)
        {
            var type = ShaderGraphApi.EditorAssembly.GetType(
                "UnityEditor.ShaderGraph.Drawing.MaterialGraphEditWindow");
            if (type == null) return Array.Empty<UnityEngine.Object>();
            var guid = AssetDatabase.AssetPathToGUID(assetPath);
            var all = Resources.FindObjectsOfTypeAll(type);
            var matches = new System.Collections.Generic.List<UnityEngine.Object>();
            foreach (var window in all)
            {
                var selected = type.GetProperty("selectedGuid", InstanceFlags)
                    ?.GetValue(window) as string;
                if (selected == guid) matches.Add(window);
            }
            return matches.ToArray();
        }

        private static bool TryGetPosition(object node, out Vector2 position)
        {
            position = Vector2.zero;
            try
            {
                var state = node.GetType().GetProperty("drawState", InstanceFlags)
                    ?.GetValue(node);
                var rect = (Rect)state.GetType().GetProperty("position")
                    .GetValue(state);
                position = rect.position;
                return true;
            }
            catch { return false; }
        }

        private static Vector2 ParsePosition(string value)
        {
            var parts = value.Split(',');
            return parts.Length == 2
                && float.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var x)
                && float.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var y)
                ? new Vector2(x, y)
                : Vector2.zero;
        }

        private static MethodInfo FindCompatibleMethod(
            Type type, string name, Type firstParameter)
        {
            foreach (var method in type.GetMethods(InstanceFlags))
            {
                var parameters = method.GetParameters();
                if (method.Name == name && parameters.Length > 0
                    && parameters[0].ParameterType.IsAssignableFrom(firstParameter))
                    return method;
            }
            return null;
        }

        private static MethodInfo FindSingleParameterMethod(Type type, string name)
        {
            foreach (var method in type.GetMethods(InstanceFlags))
                if (method.Name == name && method.GetParameters().Length == 1)
                    return method;
            return null;
        }

        private static MethodInfo FindSingleParameterMethod(
            Type type, string name, Type parameterType)
        {
            foreach (var method in type.GetMethods(InstanceFlags))
            {
                var parameters = method.GetParameters();
                if (method.Name == name && parameters.Length == 1
                    && parameters[0].ParameterType == parameterType)
                    return method;
            }
            return null;
        }

        private static void SetProperty(object instance, string name, object value)
        {
            instance.GetType().GetProperty(name, InstanceFlags)?.SetValue(instance, value);
        }

        private static void InvokeIfPresent(object instance, string methodName)
        {
            instance.GetType().GetMethod(methodName, InstanceFlags, null,
                Type.EmptyTypes, null)?.Invoke(instance, null);
        }

        private static bool Save(string path, object graph, out string error)
        {
            if (ShaderGraphApi.WriteGraph(path, graph))
            {
                error = null;
                return true;
            }
            return Fail("shadergraph_save_failed", out error);
        }

        private static bool Fail(string code, out string error)
        {
            error = code;
            return false;
        }

        private static bool Fail(string code, Exception exception, out string error)
        {
            Debug.LogWarning($"[unity-open-mcp] {code}: {exception}");
            error = code;
            return false;
        }
    }
}
#endif
