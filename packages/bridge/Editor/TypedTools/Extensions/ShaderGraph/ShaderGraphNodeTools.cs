#if UNITY_OPEN_MCP_EXT_SHADERGRAPH
using System.Text;

namespace UnityOpenMcpBridge.Extensions.ShaderGraphExt
{
    [BridgeToolType]
    public static class ShaderGraphNodeTools
    {
        [BridgeTool("unity_open_mcp_shader_graph_node_remove",
            Title = "ShaderGraph: Remove Node",
            IsMutating = true,
            Gate = GateMode.Enforce,
            IdempotentHint = true,
            DestructiveHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle,
            Group = "shadergraph")]
        [System.ComponentModel.Description(
            "Remove a deletable node from a Shader Graph by node_id. " +
            "Mutating and destructive: paths_hint must include the graph asset.")]
        public static string NodeRemove(
            string asset_path = null,
            string node_id = null,
            string[] paths_hint = null)
        {
            var validation = Validate(asset_path, paths_hint);
            if (validation != null) return validation;
            if (string.IsNullOrEmpty(node_id))
                return Missing("node_id");

            if (!ShaderGraphEditApi.TryRemoveNode(asset_path, node_id, out var error))
                return Failure(error, $"Could not remove node '{node_id}'.");
            return ShaderGraphJson.Ok(
                "\"nodeRemove\":{\"removed\":true,\"nodeId\":"
                + ShaderGraphJson.Esc(node_id) + "}");
        }

        [BridgeTool("unity_open_mcp_shader_graph_node_disconnect",
            Title = "ShaderGraph: Disconnect Nodes",
            IsMutating = true,
            Gate = GateMode.Enforce,
            IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle,
            Group = "shadergraph")]
        [System.ComponentModel.Description(
            "Remove one exact Shader Graph edge identified by source/destination " +
            "node ids and slot ids. Mutating: paths_hint must include the graph.")]
        public static string NodeDisconnect(
            string asset_path = null,
            string source_node_id = null,
            int source_slot = 0,
            string destination_node_id = null,
            int destination_slot = 0,
            string[] paths_hint = null)
        {
            var validation = Validate(asset_path, paths_hint);
            if (validation != null) return validation;
            if (string.IsNullOrEmpty(source_node_id)
                || string.IsNullOrEmpty(destination_node_id))
                return ShaderGraphJson.Error("missing_parameter",
                    "source_node_id and destination_node_id are required.");

            if (!ShaderGraphEditApi.TryDisconnect(
                asset_path, source_node_id, source_slot,
                destination_node_id, destination_slot,
                out var error, out var removed))
                return Failure(error, "Could not remove the requested graph edge.");

            var sb = new StringBuilder(180);
            sb.Append("\"edgeDisconnect\":{");
            sb.Append("\"removedCount\":").Append(removed).Append(',');
            sb.Append("\"sourceNodeId\":").Append(ShaderGraphJson.Esc(source_node_id)).Append(',');
            sb.Append("\"sourceSlot\":").Append(source_slot).Append(',');
            sb.Append("\"destinationNodeId\":").Append(ShaderGraphJson.Esc(destination_node_id)).Append(',');
            sb.Append("\"destinationSlot\":").Append(destination_slot).Append('}');
            return ShaderGraphJson.Ok(sb.ToString());
        }

        [BridgeTool("unity_open_mcp_shader_graph_node_duplicate",
            Title = "ShaderGraph: Duplicate Node",
            IsMutating = true,
            Gate = GateMode.Enforce,
            IdempotentHint = false,
            Lifecycle = LifecyclePolicy.EditorSettle,
            Group = "shadergraph")]
        [System.ComponentModel.Description(
            "Duplicate a Shader Graph node, including serialized settings and " +
            "slots. position is optional 'x,y'; otherwise offsets by 40,40.")]
        public static string NodeDuplicate(
            string asset_path = null,
            string node_id = null,
            string position = null,
            string[] paths_hint = null)
        {
            var validation = Validate(asset_path, paths_hint);
            if (validation != null) return validation;
            if (string.IsNullOrEmpty(node_id)) return Missing("node_id");

            if (!ShaderGraphEditApi.TryDuplicateNode(
                asset_path, node_id, position,
                out var error, out var newNodeId, out var slotsJson))
                return Failure(error, $"Could not duplicate node '{node_id}'.");

            return ShaderGraphJson.Ok(
                "\"nodeDuplicate\":{\"sourceNodeId\":"
                + ShaderGraphJson.Esc(node_id)
                + ",\"nodeId\":" + ShaderGraphJson.Esc(newNodeId ?? "")
                + ",\"slots\":" + (slotsJson ?? "[]") + "}");
        }

        [BridgeTool("unity_open_mcp_shader_graph_node_set_property",
            Title = "ShaderGraph: Set Node Properties",
            IsMutating = true,
            Gate = GateMode.Enforce,
            IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle,
            Group = "shadergraph")]
        [System.ComponentModel.Description(
            "Patch public writable properties on one Shader Graph node. " +
            "properties_json is a partial JSON object keyed by property name; " +
            "keys that match nothing are returned in ignoredProperties.")]
        public static string NodeSetProperty(
            string asset_path = null,
            string node_id = null,
            string properties_json = null,
            string[] paths_hint = null)
        {
            var validation = Validate(asset_path, paths_hint);
            if (validation != null) return validation;
            if (string.IsNullOrEmpty(node_id)) return Missing("node_id");
            if (string.IsNullOrWhiteSpace(properties_json)) return Missing("properties_json");

            if (!ShaderGraphEditApi.TrySetNodeProperties(
                asset_path, node_id, properties_json, out var error, out var ignoredProperties))
                return Failure(error, $"Could not patch node '{node_id}'.");
            var ignoredJson = "["
                + string.Join(",", ignoredProperties.ConvertAll(ShaderGraphJson.Esc))
                + "]";
            return ShaderGraphJson.Ok(
                "\"nodeProperty\":{\"applied\":true,\"nodeId\":"
                + ShaderGraphJson.Esc(node_id)
                + ",\"ignoredProperties\":" + ignoredJson + "}");
        }

        private static string Validate(string assetPath, string[] pathsHint)
        {
            if (pathsHint == null || pathsHint.Length == 0)
                return ShaderGraphJson.Error("paths_hint_required",
                    "This Shader Graph mutation requires paths_hint with the graph asset path.");
            if (string.IsNullOrEmpty(assetPath)) return Missing("asset_path");
            var extension = assetPath.EndsWith(".shadergraph")
                ? ".shadergraph"
                : assetPath.EndsWith(".shadersubgraph") ? ".shadersubgraph" : null;
            if (extension == null)
                return ShaderGraphJson.Error("invalid_parameter",
                    "asset_path must end with .shadergraph or .shadersubgraph.");
            if (!ObjectRefs.AssetWritePath.TryNormalize(
                    assetPath, extension, out var normalized, out var pathError))
                return ShaderGraphJson.Error("invalid_paths", pathError);
            if (!ObjectRefs.AssetWritePath.ScopeCovers(pathsHint, normalized))
                return ShaderGraphJson.Error("paths_hint_mismatch",
                    $"paths_hint must cover the mutated asset '{normalized}'.");
            return null;
        }

        private static string Missing(string parameter)
        {
            return ShaderGraphJson.Error(
                "missing_parameter", $"'{parameter}' is required.");
        }

        private static string Failure(string code, string message)
        {
            return ShaderGraphJson.Error(code ?? "shadergraph_api_unavailable", message);
        }
    }
}
#endif
