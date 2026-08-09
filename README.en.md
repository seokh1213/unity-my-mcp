[![Docs](https://img.shields.io/badge/Docs-unity--mcp-4f46e5)](https://github.com/seokh1213/unity-my-mcp/tree/main/docs)
[![](https://img.shields.io/badge/Unity-000000?style=flat&logo=unity&logoColor=blue 'Unity')](https://unity.com/releases/editor/archive)
[![](https://badge.mcpx.dev?status=on 'MCP Enabled')](https://modelcontextprotocol.io/introduction)
[![](https://img.shields.io/badge/Node.js-339933?style=flat&logo=nodedotjs&logoColor=white 'Node.js')](https://nodejs.org/en/download/)
[![](https://img.shields.io/github/stars/seokh1213/unity-my-mcp 'Stars')](https://github.com/seokh1213/unity-my-mcp/stargazers)
[![](https://img.shields.io/github/last-commit/seokh1213/unity-my-mcp 'Last Commit')](https://github.com/seokh1213/unity-my-mcp/commits/main)

| [🇰🇷 한국어](README.md) | **🇺🇸 English** |
|-------------------------|-----------------|

# Seokh Unity Open MCP

## First: where this project comes from

> This project is an extension of
> **[AlexeyPerov/Unity-Open-MCP](https://github.com/AlexeyPerov/Unity-Open-MCP)**.
> Its MCP server, Unity Bridge, Verify package, Hub, and most of the typed-tool
> architecture originate in AlexeyPerov's implementation.

At the current Alexey upstream 0.9.0 baseline, the upstream catalog contains
267 built-in tools and this repository contains 301. Most of the architecture
and tool surface comes from upstream; this repository adds 33 built-in tools
plus project-level extension capabilities.

An MCP server for operating Unity projects with AI agents. It exposes **301
typed tools** across Editor workflows, validation, asset intelligence,
diagnostics, and package-specific domains.

## Additions absent from both Unity's official MCP and upstream

The following are built-in workflows added here that aren't provided in the
same form by either Unity's official MCP or AlexeyPerov/Unity-Open-MCP 0.9.0.
An operation that could be recreated through arbitrary C# execution is not the
same as a dedicated MCP tool with a stable schema.

- **Input System Play Mode automation:** send input, run or cancel sequences,
  record input, list recordings, replay, and stop replay.
- **Advanced Shader Graph editing:** remove or duplicate nodes, patch node
  properties, disconnect ports, save or close graphs, and create subgraphs.
- **Advanced VFX Graph editing:** create, save, and close graphs; add, remove,
  connect, or disconnect contexts; add or remove blocks and patch block
  properties or inputs.
- **Restricted C# snapshot queries:** query immutable Unity-state DTO snapshots
  through a bounded read-only expression surface instead of arbitrary Editor
  C# execution.
- **Project-defined MCP SDK:** register tools, resources, and prompts from
  project C#, plus resumable durable jobs with get/list/cancel lifecycle.
- **Large-output store:** capture allow-listed read-only results to disk, read
  them in bounded chunks, and delete them explicitly.
- **Integrated doctor:** diagnose install paths, package combinations, version
  compatibility, and Bridge state even when Unity is closed.

The 33 additional static tools are 9 Input System runtime tools, 7 advanced
Shader Graph tools, 11 advanced VFX Graph tools, 4 output-store tools,
restricted C# query, and doctor. Dynamically discovered Project SDK tools,
resources, prompts, and jobs aren't included in that count.

## How it differs from Unity's official MCP

For most Unity 6 projects, consider
[Unity's official MCP](https://docs.unity3d.com/Packages/com.unity.ai.assistant@latest)
first. It is easier to set up, maintained by Unity, and is the natural choice
for standard Scene, GameObject, and Console workflows in a running Editor.

This repository is an extended automation stack for requirements beyond that
default path:

| Technical area | Unity official MCP | Seokh Unity Open MCP |
|---|---|---|
| Environment | Unity 6+, centered on a running Editor | Unity 2022.3+, live Editor, headless batch, and offline reads |
| Runtime architecture | Official MCP path integrated into the Unity AI Assistant package | Separate Node stdio MCP server and localhost Unity Bridge |
| Automation surface | General Editor operations such as scenes, GameObjects, components, and console | 301 typed tools including Shader Graph, VFX, Input System, Profiler, packages, and builds |
| Validation | Editor permissions and Undo | `checkpoint → mutate → validate → delta`, regression baselines, and targeted fixes |
| Editor offline | No live project context | Offline asset, hierarchy, and compile-log reads; batch execution for supported tools |
| CI and repetition | Requires separate official automation setup | MCP CLI, headless tests, and verify baselines included |
| Extension model | Official custom MCP tool registration | Project C# tools, resources, prompts, and durable jobs |

Choose the official MCP when you use Unity 6+, mainly work in a running Editor,
need standard project automation, and want the lowest setup and maintenance
cost.

Choose this implementation when you need Unity 2022.3 support, offline or
headless workflows, the same contracts in CI, automatic regression gates,
specialized typed domain tools, or project-defined MCP resources, prompts, and
long-running jobs. If none of those requirements apply, the official MCP is the
simpler choice. Prefer one primary Unity MCP per project to avoid duplicate tool
surfaces.

The implementation is technically based on
[AlexeyPerov/Unity-Open-MCP](https://github.com/AlexeyPerov/Unity-Open-MCP) and
adapts selected transport and serialization reliability patterns observed in
Unity's official MCP to this architecture.

## Key features

- Safe mutations with automatic validation, checkpoints, deltas, regression
  checks, and targeted fixes.
- Structured asset search, inspection, reserialization, and reference analysis.
- Restricted read-only Roslyn queries over bounded Unity snapshot DTOs, plus a
  fully gated C# escape hatch for advanced mutations.
- Live Unity bridge, batch fallback for supported tools, and offline readers.
- Disk-first installation doctor, reusable MCP prompt recipes, richer live
  context resources, and bounded file-backed large results.
- Typed editor and embedded-domain workflows, surfaced through per-session tool
  groups.
- Unity Hub Pro for guided setup and maintainer workflows.

Structured search, inspection, reserialization, and reference / dependency
analysis — including offline readers when Unity is closed.

> **Example:** "Find all Prefabs that reference `PlayerController` and summarize
> inbound dependencies."

### Live bridge, batch fallback, offline reads

Prefer the live Editor; fall back to headless batch for supported tools; read
assets and compile errors from disk when needed.

> **Example:** "Bridge is offline — show me the latest compile errors from the
> Editor log."

### Typed editor + embedded domains

GameObjects, scenes, prefabs, materials, packages, plus package-gated domains
(NavMesh, Input System, Cinemachine, Timeline, Shader Graph, and more).

> **Example:** "Activate `cinemachine` and create a follow camera for the Player."

### Agent senses and diagnostics

Test runner, screenshots, console, profiler / memory snapshots, and event pull
for closed-loop agent workflows.

> **Example:** "Run Play Mode tests for the Combat assembly and capture a
> Game-view screenshot on failure."

### Session tool groups and skills

Default groups stay small; activate domains on demand. Project skills teach
agents the mutate → gate → fix loop.

> **Example:** "Reset tool groups, then activate only `core` and
> `gate-and-verify`."

### CI, baselines, and regression

Scan projects, create verify baselines, and fail automation when new blocking
issues appear — live or via batch/CLI.

> **Example:** "Create a verify baseline for this project, then report any new
> blocking issues since the last baseline."

### Unity Hub Pro

Optional desktop app for project management, AI Setup wizard, and maintainer
actions — not required for the MCP path.

> **Example:** use the Hub **AI** action on a project row (see
> [Unity Hub Pro](docs/unity-hub-pro.md)).

### Safety-gated mutations

Mutations run `checkpoint → mutate → validate → delta`, with regression checks
and targeted fixes — so agents can stop before a “successful” edit leaves the
project broken.

> **User:** Remove that prefab.
> **Agent:** Checking impact for `Enemy`…
> **Gate:** Deleting it would introduce new missing references on `Level1` and
> `SpawnPoint`.
> **Agent:** Unity Open MCP flagged that regression in the gate preview. I am
> **not** removing the prefab without your confirmation — those scenes would
> break. Want me to delete it and then fix the references, or leave it?

More example prompts: [docs/api/mcp-tools.md](docs/api/mcp-tools.md#example-prompts).
Full catalog and contracts: [docs/api/mcp-tools.md](docs/api/mcp-tools.md).

## Quick setup

Requires **Unity 2022.3 LTS or newer**.

1. **Manual:** edit the package and MCP client configuration yourself with
   [Manual setup](docs/setup/manual-setup.md).
2. **Unity Hub Pro:** use the UI flow in
   [Wizard setup](docs/setup/wizard-setup.md).
3. **Local checkout:** build and run the repository with
   [Development setup](docs/setup/development-setup.md).
4. **Experimental — AI agent:** paste this prompt into your AI client. Prefer
   Manual or Wizard when you want a predictable install.

```text
Install Unity Open MCP in this Unity project by following
https://raw.githubusercontent.com/seokh1213/unity-my-mcp/main/docs/setup/agent-setup.md
exactly. Do every agent step yourself; stop and tell me only when a human action is required.
If this monorepo is already open locally, read docs/setup/agent-setup.md from disk instead of fetching.
```

Full procedure: [Agent setup](docs/setup/agent-setup.md).

## Documentation

For users:

- [API index](docs/api.md) — MCP, bridge, resource, routing, and automation contracts.
- [Extensions](docs/extensions.md) — embedded domains, dependencies, and tool-group activation.
- [Project-defined MCP SDK](docs/project-sdk.md) — declare Unity tools, resources, prompts, and durable jobs in Editor C#.
- [Troubleshooting](docs/troubleshooting.md) — connectivity and recovery guidance.
- [Dialog policy](docs/dialog-policy.md) — startup modal handling and automation.
- [Skills](docs/skills.md) — agent playbooks installed into Unity projects.
- [Version compatibility](docs/versioning.md) — version matching and mismatch recovery.

For contributors:

- [Architecture](docs/architecture.md) — repository boundaries and runtime flow.
- [Code conventions](docs/code-conventions.md) — non-obvious C# contracts.

> Would like to see other MCP options? See the [MCP tools for Unity comparison](docs/mcp-tools-comparison.md) — a side-by-side feature matrix of Unity Open MCP and the other MCP tools / AI assistants in the space.

## Unity Hub Pro

Unity Hub Pro is the desktop companion app for Unity Open MCP. It helps you manage projects, run the AI Setup wizard, and handle maintainer workflows from one UI.
[See docs for details.](docs/unity-hub-pro.md)

## Contributing

- Read [CONTRIBUTING.md](CONTRIBUTING.md) before opening an issue or pull
  request.
- [Contributor troubleshooting](docs/troubleshooting-contributors.md) covers
  local test, bridge, and automation failures.
- [Validation Suite](validation-suite/README.md) — app for guided manual validation; ships runnable scenario packs.
- [Maintainer versioning and releases](docs/contributing/versioning.md) — synchronization, tags, and release workflows.
