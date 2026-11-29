#if UNITY_OPEN_MCP_EXT_VFX
namespace UnityOpenMcpBridge.Extensions.VFXExt
{
    [BridgeToolType]
    public static class VFXContextTools
    {
        [BridgeTool("unity_open_mcp_vfx_context_add",
            Title = "VFX Graph: Add Context",
            IsMutating = true, Gate = GateMode.Enforce,
            Lifecycle = LifecyclePolicy.EditorSettle, Group = "vfx")]
        [System.ComponentModel.Description(
            "Add a VFX context. context_type accepts friendly names such as " +
            "Spawn, Initialize, Update, Point Output, or a full editor type name. " +
            "position is optional 'x,y'; label is optional.")]
        public static string ContextAdd(
            string asset_path = null,
            string context_type = null,
            string position = null,
            string label = null,
            string[] paths_hint = null)
        {
            var validation = VFXToolValidation.Mutation(asset_path, paths_hint)
                ?? VFXToolValidation.Required(context_type, "context_type");
            if (validation != null) return validation;
            if (!VFXContextApi.TryAdd(
                asset_path, context_type, position, label,
                out var error, out var contextId, out var resolvedType))
                return Failure(error, $"Could not add context '{context_type}'.");
            return VFXJson.Ok("\"vfxContext\":{\"added\":true,\"contextId\":"
                + VFXJson.Esc(contextId ?? "") + ",\"type\":"
                + VFXJson.Esc(resolvedType ?? context_type) + "}");
        }

        [BridgeTool("unity_open_mcp_vfx_context_remove",
            Title = "VFX Graph: Remove Context",
            IsMutating = true, Gate = GateMode.Enforce,
            DestructiveHint = true, IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle, Group = "vfx")]
        [System.ComponentModel.Description(
            "Remove a VFX context and its blocks/flow links by context_id. " +
            "Read ids with vfx_open.")]
        public static string ContextRemove(
            string asset_path = null,
            string context_id = null,
            string[] paths_hint = null)
        {
            var validation = VFXToolValidation.Mutation(asset_path, paths_hint)
                ?? VFXToolValidation.Required(context_id, "context_id");
            if (validation != null) return validation;
            if (!VFXContextApi.TryRemove(asset_path, context_id, out var error))
                return Failure(error, $"Could not remove context '{context_id}'.");
            return VFXJson.Ok("\"vfxContextRemove\":{\"removed\":true,\"contextId\":"
                + VFXJson.Esc(context_id) + "}");
        }

        [BridgeTool("unity_open_mcp_vfx_context_set_property",
            Title = "VFX Graph: Set Context Property",
            IsMutating = true, Gate = GateMode.Enforce,
            IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle, Group = "vfx")]
        [System.ComponentModel.Description(
            "Patch one context-level VFX setting by context_id (the id vfx_open " +
            "returns in graphModel.contexts[].id). property is the serialized " +
            "setting name — e.g. VFXBasicSpawner's loopDuration / loopCount " +
            "(LoopMode: Infinite, Constant, Random) or delayBeforeLoop / " +
            "delayAfterLoop (DelayMode: None, Constant, Random). value_json is a " +
            "JSON scalar; enum settings accept the member name or its ordinal. " +
            "Read current values from vfx_open's graphModel.contexts[].settings. " +
            "Use vfx_block_set_property for block fields.")]
        public static string ContextSetProperty(
            string asset_path = null,
            string context_id = null,
            string property = null,
            string value_json = null,
            string[] paths_hint = null)
        {
            var validation = VFXToolValidation.Mutation(asset_path, paths_hint)
                ?? VFXToolValidation.Required(context_id, "context_id")
                ?? VFXToolValidation.Required(property, "property")
                ?? VFXToolValidation.Required(value_json, "value_json");
            if (validation != null) return validation;
            if (!VFXContextApi.TrySetProperty(
                asset_path, context_id, property, value_json,
                out var error, out var valueType))
                return Failure(error, $"Could not patch context '{context_id}'.");
            return VFXJson.Ok("\"vfxContextProperty\":{\"applied\":true,\"contextId\":"
                + VFXJson.Esc(context_id) + ",\"property\":"
                + VFXJson.Esc(property) + ",\"valueType\":"
                + VFXJson.Esc(valueType ?? "") + "}");
        }

        [BridgeTool("unity_open_mcp_vfx_context_connect",
            Title = "VFX Graph: Connect Contexts",
            IsMutating = true, Gate = GateMode.Enforce,
            IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle, Group = "vfx")]
        [System.ComponentModel.Description(
            "Connect one VFX context flow output to another context flow input. " +
            "Slot indices default to zero.")]
        public static string ContextConnect(
            string asset_path = null,
            string source_context_id = null,
            int source_slot = 0,
            string destination_context_id = null,
            int destination_slot = 0,
            string[] paths_hint = null)
        {
            var validation = ValidateEdge(
                asset_path, source_context_id, destination_context_id, paths_hint);
            if (validation != null) return validation;
            if (!VFXContextApi.TryLink(
                asset_path, source_context_id, source_slot,
                destination_context_id, destination_slot,
                out var error, out var changed))
                return Failure(error, "Could not connect the VFX contexts.");
            return EdgeJson("vfxContextConnect", changed,
                source_context_id, source_slot,
                destination_context_id, destination_slot);
        }

        [BridgeTool("unity_open_mcp_vfx_context_disconnect",
            Title = "VFX Graph: Disconnect Contexts",
            IsMutating = true, Gate = GateMode.Enforce,
            IdempotentHint = true,
            Lifecycle = LifecyclePolicy.EditorSettle, Group = "vfx")]
        [System.ComponentModel.Description(
            "Disconnect one exact VFX context flow edge. Missing edges are a no-op.")]
        public static string ContextDisconnect(
            string asset_path = null,
            string source_context_id = null,
            int source_slot = 0,
            string destination_context_id = null,
            int destination_slot = 0,
            string[] paths_hint = null)
        {
            var validation = ValidateEdge(
                asset_path, source_context_id, destination_context_id, paths_hint);
            if (validation != null) return validation;
            if (!VFXContextApi.TryUnlink(
                asset_path, source_context_id, source_slot,
                destination_context_id, destination_slot,
                out var error, out var changed))
                return Failure(error, "Could not disconnect the VFX contexts.");
            return EdgeJson("vfxContextDisconnect", changed,
                source_context_id, source_slot,
                destination_context_id, destination_slot);
        }

        private static string ValidateEdge(
            string assetPath, string sourceId, string destinationId,
            string[] pathsHint)
        {
            return VFXToolValidation.Mutation(assetPath, pathsHint)
                ?? VFXToolValidation.Required(sourceId, "source_context_id")
                ?? VFXToolValidation.Required(destinationId, "destination_context_id");
        }

        private static string EdgeJson(
            string name, bool changed, string sourceId, int sourceSlot,
            string destinationId, int destinationSlot)
        {
            return VFXJson.Ok("\"" + name + "\":{\"changed\":"
                + (changed ? "true" : "false") + ",\"sourceContextId\":"
                + VFXJson.Esc(sourceId) + ",\"sourceSlot\":" + sourceSlot
                + ",\"destinationContextId\":" + VFXJson.Esc(destinationId)
                + ",\"destinationSlot\":" + destinationSlot + "}");
        }

        private static string Failure(string error, string message)
        {
            return VFXJson.Error(error ?? "vfx_api_unavailable", message);
        }
    }
}
#endif
