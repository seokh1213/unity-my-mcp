# VFX Graph — embedded domain tools

VFX Graph typed tools (`unity_open_mcp_vfx_*`), embedded inside the bridge.
Fourteen tools cover discovery, exact graph inspection, asset lifecycle,
context/flow topology, block lifecycle, serialized properties, and block input
values.

## Compile gate

Two-layer gate (see `docs/contributing/extensions.md` §Embedded domain model):

1. The bridge root asmdef
   (`packages/bridge/Editor/com.seokh1213.unity-open-mcp-bridge.Editor.asmdef`)
   sets `UNITY_OPEN_MCP_EXT_VFX` via `versionDefines` when
   `com.unity.visualeffectgraph` resolves.
2. This folder's sub-asmdef carries
   `defineConstraints: ["UNITY_OPEN_MCP_EXT_VFX"]` and references
   `Unity.VisualEffectGraph.Editor`. Unity only compiles it when the define is
   set, so the optional package reference never breaks a project that lacks it.

Each source file additionally wraps its body in `#if UNITY_OPEN_MCP_EXT_VFX` as a
belt-and-suspenders guard.

## Auto-activation (M20 Plan 7 / T20.7.0)

This domain ships with **auto-activation**: the `vfx` group activates
automatically for the session when `com.unity.visualeffectgraph` is installed —
no manual `manage_tools` call required. Auto-activation is ephemeral (per
session, resets on server restart) and is additive to the manual-activation
model. Deactivate via `unity_open_mcp_manage_tools(action="deactivate", group="vfx")`
to hide the tools.

## Reflection over the editing API

VFX Graph's editing API (`UnityEditor.VFX`: `VFXGraph`, `VFXContext`, `VFXBlock`,
`VFXSlot`) is internal and version-sensitive. `VFXGraphAccess` centralizes
resource lookup, graph loading, ids, model serialization, saving, and window
handling. Mutations work headlessly; opening a VFX Graph window is optional.
Compatibility failures return structured errors instead of escaping exceptions.

## Tool group

All fourteen tools belong to the `vfx` group. Auto-activated when
`com.unity.visualeffectgraph` is present; otherwise hidden from `ListTools` until
the session activates the group via `unity_open_mcp_manage_tools`. `list` and
`open` are read-only (`Gate = Off`); every mutation runs the full gate path with
`paths_hint` scoped to the `.vfx` asset path (`EditorSettle` lifecycle).

## Tool surface

- Discovery: `list`, `open`.
- Asset lifecycle: `create`, `save`, `close`.
- Context topology: `context_add`, `context_remove`, `context_connect`,
  `context_disconnect`.
- Blocks: `block_add`, `block_remove`, `block_set_property`, `block_set_input`.
- Compatibility selector: `block_edit` patches the first type-name match;
  prefer exact `block_id` tools in new workflows.
