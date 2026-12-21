import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call } from "../bridge.js";
import { register, json } from "./helpers.js";

export function registerState(server: McpServer) {
  register(
    server,
    "unity_state",
    "One-call snapshot of the Unity Editor: version, compiling/updating, play/pause, active scene + dirty flag, selection, console error/warning counts, last compile summary.",
    {},
    async () => json(await call("state", {}, { idempotent: true }))
  );
}
