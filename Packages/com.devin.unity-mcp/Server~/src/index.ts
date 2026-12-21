import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { registerAll } from "./tools/index.js";

// stdout is the MCP channel — logs go to stderr only.
const server = new McpServer({ name: "devin-unity", version: "0.1.0" });
registerAll(server);
await server.connect(new StdioServerTransport());
console.error("[devin-unity-mcp] stdio server connected");
