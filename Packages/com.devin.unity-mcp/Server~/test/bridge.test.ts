import { describe, it, expect, beforeEach, afterEach } from "vitest";
import http from "node:http";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { call, waitForIdle, findProjectRoot, readBridgeInfo, BridgeError, DomainReloadedError } from "../src/bridge.js";

interface Seen { token?: string; tool?: string; params?: unknown }

function makeProject(): string {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "unityproj-"));
  fs.mkdirSync(path.join(root, "ProjectSettings"), { recursive: true });
  fs.mkdirSync(path.join(root, "Library", "DevinMCP"), { recursive: true });
  fs.writeFileSync(path.join(root, "ProjectSettings", "ProjectVersion.txt"), "m_EditorVersion: 6000.3.20f1\n");
  return root;
}

function writeBridge(root: string, info: Record<string, unknown>) {
  fs.writeFileSync(path.join(root, "Library", "DevinMCP", "bridge.json"), JSON.stringify(info));
}

function fakeBridge(handler: (tool: string, params: unknown, seen: Seen) => { ok: boolean; result?: unknown; gen?: number }) {
  const seen: Seen[] = [];
  const server = http.createServer((req, res) => {
    if (req.url === "/health") {
      res.writeHead(200).end("{}");
      return;
    }
    let body = "";
    req.on("data", (c) => (body += c));
    req.on("end", () => {
      const parsed = JSON.parse(body);
      const s: Seen = { token: req.headers["x-devin-token"] as string, tool: parsed.tool, params: parsed.params };
      seen.push(s);
      const out = handler(parsed.tool, parsed.params, s);
      res.writeHead(200, { "content-type": "application/json" }).end(JSON.stringify(out));
    });
  });
  return { server, seen };
}

function listen(server: http.Server): Promise<number> {
  return new Promise((r) => server.listen(0, "127.0.0.1", () => r((server.address() as { port: number }).port)));
}

describe("bridge", () => {
  let root: string;
  let server: http.Server;
  beforeEach(() => {
    root = makeProject();
    process.env.UNITY_PROJECT_PATH = root;
  });
  afterEach(async () => {
    delete process.env.UNITY_PROJECT_PATH;
    await new Promise((r) => server?.close(r));
    fs.rmSync(root, { recursive: true, force: true });
  });

  it("discovers via bridge.json and sends the token header", async () => {
    const f = fakeBridge(() => ({ ok: true, result: { hello: 1 } }));
    server = f.server;
    const port = await listen(server);
    writeBridge(root, { port, token: "tok123", pid: 1, unityVersion: "x", projectPath: root, domainGeneration: 1 });
    expect(findProjectRoot()).toBe(root);
    expect(readBridgeInfo(root).token).toBe("tok123");
    const r = await call("state", {}, { idempotent: true });
    expect(r).toEqual({ hello: 1 });
    expect(f.seen[0].token).toBe("tok123");
    expect(f.seen[0].tool).toBe("state");
  });

  it("walks up to the project root without env", async () => {
    const sub = path.join(root, "a", "b");
    fs.mkdirSync(sub, { recursive: true });
    delete process.env.UNITY_PROJECT_PATH;
    expect(findProjectRoot(sub)).toBe(root);
  });

  it("retries an idempotent call through a dead port (domain reload)", async () => {
    const f = fakeBridge(() => ({ ok: true, result: "recovered" }));
    server = f.server;
    const port = await listen(server);
    writeBridge(root, { port: 1, token: "t", pid: 1, domainGeneration: 1 });
    setTimeout(
      () => writeBridge(root, { port, token: "t", pid: 1, domainGeneration: 2 }),
      400
    );
    const r = await call("state", {}, { idempotent: true, timeoutMs: 8000 });
    expect(r).toBe("recovered");
  });

  it("returns domain_reloaded for non-idempotent call after gen bump", async () => {
    // bridge that hangs forever -> we kill the socket then update gen
    server = http.createServer((req) => { /* never respond */ });
    const port = await listen(server);
    writeBridge(root, { port, token: "t", pid: 1, domainGeneration: 1 });
    server.on("request", (req) => {
      setTimeout(() => req.socket.destroy(), 50);
    });
    // health endpoint needed for the generation check — point at same server after restart is
    // complex; emulate by letting healthCheck succeed on a second server.
    const alive = http.createServer((req, res) => res.writeHead(200).end("{}"));
    const alivePort = await listen(alive);
    setTimeout(() => {
      server.close();
      writeBridge(root, { port: alivePort, token: "t", pid: 1, domainGeneration: 2 });
    }, 200);
    await expect(call("execute", { code: "x" }, { timeoutMs: 8000 })).rejects.toBeInstanceOf(DomainReloadedError);
    alive.close();
  });

  it("waitForIdle waits for gen stability and not-compiling", async () => {
    let n = 0;
    const f = fakeBridge(() => {
      n++;
      return {
        ok: true,
        result: {
          isCompiling: n < 2,
          isUpdating: false,
          domainGeneration: n < 3 ? n : 3,
        },
      };
    });
    server = f.server;
    const port = await listen(server);
    writeBridge(root, { port, token: "t", pid: 1, domainGeneration: 1 });
    const st = await waitForIdle(10000);
    expect(st.isCompiling).toBe(false);
    expect(n).toBeGreaterThanOrEqual(4);
  });

  it("surfaces bridge error objects", async () => {
    const f = fakeBridge(() => ({ ok: false, error: { code: "not_found", message: "no go" } }));
    server = f.server;
    const port = await listen(server);
    writeBridge(root, { port, token: "t", pid: 1, domainGeneration: 1 });
    await expect(call("inspect", { target: "x" }, { idempotent: true })).rejects.toMatchObject({
      code: "not_found",
    });
  });
});
