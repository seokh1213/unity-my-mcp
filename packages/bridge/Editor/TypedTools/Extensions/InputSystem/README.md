# InputSystem — embedded domain tools

Input System typed tools (`unity_open_mcp_inputsystem_*`), embedded inside the
bridge. Sixteen tools combine seven `.inputactions` authoring operations with
nine PlayMode operations: direct input, timed sequences, runtime status,
InputEventTrace recording, recording discovery, and replay.

The authoring layer originated in the former standalone extension pack. The
this implementation adds runtime automation without changing those existing contracts.

## Compile gate

Two-layer gate (see `docs/contributing/extensions.md` §Embedded domain model):

1. The bridge root asmdef
   (`packages/bridge/Editor/com.seokh1213.unity-open-mcp-bridge.Editor.asmdef`)
   sets `UNITY_OPEN_MCP_EXT_INPUTSYSTEM` via `versionDefines` when
   `com.unity.inputsystem` resolves.
2. This folder's sub-asmdef carries
   `defineConstraints: ["UNITY_OPEN_MCP_EXT_INPUTSYSTEM"]` and references
   `Unity.InputSystem`. Unity only compiles it when the define is set, so the
   optional package reference never breaks a project that lacks it.

Each source file additionally wraps its body in
`#if UNITY_OPEN_MCP_EXT_INPUTSYSTEM` as a belt-and-suspenders guard.

## Tool group

All sixteen tools belong to the `input-system` group. Hidden from
`ListTools` until the session activates the group via
`unity_open_mcp_manage_tools`.

Asset authoring mutations run the full gate with `paths_hint` scoped to the
`.inputactions` file. PlayMode operations are gate-free because they change
runtime state or bounded trace files under `Library`, not project assets.

## PlayMode automation

- `input_send` queues scalar/vector values on standard control paths and can
  schedule an automatic release.
- `sequence_play` schedules up to 256 events over 300 seconds; cancel or inspect
  them with `sequence_cancel` / `runtime_status`.
- `record_start` / `record_stop` persist `.inputtrace` files under
  `Library/UnityOpenMCP/InputRecordings`; an active trace auto-stops on PlayMode
  exit.
- `replay` supports timestamp, frame-marker, and immediate modes, with temporary
  playback devices by default. `replay_stop` releases those devices.
