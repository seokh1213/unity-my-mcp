# Unity Open MCP — Shader Graph Extension

Skill for AI agents driving the Unity Shader Graph package
(`com.unity.shadergraph`) in a Unity project through the `unity-open-mcp` MCP
server.

> This domain is **embedded** in the bridge, **compile-gated** on
> `com.unity.shadergraph`, and **auto-activating**. Its tools compile in only
> when the project has `com.unity.shadergraph` installed (the bridge sets the
> `UNITY_OPEN_MCP_EXT_SHADERGRAPH` define automatically). When the package is
> present, the `shadergraph` group **activates automatically** for the session
> — its tools appear in `ListTools` with no manual `manage_tools` call. This is
> the first domain to ship with package-detection auto-activation.

## Preconditions

- Unity Editor is open with the target project.
- `unity_open_mcp_ping` returns `connected: true`.
- The project has `com.unity.shadergraph` installed. If `capabilities` reports
  the `shadergraph` group as `available: false`, install the package (and a
  Scriptable Render Pipeline — URP or HDRP) and let the bridge recompile.
- The `shadergraph` group is **auto-activated** when the package is present —
  check `unity_open_mcp_manage_tools(action="list_groups")`; the group should
  show `activationSource: "auto"`. If you deactivated it manually, re-activate
  with `manage_tools(action="activate", group="shadergraph")`.

## Tool prefix

All tools in this pack use `unity_open_mcp_shader_graph_*` (note the
underscore split — `shader_graph`, matching the catalog word-boundary
convention).

## Vocabulary

A **Shader Graph** is a `.shadergraph` asset — the authored graph that
compiles into a shader. It holds an ordered list of **nodes**, each exposing
input and output **slots** (identified by integer slot ids). **Edges** connect
an output slot of one node to an input slot of another. The graph has one or
more **output nodes** (Vertex / Fragment / etc.) that the rest of the graph
feeds into.

Node **ids** are stable string GUIDs assigned by Shader Graph — read them via
`shader_graph_open` or the return value of `shader_graph_node_add`. Slot ids
are integers; an `open` summary lists each node's slots with `{ id, name }`.

## Version-stability note

Shader Graph's editing API (`UnityEditor.ShaderGraph`: `GraphData`,
`AbstractMaterialNode`, slots) is partially internal and shifts across package
versions. The bridge localizes this behind compatibility helpers and uses
Shader Graph's disk load/write APIs, including in batch mode. `shader_graph_open`
returns exact node and edge data from the same graph model. A structured
`shadergraph_api_unavailable` response indicates a package-version mismatch;
inspect compatibility before reaching for generic C# execution.

## Canonical workflow: build a graph

1. **Create the asset** — `unity_open_mcp_shader_graph_create` writes a new
   `.shadergraph` at `asset_path` (an `Assets/.../*.shadergraph` path; parent
   folder must exist). `shader_type` selects the template: `Unlit` (default),
   `Lit`, `Decal`, `Fullscreen`, `Blank`. Returns the created asset path.

2. **Open + inspect** — `unity_open_mcp_shader_graph_open` brings up the
   Shader Graph editor window and returns a structured summary: node count,
   each node's `{ id, name, type, position, slots }`, edge count, each edge's
   `{ outputNodeId, outputSlot, inputNodeId, inputSlot }`. Read-only, no
   `paths_hint`. **Always call this first** to learn the existing node/slot
   ids and the output node's input slots.

3. **Add nodes** — `unity_open_mcp_shader_graph_node_add` per node. `node_type`
   is a friendly name (`UV`, `Multiply`, `Sample Texture 2D`, `Add`, `Time`,
   `Color`, `Vector3`, …) or a full `UnityEditor.ShaderGraph` class name.
   `position` is `x,y` in graph space. `properties_json` optionally seeds
   initial field values. Returns the new node's id + its slot ids.

4. **Connect nodes** — `unity_open_mcp_shader_graph_node_connect` wires an
   output slot to an input slot. Pass `source_node_id` + `source_slot`
   (output) and `destination_node_id` + `destination_slot` (input). Idempotent
   (re-connecting an existing edge is a no-op success).

5. **Edit precisely** — use `node_duplicate`, `node_set_property`,
   `node_disconnect`, and `node_remove` with exact ids. Destructive edits should
   be followed by an immediate `open` verification.

6. **Save + verify** — call `shader_graph_save`, then `shader_graph_open` to
   confirm the graph structure;
   `unity_open_mcp_shader_get_data` on the asset path inspects the compiled
   shader properties (the runtime-facing surface — complementary, not
   overlapping with the graph tools).

## Common recipes

### Texture-tinted color

1. `shader_graph_create` → `Assets/Shaders/Tinted.shadergraph` (`shader_type:
   "Unlit"`).
2. `shader_graph_open` to read the output node's id + the Fragment input slot
   id.
3. `shader_graph_node_add` `node_type: "Sample Texture 2D"` → note node id +
   its output slot.
4. `shader_graph_node_add` `node_type: "Color"` → note node id + output slot.
5. `shader_graph_node_add` `node_type: "Multiply"` → note id + its two input
   slots.
6. `shader_graph_node_connect`: SampleTexture2D.out → Multiply.in0,
   Color.out → Multiply.in1, Multiply.out → Fragment.input.

### Sub-graph reuse

Use `shader_graph_subgraph_create` to create a blank `.shadersubgraph` with a
Vector4 output. `shader_graph_open` lists its exact node/slot ids. Sub Graph
instance-node creation still depends on the installed Shader Graph package's
node types; inspect the new node after adding it before connecting ports.

## Agent-sense pairing

- `unity_senses_screenshot` (view: "game") visually confirms the shader on a
  material after assignment.
- `unity_open_mcp_shader_get_data` / `unity_open_mcp_shader_list_all` inspect
  the **compiled** shader (properties, passes, compile errors) — the runtime
  surface, complementary to this authoring surface.
- `unity_open_mcp_execute_csharp` is a last-resort fallback for unrepresented
  operations such as keyword/target configuration or custom package nodes.

## Tool reference

| Tool | Mutating | Lifecycle | Notes |
|---|---|---|---|
| `shader_graph_create` | yes | editor_settle | New `.shadergraph` from a template. |
| `shader_graph_open` | no (read-only) | none | Window bring-up + structured node/edge summary. Gate = Off. |
| `shader_graph_node_add` | yes | editor_settle | Add a node by friendly name or class name. |
| `shader_graph_node_connect` | yes | editor_settle | Connect output slot → input slot. Idempotent. |
| `shader_graph_node_remove` | yes | editor_settle | Remove a deletable node and its edges. |
| `shader_graph_node_disconnect` | yes | editor_settle | Remove one exact edge. Idempotent. |
| `shader_graph_node_duplicate` | yes | editor_settle | Clone serialized node settings and slots. |
| `shader_graph_node_set_property` | yes | editor_settle | Apply a partial Unity Editor JSON field patch. |
| `shader_graph_save` / `shader_graph_close` | yes | editor_settle | Persist the graph or close matching windows. |
| `shader_graph_subgraph_create` | yes | editor_settle | Create a blank `.shadersubgraph` with Vector4 output. |

Address every graph by `asset_path` (`Assets/.../*.shadergraph`). Every
mutating tool requires a non-empty `paths_hint` scoped to the graph asset path
— the gate has no whole-project fallback. Always re-open after a mutation and
use the returned ids for the next operation.
