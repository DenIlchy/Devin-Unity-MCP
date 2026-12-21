import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call, waitForIdle } from "../bridge.js";
import { register, json } from "./helpers.js";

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
      } catch { /* play-mode domain reload can kill this response */ }
      if (a.action === "enter" || a.action === "exit") await waitForIdle(timeout);
      const st = await call("state", {}, { idempotent: true });
      return json({ ack, state: { isPlaying: (st as { isPlaying: boolean }).isPlaying, isPaused: (st as { isPaused: boolean }).isPaused } });
    }
  );
}
