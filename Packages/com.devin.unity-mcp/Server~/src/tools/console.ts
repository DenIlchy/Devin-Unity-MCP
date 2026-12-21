import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call } from "../bridge.js";
import { register, json } from "./helpers.js";

export function registerConsole(server: McpServer) {
  register(
    server,
    "unity_console",
    "Read the console ring buffer. Pass since_cursor (from a previous call's next_cursor) to get only new entries. types: error|warning|log|exception|assert.",
    {
      since_cursor: z.number().optional(),
      types: z.array(z.enum(["error", "warning", "log", "exception", "assert"])).optional(),
      max: z.number().optional(),
      stacktrace: z.boolean().optional(),
      clear: z.boolean().optional(),
    },
    async (a) =>
      json(
        await call(
          "console",
          {
            since_cursor: a.since_cursor ?? 0,
            types: a.types,
            max: a.max ?? 100,
            stacktrace: a.stacktrace ?? false,
            clear: a.clear ?? false,
          },
          { idempotent: true }
        )
      )
  );
}
