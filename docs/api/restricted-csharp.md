# Restricted C# snapshot queries

`unity_open_mcp_csharp_query` compiles one read-only C# expression with Roslyn.
It is intended for ad-hoc inspection that is more flexible than a fixed typed
tool but does not need the mutation power of `unity_open_mcp_execute_csharp`.

The expression can only see immutable snapshot DTOs returned by `Q`:

| Source | Shape | Example |
| --- | --- | --- |
| `Q.SceneObjects(nameContains, maxResults)` | name, hierarchy/scene path, object ID, active state, tag, layer, component type names | `Q.SceneObjects("Player", 50)` |
| `Q.Components(typeContains, maxResults)` | component type, owner name/path, scene path, object ID, optional enabled state | `Q.Components("Light", 100)` |
| `Q.Assets(filter, maxResults)` | GUID, asset path, name, main asset type | `Q.Assets("t:Material", 100)` |
| `Q.Selection(maxResults)` | selected object name/type/ID plus asset or hierarchy path | `Q.Selection()` |
| `Q.EditorState()` | play/pause/compile state, Unity version, active/open scene paths | `Q.EditorState()` |

Pure LINQ, string, and basic numeric calls are allow-listed. For example:

```csharp
Q.SceneObjects(null, 200)
    .Where(x => x.ActiveInHierarchy && x.ComponentTypes.Contains("UnityEngine.Light"))
    .Select(x => x.Path)
    .OrderBy(x => x)
    .ToArray()
```

The policy refuses statement separators and blocks, assignment and increment,
loops, object construction, direct `UnityEngine`/`UnityEditor`/`System` roots,
reflection, file and process access, threading/tasks, and any method outside the
allow-list. Explicit generic method arguments are refused; use LINQ type
inference. Snapshot source calls are limited to four, cannot appear inside a
lambda, return at most 1,000 rows each, and share a 2,000-row budget. Serialized
output is capped by `max_depth` and `max_items`.

This is a constrained convenience boundary inside the Unity Editor process,
not an OS sandbox for hostile code. The lexical policy and snapshot-only API
are defense in depth for trusted local agents. Use typed tools for routine
inspection and `execute_csharp` with a scoped gate only when a mutation or an
unrepresented Unity API is genuinely required.
