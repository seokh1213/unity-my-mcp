# Unity Open MCP — Input System Extension

Skill for AI agents driving the Unity Input System in a project through the `unity-open-mcp` MCP server.

> This domain is **embedded** in the bridge and **opt-in**. Its tools compile in
> only when the project has `com.unity.inputsystem` installed (the bridge sets
> the `UNITY_OPEN_MCP_EXT_INPUTSYSTEM` define automatically). Its tool group is
> **hidden** from `ListTools` until the connected session activates it.

## Preconditions

- Unity Editor is open with the target project.
- `unity_open_mcp_ping` returns `connected: true`.
- The project has `com.unity.inputsystem` installed. If `capabilities` reports
  the `input-system` group as `available: false`, install the package and let the
  bridge recompile.
- The `input-system` tool group is activated — call
  `unity_open_mcp_manage_tools(action="activate", group="input-system")` before
  invoking any `inputsystem_*` tool.
  Fresh sessions start with two default-on groups (`core` and `gate-and-verify`); activate the other groups you need on demand.
- The Unity project has `com.unity.inputsystem` available.
- `ProjectSettings/ProjectSettings.asset` has `activeInputHandler` set to a valid value: `0` (Old Input Manager), `1` (Input System only), or `2` (Both). A value of `-1` (Unity's "not configured" sentinel) makes the Input System throw `ArgumentException: Invalid value of 'activeInputHandler' setting: -1` in its static constructor on every editor update, which blocks the bridge from loading. If you see that exception in `read_compile_errors` / the console, set `activeInputHandler: 2` directly in the asset file (or use `settings_set_player` with `activeInputHandling: "both"` once the bridge is up).

## Tool prefix

All tools in this pack use `unity_open_mcp_inputsystem_*`. Asset-authoring mutators target a `.inputactions` path — every one runs the full gate path with `paths_hint` scoped to that asset — and `inputsystem_get` is gate-free. The PlayMode simulation / record / replay tools mutate runtime state or `Library` traces only, so they are gate-free and take no `paths_hint`.

## What is an InputActionAsset?

A `.inputactions` file is a JSON graph with four nested layers:

```
InputActionAsset
├── ActionMap[]           (group of related actions, e.g. 'Player', 'UI')
│   ├── Action[]          (a single input intent, e.g. 'Jump', 'Move')
│   │   └── InputBinding[]  (control paths, e.g. '<Keyboard>/space')
│   └── ...
└── InputControlScheme[]  (device sets, e.g. 'KeyboardMouse', 'Gamepad')
```

A binding's `groups` field ties it to one or more control schemes by name.

## Canonical workflow: a Player action map

1. **Discover** — `unity_open_mcp_inputsystem_get` on an existing `.inputactions` asset to read its maps / actions / bindings before mutating.
2. **Create the asset** — `unity_open_mcp_inputsystem_asset_create` with an `asset_path` ending in `.inputactions`. Pass `initial_action_map: "Player"` to seed the first map in one call. Create intermediate folders first with `assets_create_folder`.
3. **Add a control scheme** — `unity_open_mcp_inputsystem_controlscheme_add` with `scheme_name: "KeyboardMouse"` and `required_devices: ["<Keyboard>", "<Mouse>"]`. Bindings that should only fire under this scheme set `groups: "KeyboardMouse"`.
4. **Add actions** — `unity_open_mcp_inputsystem_action_add` per action. Pick `action_type`:
   - `Button` — edge-triggered (jump, fire).
   - `Value` — continuous analog (move, look). Set `expected_control_type: "Vector2"`.
   - `PassThrough` — raw state passthrough (rare).
5. **Add bindings** — `unity_open_mcp_inputsystem_binding_add` for a single key/button, OR `unity_open_mcp_inputsystem_binding_composite_add` for a multi-key composite (WASD).
6. **Verify** — `unity_open_mcp_inputsystem_get` reflects the resulting structure.

### Composite bindings (WASD move)

A `2DVector` composite synthesizes a `Vector2` from four part bindings:

```json
{
  "composite": "2DVector",
  "parts_json": "[{\"name\":\"up\",\"path\":\"<Keyboard>/w\"},{\"name\":\"down\",\"path\":\"<Keyboard>/s\"},{\"name\":\"left\",\"path\":\"<Keyboard>/a\"},{\"name\":\"right\",\"path\":\"<Keyboard>/d\"}]"
}
```

Composite types and their parts:

| Composite | Parts |
|---|---|
| `2DVector` | `up`, `down`, `left`, `right` |
| `1DAxis` | `negative`, `positive` |
| `Dpad` | `up`, `down`, `left`, `right` |
| `Axis` | `negative`, `positive` |

Each part is one entry in `parts_json` with `name`, `path`, and optional `groups`.

## Common recipes

### Keyboard + mouse player controller

1. `inputsystem_asset_create` → `Assets/Input/Player.inputactions` with `initial_action_map: "Player"`.
2. `inputsystem_controlscheme_add` → `KeyboardMouse` with `required_devices: ["<Keyboard>", "<Mouse>"]`.
3. `inputsystem_action_add` → `Move` (Value, `expected_control_type: "Vector2"`).
4. `inputsystem_binding_composite_add` → 2DVector WASD on `Move`.
5. `inputsystem_action_add` → `Look` (Value, `expected_control_type: "Vector2"`).
6. `inputsystem_binding_add` → `<Mouse>/delta` on `Look` with `groups: "KeyboardMouse"`.
7. `inputsystem_action_add` → `Fire` (Button).
8. `inputsystem_binding_add` → `<Mouse>/leftButton` on `Fire`.

### Gamepad + keyboard dual-bind

Add a `Gamepad` control scheme, then add bindings with `groups: "Gamepad"` alongside the keyboard bindings. A binding with no `groups` fires under every scheme.

## Canonical workflow: PlayMode input and replay

1. Enter Play Mode with `editor_set_state` and wait until `ping.isPlaying` is
   true. Runtime input tools refuse Edit Mode.
2. Use `inputsystem_input_send` for a single control. Example: send `1` to
   `<Keyboard>/space` with `hold_seconds: 0.1` for a press/release.
3. For movement or UI flows, use `inputsystem_sequence_play` with an array of
   `{at_seconds, control_path, value_json}`. `value_json` is a JSON value encoded
   as a string, such as `"1"` or `"[0.5,-1]"`.
4. Poll `inputsystem_runtime_status`; cancel a bad timeline with
   `inputsystem_sequence_cancel`.
5. To capture a human or synthetic run, call `inputsystem_record_start`, drive
   inputs, then `inputsystem_record_stop`. The trace is written beneath
   `Library/UnityOpenMCP/InputRecordings` and never enters source control.
6. Replay with `inputsystem_replay` using `timed` (original timing), `frames`
   (recorded update boundaries), or `immediate` (queue all now). New temporary
   devices are the safe default. Stop early with `inputsystem_replay_stop`.

### Deterministic WASD sequence

```json
[
  {"at_seconds":0,"control_path":"<Keyboard>/w","value_json":"1"},
  {"at_seconds":0.5,"control_path":"<Keyboard>/w","value_json":"0"},
  {"at_seconds":0.5,"control_path":"<Keyboard>/space","value_json":"1"},
  {"at_seconds":0.6,"control_path":"<Keyboard>/space","value_json":"0"}
]
```

Take a `unity_senses_screenshot` or inspect scene components before and after
the sequence. Input injection confirms behavior; it does not by itself prove
the expected game-state transition.

These tools queue Input System control values, so `InputAction` callbacks see
them. The `inputsim_*` tools in the `input-simulation` group dispatch one level
lower — uGUI pointer events and device state — and are the better fit for
clicking a named on-screen control.

## Error codes

| Code | Meaning |
|---|---|
| `paths_hint_required` | Mutating tool called with no `paths_hint`. |
| `invalid_asset_path` | `asset_path` is not `Assets/`-rooted or does not end in `.inputactions`. |
| `asset_already_exists` | `inputsystem_asset_create` over an existing path. |
| `asset_not_found` | No `.inputactions` asset at the path (or path invalid). |
| `actionmap_not_found` / `action_not_found` | Map or action name does not exist in the asset. |
| `actionmap_already_exists` / `action_already_exists` / `controlscheme_already_exists` | Duplicate name. |
| `missing_parameter` | A required parameter was empty. |
| `play_mode_required` | A runtime input/record/replay tool was called in Edit Mode. |
| `input_control_not_found` / `input_device_layout_not_found` | The control path or device layout could not be resolved. |
| `input_value_unsupported` | The JSON value does not match the control value type. |
| `input_recording_active` / `input_recording_not_active` | Recording lifecycle conflict. |
| `input_recording_exists` / `input_recording_not_found` | Recording id collision or missing trace. |
| `input_replay_active` | A replay is already running. Stop it before starting another. |

## Tool reference

| Tool | Mutating | Lifecycle | Notes |
|---|---|---|---|
| `inputsystem_asset_create` | yes | editor_settle | Creates a new `.inputactions` asset. |
| `inputsystem_actionmap_add` | yes | editor_settle | Adds an ActionMap. |
| `inputsystem_action_add` | yes | editor_settle | Adds an Action + optional initial binding. |
| `inputsystem_binding_add` | yes | editor_settle | Adds a simple binding. |
| `inputsystem_binding_composite_add` | yes | editor_settle | Adds a composite binding (2DVector / 1DAxis / …). |
| `inputsystem_controlscheme_add` | yes | editor_settle | Adds a control scheme + device requirements. |
| `inputsystem_get` | no | none | Reads the full asset structure. |
| `inputsystem_input_send` | runtime | none | Queue one control value and optional timed release. Play Mode only. |
| `inputsystem_sequence_play` / `sequence_cancel` | runtime | none | Schedule/cancel a bounded input timeline. |
| `inputsystem_runtime_status` | no | none | Read sequence, recording, and replay progress. |
| `inputsystem_record_start` / `record_stop` | runtime/Library | none | Capture an InputEventTrace and persist it under `Library`. |
| `inputsystem_recordings_list` | no | none | List persisted `.inputtrace` files. |
| `inputsystem_replay` / `replay_stop` | runtime | none | Replay/stop a trace using temporary devices by default. |

Every `.inputactions` mutator requires a non-empty `paths_hint` scoped to the asset path — the gate has no whole-project fallback. PlayMode runtime tools are live-only and gate-free.
