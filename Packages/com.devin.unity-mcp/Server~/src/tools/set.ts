import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call } from "../bridge.js";
import { register, json } from "./helpers.js";

export function registerSet(server: McpServer) {
  register(
    server,
    "unity_set",
    "Set serialized properties on a target via SerializedObject (with Undo; marks scene dirty). Or add/remove a component with add_component / remove_component (type name).",
    {
      target: z.string(),
      component: z.string().optional(),
      values: z.record(z.unknown()).optional().describe("{propertyPath: value}"),
      add_component: z.string().optional(),
      remove_component: z.string().optional(),
    },
    async (a) =>
      json(
        await call(
          "set",
          {
            target: a.target,
            component: a.component,
            values: a.values,
            add_component: a.add_component,
            remove_component: a.remove_component,
          },
          {}
        )
      )
  );
}
