import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { ZodRawShape } from "zod";

export function text(s: string) {
  return { content: [{ type: "text" as const, text: s }] };
}

export function json(v: unknown) {
  return text(typeof v === "string" ? v : JSON.stringify(v, null, 2));
}

export function toolErr(e: unknown) {
  const msg = e instanceof Error ? `[${(e as { code?: string }).code ?? "error"}] ${e.message}` : String(e);
  return { content: [{ type: "text" as const, text: msg }], isError: true };
}

// eslint-disable-next-line @typescript-eslint/no-explicit-any
type Handler = (args: Record<string, unknown>) => Promise<any>;

export function register(server: McpServer, name: string, description: string, schema: ZodRawShape, handler: Handler) {
  server.registerTool(
    name,
    { description, inputSchema: schema },
    async (args) => {
      try {
        return await handler(args as Record<string, unknown>);
      } catch (e) {
        return toolErr(e);
      }
    }
  );
}
