#if UNITY_OPEN_MCP_EXT_VFX
namespace UnityOpenMcpBridge.Extensions.VFXExt
{
    [BridgeToolType]
    public static class VFXBlockTools
    {
        [BridgeTool("unity_open_mcp_vfx_block_add",
            Title = "VFX Graph: Add Block",
            IsMutating = true, Gate = GateMode.Enforce,
            Lifecycle = LifecyclePolicy.EditorSettle, Group = "vfx")]
        [System.ComponentModel.Description(
            "Add a VFX block to context_id. block_type accepts a class/friendly " +
            "name such as Gravity or SetAttribute. index defaults to append (-1).")]
        public static string BlockAdd(
            string asset_path = null,
            string context_id = null,
            string block_type = null,
            int index = -1,
            string[] paths_hint = null)
        {
            var validation = VFXToolValidation.Mutation(asset_path, paths_hint)
                ?? VFXToolValidation.Required(context_id, "context_id")
                ?? VFXToolValidation.Required(block_type, "block_type");
            if (validation != null) return validation;
            if (!VFXBlockApi.TryAdd(
                asset_path, context_id, block_type, index,
                out var error, out var blockId, out var resolvedType))
                return Failure(error, $"Could not add block '{block_type}'.");
            return VFXJson.Ok("\"vfxBlock\":{\"added\":true,\"blockId\":"
                + VFXJson.Esc(blockId ?? "") + ",\"contextId\":"
                + VFXJson.Esc(context_id) + ",\"type\":"
                + VFXJson.Esc(resolvedType ?? block_type) + "}");
        }

        [BridgeTool("unity_open_mcp_vfx_block_remove",
            Title = "VFX Graph: Remove Block",
            IsMutating = true, Gate = GateMode.Enforce,
            DestructiveHint = true, IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle, Group = "vfx")]
        [System.ComponentModel.Description(
            "Remove a VFX block by block_id. Read ids with vfx_open.")]
        public static string BlockRemove(
            string asset_path = null,
            string block_id = null,
            string[] paths_hint = null)
        {
            var validation = ValidateBlock(asset_path, block_id, paths_hint);
            if (validation != null) return validation;
            if (!VFXBlockApi.TryRemove(asset_path, block_id, out var error))
                return Failure(error, $"Could not remove block '{block_id}'.");
            return VFXJson.Ok("\"vfxBlockRemove\":{\"removed\":true,\"blockId\":"
                + VFXJson.Esc(block_id) + "}");
        }

        [BridgeTool("unity_open_mcp_vfx_block_set_property",
            Title = "VFX Graph: Set Block Property",
            IsMutating = true, Gate = GateMode.Enforce,
            IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle, Group = "vfx")]
        [System.ComponentModel.Description(
            "Patch one serialized VFX block field by block_id. property is the " +
            "serialized field name and value_json is a JSON scalar/object/array.")]
        public static string BlockSetProperty(
            string asset_path = null,
            string block_id = null,
            string property = null,
            string value_json = null,
            string[] paths_hint = null)
        {
            var validation = ValidateBlock(asset_path, block_id, paths_hint)
                ?? VFXToolValidation.Required(property, "property")
                ?? VFXToolValidation.Required(value_json, "value_json");
            if (validation != null) return validation;
            if (!VFXBlockApi.TrySetProperty(
                asset_path, block_id, property, value_json, out var error))
                return Failure(error, $"Could not patch block '{block_id}'.");
            return VFXJson.Ok("\"vfxBlockProperty\":{\"applied\":true,\"blockId\":"
                + VFXJson.Esc(block_id) + ",\"property\":"
                + VFXJson.Esc(property) + "}");
        }

        [BridgeTool("unity_open_mcp_vfx_block_set_input",
            Title = "VFX Graph: Set Block Input",
            IsMutating = true, Gate = GateMode.Enforce,
            IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle, Group = "vfx")]
        [System.ComponentModel.Description(
            "Set an unlinked block input-slot value. input_name is the slot name; " +
            "value_json accepts primitives or vectors as [x,y,z,w].")]
        public static string BlockSetInput(
            string asset_path = null,
            string block_id = null,
            string input_name = null,
            string value_json = null,
            string[] paths_hint = null)
        {
            var validation = ValidateBlock(asset_path, block_id, paths_hint)
                ?? VFXToolValidation.Required(input_name, "input_name")
                ?? VFXToolValidation.Required(value_json, "value_json");
            if (validation != null) return validation;
            if (!VFXBlockApi.TrySetInput(
                asset_path, block_id, input_name, value_json,
                out var error, out var valueType))
                return Failure(error, $"Could not set input '{input_name}'.");
            return VFXJson.Ok("\"vfxBlockInput\":{\"applied\":true,\"blockId\":"
                + VFXJson.Esc(block_id) + ",\"inputName\":"
                + VFXJson.Esc(input_name) + ",\"valueType\":"
                + VFXJson.Esc(valueType ?? "") + "}");
        }

        private static string ValidateBlock(
            string assetPath, string blockId, string[] pathsHint)
        {
            return VFXToolValidation.Mutation(assetPath, pathsHint)
                ?? VFXToolValidation.Required(blockId, "block_id");
        }

        private static string Failure(string error, string message)
        {
            return VFXJson.Error(error ?? "vfx_api_unavailable", message);
        }
    }
}
#endif
