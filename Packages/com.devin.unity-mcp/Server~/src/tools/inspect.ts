import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call } from "../bridge.js";
import { register, json } from "./helpers.js";

export function registerInspect(server: McpServer) {
  register(
    server,
    "unity_inspect",
    "SerializedObject dump of a target (scene path, #instanceId, or asset path): propertyPath, type, value.",
    {
      target: z.string(),
      component: z.string().optional().describe("substring filter on component type name"),
      depth: z.number().optional(),
      max_props: z.number().optional(),
    },
    async (a) =>
      json(
        await call(
          "inspect",
          { target: a.target, component: a.component, depth: a.depth ?? 3, max_props: a.max_props ?? 300 },
          { idempotent: true }
        )
      )
  );
}
