#if UNITY_OPEN_MCP_EXT_VFX
using System.IO;
using UnityEditor;
using UnityEngine;

namespace UnityOpenMcpBridge.Extensions.VFXExt
{
    [BridgeToolType]
    public static class VFXAssetTools
    {
        [BridgeTool("unity_open_mcp_vfx_create",
            Title = "VFX Graph: Create Empty Graph",
            IsMutating = true, Gate = GateMode.Enforce,
            Lifecycle = LifecyclePolicy.EditorSettle, Group = "vfx")]
        [System.ComponentModel.Description(
            "Create an empty Visual Effect Graph at asset_path. The path must " +
            "end in .vfx and paths_hint must include it.")]
        public static string Create(string asset_path = null, string[] paths_hint = null)
        {
            var validation = VFXToolValidation.Mutation(asset_path, paths_hint);
            if (validation != null) return validation;
            if (File.Exists(asset_path)
                || AssetDatabase.LoadAssetAtPath<Object>(asset_path) != null)
                return VFXJson.Error("already_exists",
                    $"An asset already exists at '{asset_path}'.");
            if (!VFXGraphAccess.TryCreate(asset_path, out var error))
                return Failure(error, $"Could not create '{asset_path}'.");
            return VFXJson.Ok("\"vfxCreate\":{\"created\":true,\"assetPath\":"
                + VFXJson.Esc(asset_path) + "}");
        }

        [BridgeTool("unity_open_mcp_vfx_save",
            Title = "VFX Graph: Save",
            IsMutating = true, Gate = GateMode.Enforce,
            IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle, Group = "vfx")]
        [System.ComponentModel.Description(
            "Persist the VFX graph model and all sub-assets to its .vfx file.")]
        public static string Save(string asset_path = null, string[] paths_hint = null)
        {
            var validation = VFXToolValidation.Mutation(asset_path, paths_hint);
            if (validation != null) return validation;
            if (!VFXGraphAccess.TrySave(asset_path, out var error))
                return Failure(error, $"Could not save '{asset_path}'.");
            return VFXJson.Ok("\"vfxSave\":{\"saved\":true,\"assetPath\":"
                + VFXJson.Esc(asset_path) + "}");
        }

        [BridgeTool("unity_open_mcp_vfx_close",
            Title = "VFX Graph: Close",
            IsMutating = true, Gate = GateMode.Enforce,
            IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle, Group = "vfx")]
        [System.ComponentModel.Description(
            "Close every VFX Graph window displaying asset_path. save_first defaults true.")]
        public static string Close(
            string asset_path = null, bool save_first = true,
            string[] paths_hint = null)
        {
            var validation = VFXToolValidation.Mutation(asset_path, paths_hint);
            if (validation != null) return validation;
            if (!VFXGraphAssetApi.TryClose(
                asset_path, save_first, out var error, out var closed))
                return Failure(error, $"Could not close '{asset_path}'.");
            return VFXJson.Ok("\"vfxClose\":{\"closedCount\":" + closed
                + ",\"savedFirst\":" + (save_first ? "true" : "false")
                + ",\"assetPath\":" + VFXJson.Esc(asset_path) + "}");
        }

        private static string Failure(string error, string message)
        {
            return VFXJson.Error(error ?? "vfx_api_unavailable", message);
        }
    }

    internal static class VFXToolValidation
    {
        internal static string Mutation(string assetPath, string[] pathsHint)
        {
            if (pathsHint == null || pathsHint.Length == 0)
                return VFXJson.Error("paths_hint_required",
                    "This VFX Graph mutation requires paths_hint with the .vfx asset path.");
            if (string.IsNullOrWhiteSpace(assetPath))
                return VFXJson.Error("missing_parameter", "'asset_path' is required.");

            // The package's CreateNew writes the raw string straight to disk, so
            // a relative or absolute path here would create a file outside the
            // project. Normalize and require the exact Assets/ root first.
            if (!ObjectRefs.AssetWritePath.TryNormalize(
                    assetPath, ".vfx", out var normalized, out var pathError))
                return VFXJson.Error("invalid_paths", pathError);
            if (!ObjectRefs.AssetWritePath.ScopeCovers(pathsHint, normalized))
                return VFXJson.Error("paths_hint_mismatch",
                    $"paths_hint must cover the mutated asset '{normalized}'.");
            return null;
        }

        internal static string Required(string value, string parameter)
        {
            return string.IsNullOrWhiteSpace(value)
                ? VFXJson.Error("missing_parameter", $"'{parameter}' is required.")
                : null;
        }
    }
}
#endif
