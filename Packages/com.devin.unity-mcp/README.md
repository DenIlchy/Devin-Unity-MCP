# Devin Unity MCP

A lean MCP (Model Context Protocol) bridge for the Unity Editor: an Editor-only
UPM package that runs an `HttpListener` on `127.0.0.1` inside the Editor, plus a
bundled TypeScript stdio MCP server (`Server~/`) exposing ~10 agent-optimized
tools.

## Install (other projects)

Add to `Packages/manifest.json`:

```json
"com.devin.unity-mcp": "https://github.com/DenIlchy/Devin-Unity-MCP.git?path=/Packages/com.devin.unity-mcp"
```

Then in the Editor run **Tools > Devin MCP > Write .devin/mcp_config.local.json**
(writes the absolute path to `Server~/dist/index.js`, needed because
PackageCache paths include a hash). Open **Tools > Devin MCP > Connection Window** for a live status view:
setup checklist, bridge controls (start/stop/restart, auto-start toggle),
connected AI clients (fed by a `POST /heartbeat` endpoint), and a self-test.

## How it works

- The bridge writes `Library/DevinMCP/bridge.json` (`port`, per-session `token`,
  `pid`, `domainGeneration`). The Node server discovers the project via
  `UNITY_PROJECT_PATH` or by walking up to `ProjectSettings/ProjectVersion.txt`.
- `POST /command {tool, params}` with header `X-Devin-Token`; `GET /health` needs none.
- Requests are dispatched on the main thread via `EditorApplication.update`.
- After script edits, `unity_refresh` triggers import+compile; compiler messages
  survive the domain reload via `SessionState`. Test results are written to
  `Library/DevinMCP/tests/<id>.json`.

## Tools

`unity_state` (includes connected `clients`, request `total`/`errors`, and
`editor.throttled`), `unity_refresh`, `unity_console`, `unity_execute`,
`unity_hierarchy`, `unity_inspect`, `unity_set`, `unity_screenshot`,
`unity_play`, `unity_run_tests`. Everything else: `unity_execute` is the escape
hatch (Roslyn-compiled snippet compiled off the main thread, full assembly access).

`unity_set` accepts vector values as arrays or objects (`{"x":1,"y":2,"z":3}`,
colors `{"r":..,"g":..,"b":..}` with alpha defaulting to 1) and enums by name.
Failures per path are reported as `failed: [{path, error}]`; ambiguous targets
(name matching more than one object) fail with a list of `path#instanceId`
candidates — re-target with `#<instanceId>`.

`unity_screenshot` `source`: `game` (main camera render), `scene`,
`camera:<name>`, or `gameview` (play mode only; captures the Game view
including overlay UI).

`unity_run_tests` accepts `mode` (EditMode|PlayMode), `filter` (exact full
test name `Namespace.Class.Method`) and `group` (regex matched via
`Filter.groupNames`).

If a stale `bridge.json` points at a dead Editor, calls fail fast with
`editor_not_running` instead of retrying.

## Server development

```sh
cd Server~
npm ci && npm run typecheck && npm test && npm run build
```

`dist/index.js` is a committed bundle — rebuild it after every src change
(`npm run build` runs `scripts/build.mjs`; the server version is injected from
`package.json`).
`node scripts/smoke.mjs` runs the end-to-end smoke against an open Editor.

## Recommended Editor setting

Preferences > General > **Interaction Mode** = *No Throttling* so requests stay
fast while the Editor is unfocused. `unity_state` reports `editor.throttled`;
the Connection Window checklist flags it and offers a **Set No Throttling**
button.

## Security note

`unity_execute` runs arbitrary code. The bridge binds to `127.0.0.1` only and
requires a random per-session token, but treat it as trusted-local tooling.
