import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call, BridgeError } from "../bridge.js";
import { register, json } from "./helpers.js";

const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));

export function registerTests(server: McpServer) {
  register(
    server,
    "unity_run_tests",
    "Run Unity Test Framework tests (EditMode or PlayMode). Blocks until the run finishes; returns pass/fail/skip counts and failure details only.",
    {
      mode: z.enum(["EditMode", "PlayMode"]).optional(),
      filter: z.string().optional().describe("test name to filter to"),
      timeout: z.number().optional().describe("ms (default 180000)"),
    },
    async (a) => {
      const timeout = (a.timeout as number) ?? 180000;
      const runId = Math.random().toString(16).slice(2, 10);
      // The trigger response can die with the PlayMode domain reload — ignore it.
      try {
        await call("run_tests", { mode: a.mode ?? "EditMode", filter: a.filter, run_id: runId }, { timeoutMs: 15000 });
      } catch { /* domain reload dropped the response; the run still started */ }
      const deadline = Date.now() + timeout;
      for (;;) {
        await sleep(1000);
        const res = (await call("test_result", { run_id: runId }, { idempotent: true })) as { done: boolean };
        if (res.done) return json(res);
        if (Date.now() > deadline) throw new BridgeError("timeout", `test run ${runId} did not finish in ${timeout}ms`);
      }
    }
  );
}
