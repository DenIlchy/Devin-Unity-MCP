# Devin Unity MCP

A small MCP (Model Context Protocol) bridge that lets the
[Devin CLI](https://devin.ai) work directly inside an open Unity Editor:
read the scene, change properties, run C# snippets, compile, run tests,
enter play mode and take screenshots.

> **Personal project.** I built this for my own Unity workflow with Devin.
> It is shared as-is: no support, no stability guarantees, and the API may
> change at any time. It is developed and tested on **Windows** with
> **Unity 6000.3**; other platforms and versions may work but are untested.

## What it does

The package has two parts:

1. **Editor bridge (C#, inside Unity).** An Editor-only UPM package
   (`Packages/com.devin.unity-mcp`) that starts a local HTTP server on
   `127.0.0.1` when the Editor opens. It survives script recompiles and
   play-mode domain reloads, and writes its port and a random per-session
   token to `Library/DevinMCP/bridge.json`.
2. **MCP server (Node.js, stdio).** A bundled server
   (`Packages/com.devin.unity-mcp/Server~/dist/index.js`) that Devin launches.
   It finds the bridge through `bridge.json` and exposes the tools below.

### Tools

| Tool | Purpose |
| --- | --- |
| `unity_state` | One-call snapshot: compiling/playing, active scene, selection, console and compile error counts, connected clients, throttling warning. |
| `unity_refresh` | Import assets, wait for compile + domain reload, return only compiler errors/warnings. |
| `unity_console` | Read the console with a cursor, so only new entries are returned (the cursor survives recompiles). |
| `unity_execute` | Compile and run a C# snippet in the Editor (escape hatch for anything else). Compiles off the main thread so the Editor doesn't freeze. |
| `unity_hierarchy` | Compact scene tree (`name#instanceId [Components]`), including Prefab Mode and DontDestroyOnLoad. |
| `unity_inspect` | Dump serialized properties of a GameObject, component or asset. |
| `unity_set` | Set serialized properties (with Undo), add/remove components. |
| `unity_screenshot` | PNG from a camera, the Scene view, or the Game view (`gameview`, play mode, includes overlay UI). |
| `unity_play` | Enter/exit/pause/resume/step play mode and wait until the state is reached. |
| `unity_run_tests` | Run EditMode/PlayMode tests and return counts plus failures. |

Targets are addressed by scene path (`Root/Child`), instance id (`#12345`) or
asset path (`Assets/...`).

### In the Editor

**Tools > Devin MCP > Connection Window** (also **Window > Devin MCP**) shows a
setup checklist (Node.js, server bundle, Devin config, bridge, Editor
throttling), bridge start/stop/restart, connected AI clients, a request log and
a self-test button.

## Installation

### Requirements

- Unity **6000.0** or newer (developed on 6000.3)
- **Node.js** on `PATH` (developed with Node 24)
- **Devin CLI**

The Test Framework and Newtonsoft JSON packages are pulled in automatically as
dependencies.

### Option A: use this repository directly

Open this repository as a Unity project. The package is embedded under
`Packages/`, and `.devin/mcp_config.json` already registers the `unity` MCP
server, so starting the Devin CLI in the repository folder is enough.

### Option B: add the package to another project

1. Add the package to your project's `Packages/manifest.json`:

   ```json
   "com.devin.unity-mcp": "https://github.com/DenIlchy/Devin-Unity-MCP.git?path=/Packages/com.devin.unity-mcp"
   ```

2. Open the project in Unity and run
   **Tools > Devin MCP > Write .devin/mcp_config.local.json**.
   This writes the absolute path to the bundled server (Package Manager cache
   paths contain a hash, so a relative path won't work). Add
   `.devin/mcp_config.local.json` to your `.gitignore`, because the path is
   machine-specific.
3. Open **Tools > Devin MCP > Connection Window** and check that every item in
   the checklist is green. Run the self-test.
4. Start the Devin CLI in the project folder. The client should appear under
   "AI clients" in the Connection Window.

### Recommended: disable Editor throttling

By default Unity slows its update loop when the window is not focused, which
makes agent requests slow. Set **Preferences > General > Interaction Mode** to
**No Throttling**, or click **Set No Throttling** in the Connection Window.

## Security

`unity_execute` runs arbitrary C# code inside your Editor. The bridge only
listens on `127.0.0.1` and requires the per-session token, but treat it as
trusted local tooling and only use it on projects and machines you control.

## Development

See [`Packages/com.devin.unity-mcp/README.md`](Packages/com.devin.unity-mcp/README.md)
for internals, and [`AGENTS.md`](AGENTS.md) for build and test commands. In
short:

```sh
cd Packages/com.devin.unity-mcp/Server~
npm ci
npm run typecheck
npm test
npm run build            # dist/index.js is committed; rebuild after src changes
node scripts/smoke.mjs   # end-to-end check against the open Editor
```
