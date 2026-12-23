import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { registerAll } from "./tools/index.js";
import { startHeartbeat } from "./heartbeat.js";
import { SERVER_VERSION } from "./version.js";

// stdout is the MCP channel — logs go to stderr only.
const server = new McpServer({ name: "devin-unity", version: SERVER_VERSION });
registerAll(server);

let hb: ReturnType<typeof startHeartbeat> | null = null;
server.server.oninitialized = () => {
  hb = startHeartbeat(() => server.server.getClientVersion());
};

async function shutdown(code: number) {
  try {
    if (hb) await hb.bye();
  } finally {
    process.exit(code);
  }
}
process.stdin.on("end", () => void shutdown(0));
process.on("SIGINT", () => void shutdown(130));
process.on("SIGTERM", () => void shutdown(143));

await server.connect(new StdioServerTransport());
console.error("[devin-unity-mcp] stdio server connected");
