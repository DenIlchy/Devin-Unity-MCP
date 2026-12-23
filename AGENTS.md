# AGENTS.md

Unity 6000.3.20f1 URP project with the `com.devin.unity-mcp` embedded package
(Editor HTTP bridge + stdio MCP server under `Packages/com.devin.unity-mcp/Server~`).

## Caveat

The user's Unity Editor is usually open on this project. Do **not** launch
Unity batchmode (the project is locked) and do not kill the Editor. Script
changes are imported on Editor focus; once the MCP bridge is loaded, use the
`unity_refresh` tool to force import + compile and read errors.

## Commands

```sh
cd Packages/com.devin.unity-mcp/Server~
npm ci            # install
npm run typecheck # tsc --noEmit
npm test          # vitest (fake bridge, no Unity needed)
npm run build     # scripts/build.mjs -> dist/index.js (COMMITTED — rebuild after every src change; safe from any shell, injects version from package.json)
node scripts/smoke.mjs   # end-to-end smoke against the open Editor
```

EditMode tests run via the `unity_run_tests` MCP tool (EditMode only while the
user's Editor is interactive).

## Layout

- `Packages/com.devin.unity-mcp/Editor/` — bridge + handlers (namespace `Devin.UnityMcp`)
- `Packages/com.devin.unity-mcp/Server~/` — TypeScript MCP server; `dist/` is committed
- `.devin/mcp_config.json` — registers the `unity` MCP server for Devin CLI
