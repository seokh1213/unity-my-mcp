#if UNITY_OPEN_MCP_EXT_SHADERGRAPH
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityOpenMcpBridge.Extensions.ShaderGraphExt
{
    [BridgeToolType]
    public static class ShaderGraphAssetTools
    {
        [BridgeTool("unity_open_mcp_shader_graph_save",
            Title = "ShaderGraph: Save",
            IsMutating = true,
            Gate = GateMode.Enforce,
            IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle,
            Group = "shadergraph")]
        [System.ComponentModel.Description(
            "Save a Shader Graph or Shader Sub Graph. Saves the matching open " +
            "graph window when present, otherwise round-trips the disk graph.")]
        public static string Save(
            string asset_path = null,
            string[] paths_hint = null)
        {
            var validation = Validate(asset_path, paths_hint, allowSubGraph: true);
            if (validation != null) return validation;
            if (!ShaderGraphEditApi.TrySave(asset_path, out var error))
                return Failure(error, $"Could not save '{asset_path}'.");
            return ShaderGraphJson.Ok(
                "\"shaderGraphSave\":{\"saved\":true,\"assetPath\":"
                + ShaderGraphJson.Esc(asset_path) + "}");
        }

        [BridgeTool("unity_open_mcp_shader_graph_close",
            Title = "ShaderGraph: Close",
            IsMutating = true,
            Gate = GateMode.Enforce,
            IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle,
            Group = "shadergraph")]
        [System.ComponentModel.Description(
            "Close every Shader Graph window editing asset_path. save_first " +
            "defaults true. Mutating because saving may write the graph asset.")]
        public static string Close(
            string asset_path = null,
            bool save_first = true,
            string[] paths_hint = null)
        {
            var validation = Validate(asset_path, paths_hint, allowSubGraph: true);
            if (validation != null) return validation;
            if (!ShaderGraphEditApi.TryClose(
                asset_path, save_first, out var error, out var closed))
                return Failure(error, $"Could not close '{asset_path}'.");
            return ShaderGraphJson.Ok(
                "\"shaderGraphClose\":{\"closedCount\":" + closed
                + ",\"savedFirst\":" + (save_first ? "true" : "false")
                + ",\"assetPath\":" + ShaderGraphJson.Esc(asset_path) + "}");
        }

        [BridgeTool("unity_open_mcp_shader_graph_subgraph_create",
            Title = "ShaderGraph: Create Sub Graph",
            IsMutating = true,
            Gate = GateMode.Enforce,
            IdempotentHint = false,
            Lifecycle = LifecyclePolicy.EditorSettle,
            Group = "shadergraph")]
        [System.ComponentModel.Description(
            "Create a blank Shader Sub Graph with one Vector4 output at " +
            "subgraph_path ('Assets/.../*.shadersubgraph').")]
        public static string SubGraphCreate(
            string subgraph_path = null,
            string[] paths_hint = null)
        {
            if (paths_hint == null || paths_hint.Length == 0)
                return ShaderGraphJson.Error("paths_hint_required",
                    "subgraph_create requires paths_hint with the new asset path.");
            if (string.IsNullOrEmpty(subgraph_path))
                return ShaderGraphJson.Error("missing_parameter",
                    "'subgraph_path' is required.");
            if (!subgraph_path.EndsWith(".shadersubgraph"))
                return ShaderGraphJson.Error("invalid_parameter",
                    "subgraph_path must end with .shadersubgraph.");
            if (!ObjectRefs.AssetWritePath.TryNormalize(
                    subgraph_path, ".shadersubgraph", out var normalizedPath, out var pathError))
                return ShaderGraphJson.Error("invalid_paths", pathError);
            if (!ObjectRefs.AssetWritePath.ScopeCovers(paths_hint, normalizedPath))
                return ShaderGraphJson.Error("paths_hint_mismatch",
                    $"paths_hint must cover the new asset '{normalizedPath}'.");
            if (AssetDatabase.LoadAssetAtPath<Object>(subgraph_path) != null)
                return ShaderGraphJson.Error("already_exists",
                    $"An asset already exists at '{subgraph_path}'.");

            if (!ShaderGraphEditApi.TryCreateSubGraph(subgraph_path, out var error))
                return Failure(error, $"Could not create '{subgraph_path}'.");
            AssetDatabase.ImportAsset(subgraph_path);
            if (AssetDatabase.LoadAssetAtPath<Object>(subgraph_path) == null)
            {
                // DeleteAsset also removes the .meta; a bare File.Delete left an
                // orphan meta behind for a file that never existed.
                try { AssetDatabase.DeleteAsset(subgraph_path); }
                catch { try { System.IO.File.Delete(subgraph_path); } catch { } }
                return Failure("shadergraph_import_failed",
                    $"Created '{subgraph_path}' but Unity did not import it.");
            }
            return ShaderGraphJson.Ok(
                "\"shaderSubGraph\":{\"created\":true,\"assetPath\":"
                + ShaderGraphJson.Esc(subgraph_path) + "}");
        }

        private static string Validate(
            string assetPath, string[] pathsHint, bool allowSubGraph)
        {
            if (pathsHint == null || pathsHint.Length == 0)
                return ShaderGraphJson.Error("paths_hint_required",
                    "This Shader Graph mutation requires paths_hint with the graph asset path.");
            if (string.IsNullOrEmpty(assetPath))
                return ShaderGraphJson.Error("missing_parameter", "'asset_path' is required.");

            var extension = assetPath.EndsWith(".shadergraph")
                ? ".shadergraph"
                : allowSubGraph && assetPath.EndsWith(".shadersubgraph")
                    ? ".shadersubgraph"
                    : null;
            if (extension == null)
                return ShaderGraphJson.Error(
                    "invalid_parameter", "asset_path has an unsupported graph extension.");

            if (!ObjectRefs.AssetWritePath.TryNormalize(
                    assetPath, extension, out var normalized, out var pathError))
                return ShaderGraphJson.Error("invalid_paths", pathError);
            if (!ObjectRefs.AssetWritePath.ScopeCovers(pathsHint, normalized))
                return ShaderGraphJson.Error("paths_hint_mismatch",
                    $"paths_hint must cover the mutated asset '{normalized}'.");
            return null;
        }

        private static string Failure(string code, string message)
        {
            return ShaderGraphJson.Error(code ?? "shadergraph_api_unavailable", message);
        }
    }
}
#endif
