---
name: unity
description: Orchestrate the open Unity Editor via the unity_* MCP tools (Devin Unity MCP bridge).
---

# Unity MCP workflow

The `unity_*` tools talk to a localhost bridge inside the running Unity Editor for this project.

Workflow:

1. `unity_state` — get the lay of the land (scene, selection, compiling, errors, connected clients).
2. Act — prefer `unity_execute` for anything multi-step or not covered by a dedicated tool
   (menu items, prefabs, materials, asset ops). Use `unity_hierarchy` / `unity_inspect` /
   `unity_set` for targeted scene reads and edits.
3. After creating or editing scripts on disk, call `unity_refresh` — it imports, compiles,
   waits for the domain reload, and returns only the errors/warnings.
4. Verify with `unity_console` (use `since_cursor`) and `unity_screenshot`.
5. `unity_run_tests` for EditMode/PlayMode test runs; `unity_play` for play-mode round trips.

Notes:
- The Editor must be open with this project (the bridge lives in it).
- `unity_execute` runs arbitrary editor code — keep edits deliberate, use Undo where it matters, and clean up test objects.
- If a call fails with `domain_reloaded` or `unreachable`, retry once after `unity_state` succeeds.
