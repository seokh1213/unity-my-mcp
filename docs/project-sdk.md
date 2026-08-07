# Project-defined MCP SDK

The bridge can discover MCP tools, resources, prompts, and resumable jobs from
Editor C# code in the Unity project. The MCP server merges that runtime catalog
with its built-in catalog. Built-in definitions win if a project repeats a
built-in name or resource URI.

Put SDK declarations in an Editor assembly that references
`com.seokh1213.unity-open-mcp-bridge.Editor`. Code under an `Editor/` folder
uses that assembly automatically when no custom asmdef isolates it.

## Tools

Mark a class with `[BridgeToolType]` and each callable method with
`[BridgeTool]`. Return a JSON string. Public, private, static, and instance
methods are supported; static methods are simplest.

```csharp
using System.ComponentModel;
using UnityOpenMcpBridge;

[BridgeToolType]
public static class GameBalanceMcpTools
{
    [BridgeTool("game_balance_apply",
        Title = "Apply Game Balance",
        IsMutating = true,
        Gate = GateMode.Enforce,
        IdempotentHint = true,
        Lifecycle = LifecyclePolicy.EditorSettle)]
    [Description("Apply a named balance preset to a project asset.")]
    public static string Apply(
        [Description("Preset identifier.")] string preset,
        [Description("Destination asset path.")] string asset_path)
    {
        // Mutate through normal Unity Editor APIs and return JSON.
        return $"{{\"preset\":\"{preset}\",\"assetPath\":\"{asset_path}\"}}";
    }
}
```

The bridge derives JSON Schema from method parameters and `Description`
attributes. Supported parameter types are `string`, `bool`, `int`, `long`
(decimal-string wire form), `float`, `double`, `decimal`, enums, nullable forms,
and `string[]`. C# default values become schema defaults.

Every project-defined mutating tool automatically requires `paths_hint` in its
MCP schema and runs through the same checkpoint, validation, delta, rollback,
fair-queue, timeout, and lifecycle path as built-in mutations. `paths_hint`,
`gate`, and `timeout_ms` are transport fields; do not add them to the C# method.

Omit `Group` to keep a project tool visible. A known built-in group name follows
that group's session visibility. Unknown project group names remain visible.

## Resources

Resources take no arguments and return text. Use a stable absolute URI as the
route; the same URI is exposed to MCP clients.

```csharp
[BridgeResourceType]
public static class GameResources
{
    [BridgeResource(
        "Quest State",
        "game://quests/state",
        MimeType = "application/json",
        Description = "Current quest-authoring state.")]
    public static string QuestState()
    {
        return "{\"activeQuest\":\"tutorial\"}";
    }
}
```

## Prompts

Prompts turn project conventions into discoverable MCP prompt templates.
Parameters are exposed as prompt arguments; the method result becomes one text
message.

```csharp
[BridgePromptType]
public static class GamePrompts
{
    [BridgePrompt(
        "review-game-scene",
        Title = "Review Game Scene",
        Description = "Review a scene against this project's rules.")]
    public static string Review(string scene, string focus = "gameplay")
    {
        return $"Review {scene}. Focus on {focus} and follow Docs/CodeConventions.md.";
    }
}
```

Set `Role = "assistant"` only when the produced message is intentionally an
assistant message; the default is `user`.

## Durable jobs

Use jobs for work that should be split across Editor updates or survive a
domain reload. Starting a job writes its state under
`Library/UnityOpenMcp/Jobs/`. Register a static step handler; it receives the
persisted payload, state, and progress whenever the job is ready to advance.

```csharp
[BridgeJobHandler("game.generate-lods")]
public static BridgeJobStepResult GenerateLods(BridgeJobContext context)
{
    // Process one bounded unit. Persist a cursor in stateJson when more remains.
    if (context.Progress < 0.9f)
        return BridgeJobStepResult.Continue(
            context.Progress + 0.1f,
            stateJson: "{\"nextIndex\":1}",
            message: "Generated another LOD",
            delaySeconds: 0.1);

    return BridgeJobStepResult.Complete(
        "{\"assetPath\":\"Assets/Generated/Lods.asset\"}",
        "LOD generation complete");
}

// Usually called by a project-defined BridgeTool method.
string jobId = BridgeJobs.Enqueue(
    "game.generate-lods",
    payloadJson: "{\"source\":\"Assets/Models/Ship.fbx\"}",
    title: "Generate Ship LODs");
```

Handlers must be static, accept exactly one `BridgeJobContext`, and return
`BridgeJobStepResult`. Keep each step bounded because it runs on the Unity main
thread. `Continue` persists state and schedules another step; `Complete` and
`Fail` are terminal. Unhandled exceptions mark the job failed.

The bridge exposes these live tools automatically:

- `unity_open_mcp_job_get`
- `unity_open_mcp_job_list`
- `unity_open_mcp_job_cancel`

Job files stay in `Library/` and should not be committed. Cancellation takes
effect between steps; an already-running main-thread step cannot be interrupted.

## Reload and collision behavior

Catalogs are rescanned after Unity recompiles the project. Test assemblies that
reference NUnit are excluded from production scans. Duplicate project names use
first-registration wins and log a warning; built-in MCP definitions still win
when the server merges the final catalog.
