import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call } from "../bridge.js";
import { register, json } from "./helpers.js";

export function registerExecute(server: McpServer) {
  register(
    server,
    "unity_execute",
    "Compile and run a C# snippet inside the Unity Editor (body of `static object Run()`; it may contain `return expr;`). Runs on the main thread, can touch any loaded assembly. General escape hatch for multi-step operations. Returns the result (JSON), logs emitted, and any exception.",
    {
      code: z.string(),
      usings: z.array(z.string()).optional(),
      timeout: z.number().optional().describe("compile+run timeout ms (default 30000)"),
    },
    async (a) =>
      json(await call("execute", { code: a.code, usings: a.usings, timeout: a.timeout ?? 30000 }, {}))
  );
}
