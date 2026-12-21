import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call } from "../bridge.js";
import { register, json } from "./helpers.js";

export function registerHierarchy(server: McpServer) {
  register(
    server,
    "unity_hierarchy",
    "Compact scene hierarchy listing: `name#instanceId [Components] (inactive)` indented by depth.",
    {
      root: z.string().optional().describe("scene path or #instanceId"),
      depth: z.number().optional(),
      max_nodes: z.number().optional(),
      include_components: z.boolean().optional(),
    },
    async (a) =>
      json(
        await call(
          "hierarchy",
          {
            root: a.root,
            depth: a.depth ?? 2,
            max_nodes: a.max_nodes ?? 200,
            include_components: a.include_components ?? true,
          },
          { idempotent: true }
        )
      )
  );
}
