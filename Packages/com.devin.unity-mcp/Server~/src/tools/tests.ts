import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call, isTransient, BridgeError } from "../bridge.js";
import { register, json } from "./helpers.js";

const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));

export interface TestRunStatus {
  done: boolean;
  active?: boolean;
  started?: boolean;
  counts?: { passed: number; failed: number; skipped: number };
  failures?: unknown[];
}

// Polls test_result until the run finishes. Fails fast when the run is not
// active anymore or never started (compile errors, busy Test Runner).
export async function pollTestRun(
  runId: string,
  timeoutMs = 180000,
  startedTimeoutMs = 30000
): Promise<TestRunStatus> {
  const deadline = Date.now() + timeoutMs;
  const startTime = Date.now();
  for (;;) {
    await sleep(1000);
    const res = (await call("test_result", { run_id: runId }, { idempotent: true })) as TestRunStatus;
    if (res.done) return res;
    if (res.active === false)
      throw new BridgeError("not_active", `test run ${runId} is no longer active (another run replaced it or it never started)`);
    if (!res.started && Date.now() - startTime > startedTimeoutMs)
      throw new BridgeError("not_started", "test run did not start within 30s (compile errors, or the Test Runner is busy)");
    if (Date.now() > deadline) throw new BridgeError("timeout", `test run ${runId} did not finish in ${timeoutMs}ms`);
  }
}

export function registerTests(server: McpServer) {
  register(
    server,
    "unity_run_tests",
    "Run Unity Test Framework tests (EditMode or PlayMode). Blocks until the run finishes; returns pass/fail/skip counts and failure details only.",
    {
      mode: z.enum(["EditMode", "PlayMode"]).optional(),
      filter: z.string().optional().describe("exact full test name (Namespace.Class.Method)"),
      group: z.string().optional().describe("regex on test full names/groups (Filter.groupNames)"),
      timeout: z.number().optional().describe("ms (default 180000)"),
    },
    async (a) => {
      const timeout = (a.timeout as number) ?? 180000;
      const runId = Math.random().toString(16).slice(2, 10);
      // The trigger response can die with the PlayMode domain reload.
      try {
        await call("run_tests", { mode: a.mode ?? "EditMode", filter: a.filter, group: a.group, run_id: runId }, { timeoutMs: 15000 });
      } catch (e) { if (!isTransient(e)) throw e; /* domain reload dropped the response; the run still started */ }
      return json(await pollTestRun(runId, timeout));
    }
  );
}
