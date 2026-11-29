# Unity Open MCP — VFX Graph Extension

Skill for AI agents driving the Unity Visual Effect Graph package
(`com.unity.visualeffectgraph`) in a Unity project through the `unity-open-mcp`
MCP server.

> This domain is **embedded** in the bridge, **compile-gated** on
> `com.unity.visualeffectgraph`, and **auto-activating**. Its tools compile in
> only when the project has `com.unity.visualeffectgraph` installed (the bridge
> sets the `UNITY_OPEN_MCP_EXT_VFX` define automatically). When the package is
> present, the `vfx` group **activates automatically** for the session — its
> tools appear in `ListTools` with no manual `manage_tools` call.

## Preconditions

- Unity Editor is open with the target project.
- `unity_open_mcp_ping` returns `connected: true`.
- The project has `com.unity.visualeffectgraph` installed (requires URP or HDRP).
  If `capabilities` reports the `vfx` group as `available: false`, install the
  package (and a Scriptable Render Pipeline) and let the bridge recompile.
- The `vfx` group is **auto-activated** when the package is present — check
  `unity_open_mcp_manage_tools(action="list_groups")`; the group should show
  `activationSource: "auto"`. If you deactivated it manually, re-activate with
  `manage_tools(action="activate", group="vfx")`.

## Tool prefix

All tools in this pack use `unity_open_mcp_vfx_*`.

## Vocabulary

A **VisualEffectGraph** is a `.vfx` asset — the authored effect graph. It holds
**contexts** (Spawn / Init / Update / Output) which contain **blocks** (the
per-particle operations). It exposes **properties** (named, agent-addressable
parameters) that can be set per-instance at runtime.

## Version-stability note

VFX Graph's editor model (`UnityEditor.VFX`: `VFXGraph`, `VFXContext`,
`VFXBlock`, `VFXSlot`) is internal and changes between package versions. The
bridge isolates that surface behind a compatibility layer that loads, mutates,
and saves graphs headlessly. `vfx_open` returns exact context/block ids and flow
edges from the same model; its window bring-up is skipped in batch mode. Treat a
structured `vfx_api_unavailable` response as a package-compatibility issue and
inspect the installed VFX package version before using a generic C# fallback.

## Canonical workflow: discover + inspect

1. **List effects** — `unity_open_mcp_vfx_list` enumerates every `.vfx` under
   `Assets/`. Optional `filter` substring + `max_results` cap. Returns each
   asset's path, name, and file size.

2. **Open + inspect** — `unity_open_mcp_vfx_open` brings up the VFX Graph
   editor window (or focuses the one already showing the graph) and returns
   `graphModel`: exact context ids, each context's current `settings` map, block
   ids/types, flow edges, plus counts and exposed properties. Read-only, no
   `paths_hint`. `window` picks the window action: `open` (default), `none`
   (summary only — the only choice in batch mode, where `open` refuses
   `editor_window_unavailable`), `close` (refused with
   `graph_has_unsaved_changes` while the graph is dirty, because the VFX window
   drops unsaved edits without asking).

3. **Build topology** — use `vfx_context_add` for Spawn/Initialize/Update/
   Output contexts and `vfx_context_connect` for flow edges. Re-open after
   additions to read exact ids.

4. **Tune contexts** — `vfx_context_set_property` patches a context-level
   setting by `context_id` (the id from `graphModel.contexts[].id`). This is the
   only path to knobs that live on the context rather than on a block — a Spawn
   context's `loopDuration` / `loopCount` (`LoopMode`: Infinite, Constant,
   Random), `delayBeforeLoop` / `delayAfterLoop` (`DelayMode`: None, Constant,
   Random), output blend modes, and so on. Read the current value from
   `graphModel.contexts[].settings` first; enum settings accept the member name
   or its ordinal.

5. **Add and tune blocks** — `vfx_block_add` returns an exact block id.
   `vfx_block_set_input` sets an unlinked input slot; `vfx_block_set_property`
   patches a serialized block field. `vfx_block_edit` remains a compatibility
   selector that edits the first type-name match. Note that
   `vfx_block_set_property` only resolves **blocks** — passing a context id
   returns `vfx_block_not_found`; use `vfx_context_set_property` instead.

6. **Save + verify** — call `vfx_save`, then `vfx_open`. Use `vfx_close` only
   when editor-window cleanup is required. Every mutation needs `paths_hint`
   containing the `.vfx` asset path.

## Common recipes

### Inspect an effect

1. `vfx_list` → find the `.vfx` path.
2. `vfx_open` on the path → read the context/block counts and property names.

### Tune a property on a block

1. `vfx_open` and select the exact `block_id` from `graphModel`.
2. Use `vfx_block_set_input` for named input slots or
   `vfx_block_set_property` for serialized fields.
3. `vfx_save`, then `vfx_open` again to confirm.

### Make a spawner loop a fixed number of times

1. `vfx_open` → take the Spawn context's `id` and read its `settings` map.
2. `vfx_context_set_property` with `property: "loopDuration"`,
   `value_json: "\"Constant\""` (or `"1"` — the ordinal).
3. `vfx_context_set_property` with `property: "loopCount"` the same way.
4. `vfx_save`, then `vfx_open` to confirm the settings map changed. Switching a
   loop mode off Infinite exposes new `LoopDuration` / `LoopCount` input slots
   on the context; there is no typed tool for context input slots yet, so drive
   those with `unity_open_mcp_execute_csharp` if you need non-default values.

### Build a minimal flow

1. `vfx_create` with an `Assets/.../*.vfx` path.
2. Add Spawn, Initialize, and Update contexts with `vfx_context_add`.
3. Connect Spawn → Initialize → Update with `vfx_context_connect`.
4. Add a block such as Gravity with `vfx_block_add`, set its input, then save.

## Agent-sense pairing

- `unity_senses_screenshot` (view: "game") visually confirms the effect on a
  `VisualEffect` component after assignment.
- `unity_senses_profiler_memory` / `unity_open_mcp_profiler_get_script_stats`
  give CPU/frame context — pair with the broader profiler family to profile a
  heavy effect.
- `unity_open_mcp_execute_csharp` is a last-resort fallback for operations not
  represented by typed tools (custom operators, subgraph wiring, event setup).

## Tool reference

| Tool | Mutating | Lifecycle | Notes |
|---|---|---|---|
| `vfx_list` | no (read-only) | none | Enumerate `.vfx` assets under `Assets/`. Gate = Off. |
| `vfx_open` | no (read-only) | none | Exact context/block/flow model + per-context settings map + exposed property names. `window`: open / none / close. Gate = Off. |
| `vfx_create` | yes | editor_settle | Create an empty `.vfx` graph. |
| `vfx_save` / `vfx_close` | yes | editor_settle | Persist the model or close matching graph windows. |
| `vfx_context_add` / `vfx_context_remove` | yes | editor_settle | Add/remove contexts by friendly type or exact id. |
| `vfx_context_connect` / `vfx_context_disconnect` | yes | editor_settle | Edit exact context flow edges. |
| `vfx_context_set_property` | yes | editor_settle | Patch one context-level `[VFXSetting]` by exact context id (spawner loop/delay modes, output settings). |
| `vfx_block_add` / `vfx_block_remove` | yes | editor_settle | Add by type or remove by exact id. |
| `vfx_block_set_property` | yes | editor_settle | Patch one serialized field by exact block id. |
| `vfx_block_set_input` | yes | editor_settle | Set a primitive/vector value on an unlinked input slot. |
| `vfx_block_edit` | yes | editor_settle | Compatibility selector; first matching block type. |

Address every graph by `asset_path` (`Assets/.../*.vfx`). Every mutating tool
requires a non-empty `paths_hint` scoped to the graph asset path — the gate has
no whole-project fallback. Prefer exact ids from `vfx_open` over fuzzy selectors.
