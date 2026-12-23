import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call, waitForIdle, isTransient, UnityState } from "../bridge.js";
import { register, json } from "./helpers.js";

const predicates: Record<string, ((s: UnityState) => boolean) | undefined> = {
  enter: (s) => s.isPlaying && s.isPlayOrWillChange,
  exit: (s) => !s.isPlaying && !s.isPlayOrWillChange,
  pause: (s) => s.isPaused === true,
  resume: (s) => s.isPaused === false,
  step: undefined,
};

export function registerPlay(server: McpServer) {
  register(
    server,
    "unity_play",
    "Control play mode: enter|exit|pause|resume|step. Waits for the transition (incl. the play-mode domain reload) to complete.",
    {
      action: z.enum(["enter", "exit", "pause", "resume", "step"]),
      timeout: z.number().optional(),
    },
    async (a) => {
      const timeout = (a.timeout as number) ?? 120000;
      let ack: unknown = null;
      try {
        ack = await call("play", { action: a.action }, { timeoutMs: 30000 });
      } catch (e) { if (!isTransient(e)) throw e; /* play-mode domain reload can kill this response */ }
      const ackState = (ack as { state?: string } | null)?.state;
      const predicate = predicates[a.action as string];
      if (predicate && ackState !== "already_playing" && ackState !== "not_playing")
        await waitForIdle(timeout, predicate);
      const st = await call("state", {}, { idempotent: true });
      return json({ ack, state: { isPlaying: (st as { isPlaying: boolean }).isPlaying, isPaused: (st as { isPaused: boolean }).isPaused } });
    }
  );
}
