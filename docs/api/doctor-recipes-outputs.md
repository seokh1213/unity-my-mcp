# Doctor, recipes, and file-backed outputs

These operational surfaces reduce setup guesswork, make common workflows
reusable, and keep large Unity responses out of the model context.

## Doctor

Run from MCP:

```json
{ "name": "unity_open_mcp_doctor", "arguments": {} }
```

Or from a terminal:

```bash
npx -y @seokh1213/unity-open-mcp@0.9.0 doctor \
  --project /absolute/path/to/MyGame
```

The doctor checks project layout and writability, supported Unity version,
private bridge/verify package presence and resolved versions, official package
ID conflicts, server/package compatibility, and live bridge state when it can
be reached. It is non-mutating and disk-first, so an offline bridge does not
hide package problems.

Statuses and CLI exit codes are:

| Status | Meaning | Exit |
|---|---|---:|
| `ok` | All required checks pass. | 0 |
| `warning` | Install is usable but bridge/offline or advisory checks need attention. | 1 |
| `error` | At least one required layout, package, or compatibility check failed. | 2 |

Every check has a stable id and pass/warn/fail state. Follow `repairActions[]`
in order, then rerun doctor and `status`.

## Built-in prompts

The server publishes four MCP prompts:

- `unity-safe-change`
- `unity-diagnose-project`
- `unity-build-shader-vfx`
- `unity-test-gameplay-input`

They render concrete tool sequences with gate, lifecycle, read-back, and visual
verification rules. Their definitions are also readable at
`unity-open-mcp://recipes`. Project-defined prompts discovered from the bridge
remain available; a built-in name wins if a project declares the same name.

## File-backed outputs

Use this path for large read-only scene, profiler, console, graph, query, or
screenshot results:

1. Call `unity_open_mcp_output_capture` with an allow-listed `tool`, its
   `arguments`, and an optional `label`.
2. Keep the returned UUID. The full MCP result is stored beneath
   `Library/SeokhUnityOpenMCP/Outputs`, not returned inline.
3. Call `unity_open_mcp_output_read` with `offset_chars` and `max_chars` to read
   only relevant chunks. Continue with `nextOffsetChars` until it is `null`.
4. Use `unity_open_mcp_output_list`, or read
   `unity-open-mcp://outputs/recent`, to rediscover recent UUIDs.
5. Call `unity_open_mcp_output_delete` with `confirm: true` when the artifact is
   no longer useful.

The capture allow-list contains only read-only tools. Each result is capped at
16 MiB, reads at 131,072 characters per call, list results at 100 records, and
labels at 120 characters. Output IDs are generated UUIDs and cannot address
files outside the private Library directory.
