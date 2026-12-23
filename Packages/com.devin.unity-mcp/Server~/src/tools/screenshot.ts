import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { call } from "../bridge.js";
import { register } from "./helpers.js";

export function registerScreenshot(server: McpServer) {
  register(
    server,
    "unity_screenshot",
    "Render a camera to a PNG. source: game (main camera render) | scene | camera:<name> | gameview (play mode only; captures the Game view incl. overlay UI). Returns an image.",
    {
      source: z.string().optional(),
      max_res: z.number().optional(),
    },
    async (a) => {
      const r = (await call(
        "screenshot",
        { source: a.source ?? "game", max_res: a.max_res ?? 512 },
        { idempotent: true, timeoutMs: 15000 }
      )) as { png_base64: string; width: number; height: number; camera: string };
      return {
        content: [
          { type: "text" as const, text: `${r.width}x${r.height} via ${r.camera}` },
          { type: "image" as const, data: r.png_base64, mimeType: "image/png" },
        ],
      };
    }
  );
}
