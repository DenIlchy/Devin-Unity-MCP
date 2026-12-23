// Keeps an MCP client session alive ~10s so heartbeats register as a connected client.
import { spawn } from "node:child_process";
import path from "node:path";
import readline from "node:readline";

const child = spawn("node", [path.resolve("dist/index.js")], {
  env: { ...process.env, UNITY_PROJECT_PATH: process.env.UNITY_PROJECT_PATH ?? "../../.." },
  stdio: ["pipe", "pipe", "inherit"],
});
const rl = readline.createInterface({ input: child.stdout });
rl.on("line", (l) => {
  try {
    const m = JSON.parse(l);
    if (m.id === 1) {
      child.stdin.write(JSON.stringify({ jsonrpc: "2.0", method: "notifications/initialized" }) + "\n");
      console.log("initialized; holding 10s…");
      setTimeout(() => { child.kill(); process.exit(0); }, 10000);
    }
  } catch {}
});
child.stdin.write(JSON.stringify({
  jsonrpc: "2.0", id: 1, method: "initialize",
  params: { protocolVersion: "2024-11-05", capabilities: {}, clientInfo: { name: "smoke-client", version: "9.9.9" } },
}) + "\n");
