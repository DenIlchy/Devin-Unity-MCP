import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call, waitForIdle, isTransient, UnityState } from "../bridge.js";
import { register, json } from "./helpers.js";

export interface RefreshAck {
  accepted?: boolean;
  seq?: number;
  expectCompile?: boolean;
  forced?: boolean;
}

const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));

function compileSeqs(st: UnityState): { startedSeq: number; finishedSeq: number } {
  const lc = (st.lastCompile ?? {}) as { startedSeq?: number; finishedSeq?: number };
  return { startedSeq: lc.startedSeq ?? 0, finishedSeq: lc.finishedSeq ?? 0 };
}

// Waits out the compile + domain reload triggered by a refresh, using the
// ack's seq/expectCompile/forced to decide what finishedSeq must pass.
export async function waitForRefresh(ack: RefreshAck | null, timeoutMs: number): Promise<void> {
  if (!ack || ack.seq === undefined) {
    // Refresh response was lost (conn drop / domain reload): just wait idle.
    await waitForIdle(timeoutMs);
    return;
  }
  const seq = ack.seq;
  if (ack.expectCompile) {
    await waitForIdle(timeoutMs, (s) => compileSeqs(s).finishedSeq > seq);
    return;
  }
  if (ack.forced) {
    // A forced compile may be a no-op; give it up to 5s to actually start.
    const deadline = Date.now() + 5000;
    let forcedStarted = false;
    while (Date.now() < deadline) {
      try {
        const st = (await call("state", {}, { idempotent: true, timeoutMs: 10000 })) as UnityState;
        if (compileSeqs(st).startedSeq > seq) { forcedStarted = true; break; }
      } catch (e) { if (!isTransient(e)) throw e; }
      await sleep(300);
    }
    await waitForIdle(timeoutMs, (s) => !forcedStarted || compileSeqs(s).finishedSeq > seq);
    return;
  }
  await waitForIdle(timeoutMs);
}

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
      // itself still ran, so proceed to wait regardless.
      let ack: RefreshAck | null = null;
      try {
        ack = (await call("refresh", { compile: a.compile ?? false }, { timeoutMs: 30000 })) as RefreshAck;
      } catch (e) { if (!isTransient(e)) throw e; /* transient: dropped by domain reload */ }
      await waitForRefresh(ack, timeout);
      return json(await call("compile_result", {}, { idempotent: true }));
    }
  );
}
