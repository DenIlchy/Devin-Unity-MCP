import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { registerState } from "./state.js";
import { registerRefresh } from "./refresh.js";
import { registerConsole } from "./console.js";
import { registerExecute } from "./execute.js";
import { registerHierarchy } from "./hierarchy.js";
import { registerInspect } from "./inspect.js";
import { registerSet } from "./set.js";
import { registerScreenshot } from "./screenshot.js";
import { registerPlay } from "./play.js";
import { registerTests } from "./tests.js";

export function registerAll(server: McpServer) {
  registerState(server);
  registerRefresh(server);
  registerConsole(server);
  registerExecute(server);
  registerHierarchy(server);
  registerInspect(server);
  registerSet(server);
  registerScreenshot(server);
  registerPlay(server);
  registerTests(server);
}
