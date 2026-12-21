import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call, waitForIdle } from "../bridge.js";
import { register, json } from "./helpers.js";

export function registerRefresh(server: McpServer) {
  register(
    server,
    "unity_refresh",
    "Run AssetDatabase.Refresh (optionally forcing script recompile), wait for compile+domain reload to finish, and return ONLY compiler errors/warnings (file:line:col).",
    {
      compile: z.boolean().optional().describe("force RequestScriptCompilation"),
      timeout: z.number().optional().describe("ms to wait for idle (default 120000)"),
    },
    async (a) => {
      const timeout = (a.timeout as number) ?? 120000;
      // A compile-triggered domain reload can kill this response; the refresh
      // itself still ran, so proceed to waitForIdle regardless.
      try {
        await call("refresh", { compile: a.compile ?? false }, { timeoutMs: 30000 });
      } catch { /* dropped by domain reload */ }
      await waitForIdle(timeout);
      return json(await call("compile_result", {}, { idempotent: true }));
    }
  );
}
