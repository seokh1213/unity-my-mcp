# MCP Resources

Resources are registered in `mcp-server/src/resources/index.ts` and resolved by `mcp-server/src/resource-router.ts`.

## Resource URI catalog

| URI | Name | Purpose |
|---|---|---|
| `unity-open-mcp://health/summary` | Health summary | Cached verify health summary from last scan/gate validation. |
| `unity-open-mcp://health/baseline` | Health baseline | Baseline summary from baseline file on disk. |
| `unity-open-mcp://bridge/status` | Bridge status | Cached snapshot of latest successful bridge ping state. |
| `unity-open-mcp://tool-groups` | Tool groups | Static tool-group catalog (ids, descriptions, default-enabled flags). |
| `unity-open-mcp://diagnostics/doctor` | Doctor report | Disk-first install, version, package-id, and cached bridge diagnostics. |
| `unity-open-mcp://recipes` | Workflow recipes | Built-in MCP prompt definitions and argument contracts. |
| `unity-open-mcp://project/packages` | Project packages | Unity version, manifest dependencies, and private bridge/verify specs. |
| `unity-open-mcp://outputs/recent` | Recent outputs | Metadata for recent file-backed large results. |
| `unity-open-mcp://editor/selection` | Editor selection | Live active object and bounded multi-selection snapshot. |
| `unity-open-mcp://scene/hierarchy` | Scene hierarchy | Live flat hierarchy across loaded scenes (500 nodes, depth 8). |
| `unity-open-mcp://jobs/recent` | Recent jobs | Twenty most recent durable Editor jobs. |

## Payload behavior

### `unity-open-mcp://health/summary`

- Routed via live client resource read.
- Returns JSON summary payload when data exists.
- If no data is available yet, returns a `no_data` style payload with next-step guidance.

### `unity-open-mcp://health/baseline`

- Reads baseline file from `CI/unity-open-mcp-baseline.json` under project root.
- On success (`status: "ok"`), includes:
  - `asOf`
  - `baselinePath`
  - `schemaVersion`
  - `platformProfile`
  - `summary` (`error`, `warn`, `info`)
- If missing/unreadable (`status: "no_baseline"`), includes next-step guidance to run baseline creation tool.

### `unity-open-mcp://bridge/status`

- Uses ping cache snapshot.
- On success (`status: "ok"`), includes:
  - `asOf`
  - `connected`
  - `projectPath`
  - `bridgePort`
  - `compiling`
  - `isPlaying`
- When no cached ping exists, returns:
  - `status: "no_data"`
  - `connected: false`

### `unity-open-mcp://tool-groups`

- Static catalog (no bridge round-trip).
- Returns:
  - `groups[]` — id, description, defaultEnabled, domainDefine, unityPackage per group.
  - `defaultEnabledGroups` — group ids whose catalog entries are default-on:
    `core` and `gate-and-verify`.
  - `usageHint` — points at `manage_tools` for activation and `capabilities` for the per-tool roster.
- For compiled-state availability and tool rosters, call `unity_open_mcp_capabilities`; for session activation state, call `unity_open_mcp_manage_tools(action="list_groups")`.

### Local project resources

- `diagnostics/doctor` runs the same non-mutating disk checks as
  `unity_open_mcp_doctor`. It can return useful package/version failures while
  the bridge is offline.
- `recipes` lists the built-in safe-change, diagnosis, Shader/VFX, and gameplay
  input prompts. Render one with MCP `prompts/get`.
- `project/packages` reads `Packages/manifest.json` and
  `ProjectSettings/ProjectVersion.txt`; it calls out the private bridge and
  verify specs separately.
- `outputs/recent` lists up to 20 metadata records. It never embeds captured
  content; use `unity_open_mcp_output_read` for bounded chunks.

### Live Editor resources

These routes are registered by the Unity bridge and appear dynamically when
the bridge is connected:

- `editor/selection` emits the active object, selected objects, asset paths,
  hierarchy paths, and lossless string instance IDs; selection is capped at
  100 entries.
- `scene/hierarchy` emits a flat parent-linked node list over loaded scenes,
  including bounded component-type names. It caps traversal at 500 nodes,
  depth 8, and 16 component types per object, with `truncated` for the tree and
  `componentsTruncated` per node when more component entries were omitted.
- `jobs/recent` exposes durable job status/progress without a separate tool
  call. Use `unity_open_mcp_job_get` for a complete individual record.

## Unknown URI behavior

Unknown resource URIs return a JSON payload with:
- `status: "no_data"`
- `error: "Unknown resource URI: ..."`

## Source-of-truth files

- `mcp-server/src/resources/index.ts`
- `mcp-server/src/resource-router.ts`
- `mcp-server/src/ping-cache.ts`
- `packages/bridge/Editor/TypedResources/`

## Related docs

- [Tool groups](tool-groups.md)
- [Bridge HTTP API](bridge-http.md)
- [API index](../api.md)
