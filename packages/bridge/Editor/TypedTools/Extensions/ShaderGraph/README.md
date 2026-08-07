# ShaderGraph — embedded domain tools

Shader Graph typed tools (`unity_open_mcp_shader_graph_*`), embedded inside the
bridge. Eleven tools cover graph creation and inspection, node add/remove/
duplicate/property edits, edge connect/disconnect, explicit save/close, and
blank Shader Sub Graph creation.

## Compile gate

Two-layer gate (see `docs/contributing/extensions.md` §Embedded domain model):

1. The bridge root asmdef
   (`packages/bridge/Editor/com.seokh1213.unity-open-mcp-bridge.Editor.asmdef`)
   sets `UNITY_OPEN_MCP_EXT_SHADERGRAPH` via `versionDefines` when
   `com.unity.shadergraph` resolves.
2. This folder's sub-asmdef carries
   `defineConstraints: ["UNITY_OPEN_MCP_EXT_SHADERGRAPH"]` and references
   `Unity.ShaderGraph.Editor`. Unity only compiles it when the define is set,
   so the optional package reference never breaks a project that lacks it.

Each source file additionally wraps its body in
`#if UNITY_OPEN_MCP_EXT_SHADERGRAPH` as a belt-and-suspenders guard.

## Auto-activation (M20 Plan 7 / T20.7.0)

This is the first domain that ships with **auto-activation**: the
`shadergraph` group activates automatically for the session when
`com.unity.shadergraph` is installed — no manual `manage_tools` call required.
Auto-activation is ephemeral (per session, resets on server restart) and is
additive to the manual-activation model. Deactivate via
`unity_open_mcp_manage_tools(action="deactivate", group="shadergraph")` to
hide the tools.

## Reflection over the editing API

Shader Graph's editing API (`UnityEditor.ShaderGraph`: `GraphData`,
`AbstractMaterialNode`, `MaterialSlot`) is partially internal and the exact
surface shifts across `com.unity.shadergraph` versions. Mutations are wrapped
behind `ShaderGraphApi` and `ShaderGraphEditApi`, so version-specific changes
remain localized. Graphs load and save through Shader Graph's own disk helpers;
the same operations work headlessly in batch mode. When a required member is
unavailable, tools return `shadergraph_api_unavailable` instead of throwing.

## Tool group

All eleven tools belong to the `shadergraph` group. Auto-activated
when `com.unity.shadergraph` is present; otherwise hidden from `ListTools`
until the session activates the group via `unity_open_mcp_manage_tools`.
Every mutating member runs the full gate path with `paths_hint` scoped to the
graph asset path; `open` is read-only (`Gate = Off`).

## Tool surface

- Asset lifecycle: `create`, `open`, `save`, `close`, `subgraph_create`.
- Nodes: `node_add`, `node_remove`, `node_duplicate`, `node_set_property`.
- Edges: `node_connect`, `node_disconnect`.

Use the stable node and slot ids returned by `open`. `node_set_property` accepts
a partial Unity Editor JSON object; inspect and verify the graph after patching.

## Relationship to the inspect surface

`unity_open_mcp_shader_get_data` / `unity_open_mcp_shader_list_all` read
**compiled shader properties** (the runtime-facing surface). This pack reads
and edits the **graph structure** (the authoring-facing surface). They are
complementary: use `shader_get_data` to inspect a shader's properties, and
`shader_graph_*` to author the graph that produces them.
