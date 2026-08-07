# MCP client configuration

Connect an MCP client to one Unity project: find your client, copy the snippet,
set your project path, save the file, restart the client.

## Do this

1. Find your client in the [table](#where-to-put-it) and note the config file path.
2. Copy the matching snippet from [Copy these](#copy-these).
3. Replace `/absolute/path/to/project` with the absolute Unity project root
   (the folder that contains `Assets/`, `Packages/`, and `ProjectSettings/`).
4. Write that content to the file. If the file already has other MCP servers,
   add only the `unity-open-mcp` entry — do not wipe siblings.
5. Restart the MCP client so it reloads the config.

Pin the same server version as your bridge/verify packages (`0.8.4` below).
See [Versioning](../versioning.md) when upgrading. The first `npx` launch can
take 10–60 seconds while the package downloads; later launches are fast.

```json
{
  "command": "npx",
  "args": ["-y", "@seokh1213/unity-open-mcp@0.9.0"],
  "env": {
    "UNITY_PROJECT_PATH": "/absolute/path/to/project"
  }
}
```

The bridge window's **Configure AI client** panel searches the Unity project and
up to four parent folders, so a layout like this reports **Configured: yes** and
names the file it found under **Found in**.

## Copy these

### `mcpServers` (Cursor and most clients)

Use for Cursor, Claude Desktop, Cline, Gemini CLI, GitHub Copilot CLI, Kilo
Code, Rider, Unity AI, ZooCode, and Antigravity:

```json
{
  "mcpServers": {
    "unity-open-mcp": {
      "command": "npx",
      "args": ["-y", "@seokh1213/unity-open-mcp@0.9.0"],
      "env": {
        "UNITY_PROJECT_PATH": "/absolute/path/to/project"
      }
    }
  }
}
```

### VS Code and Visual Studio Copilot

```json
{
  "servers": {
    "unity-open-mcp": {
      "type": "stdio",
      "command": "npx",
      "args": ["-y", "@seokh1213/unity-open-mcp@0.9.0"],
      "env": { "UNITY_PROJECT_PATH": "/absolute/path/to/project" }
    }
  }
}
```

### OpenCode

```json
{
  "$schema": "https://opencode.ai/config.json",
  "mcp": {
    "unity-open-mcp": {
      "type": "local",
      "command": ["npx", "-y", "@seokh1213/unity-open-mcp@0.9.0"],
      "enabled": true,
      "environment": { "UNITY_PROJECT_PATH": "/absolute/path/to/project" }
    }
  }
}
```

### ZCode

```json
{
  "mcp": {
    "servers": {
      "unity-open-mcp": {
        "type": "stdio",
        "command": "npx",
        "args": ["-y", "@seokh1213/unity-open-mcp@0.9.0"],
        "env": { "UNITY_PROJECT_PATH": "/absolute/path/to/project" }
      }
    }
  }
}
```

### Codex

```toml
[mcp_servers.unity-open-mcp]
enabled = true
command = "npx"
args = ["-y", "@seokh1213/unity-open-mcp@0.9.0"]

[mcp_servers.unity-open-mcp.env]
UNITY_PROJECT_PATH = "/absolute/path/to/project"
```

### Claude Code

```sh
claude mcp add unity-open-mcp \
  --env UNITY_PROJECT_PATH=/absolute/path/to/project \
  -- npx -y @seokh1213/unity-open-mcp@0.9.0
```

If the server is already registered, remove and re-add it when the command,
version pin, or project path must change.

## Optional

| Variable | Required | Purpose |
|---|---|---|
| `UNITY_PROJECT_PATH` | yes | Absolute Unity project root. |
| `UNITY_OPEN_MCP_BRIDGE_PORT` | no | Pin a bridge port instead of path-based discovery. |
| `UNITY_PATH` | no | Explicit Unity executable for batch fallback. |

Startup modal env vars: [Dialog policy](../dialog-policy.md).

## Alternative server commands

For a global install:

```bash
npm install -g @seokh1213/unity-open-mcp
```

Use `"command": "unity-open-mcp"` with no arguments (or the equivalent command
array for OpenCode). Update it explicitly with
`npm update -g unity-open-mcp`.

**Local checkout:** build `mcp-server/` and point at
`node /absolute/path/to/unity-open-mcp/mcp-server/dist/index.js` — see
[Development setup](development-setup.md).

For connection problems after setup, see [Troubleshooting](../troubleshooting.md).
