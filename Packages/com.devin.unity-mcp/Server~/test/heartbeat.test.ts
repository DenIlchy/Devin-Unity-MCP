import { describe, it, expect, beforeEach, afterEach } from "vitest";
import http from "node:http";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { sendHeartbeat, startHeartbeat } from "../src/heartbeat.js";

function makeProject(): string {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "unityproj-"));
  fs.mkdirSync(path.join(root, "ProjectSettings"), { recursive: true });
  fs.mkdirSync(path.join(root, "Library", "DevinMCP"), { recursive: true });
  fs.writeFileSync(path.join(root, "ProjectSettings", "ProjectVersion.txt"), "x\n");
  return root;
}

function writeBridge(root: string, port: number, token = "tok") {
  fs.writeFileSync(
    path.join(root, "Library", "DevinMCP", "bridge.json"),
    JSON.stringify({ port, token, pid: process.pid, domainGeneration: 1 })
  );
}

function listen(server: http.Server): Promise<number> {
  return new Promise((r) => server.listen(0, "127.0.0.1", () => r((server.address() as { port: number }).port)));
}

describe("heartbeat", () => {
  let root: string;
  let server: http.Server;
  const beats: { headers: http.IncomingHttpHeaders; body: Record<string, unknown> }[] = [];

  beforeEach(() => {
    root = makeProject();
    process.env.UNITY_PROJECT_PATH = root;
    beats.length = 0;
  });
  afterEach(async () => {
    delete process.env.UNITY_PROJECT_PATH;
    await new Promise((r) => server?.close(r));
    fs.rmSync(root, { recursive: true, force: true });
  });

  function fakeBridge() {
    server = http.createServer((req, res) => {
      let body = "";
      req.on("data", (c) => (body += c));
      req.on("end", () => {
        beats.push({ headers: req.headers, body: JSON.parse(body) });
        res.writeHead(200).end("{}");
      });
    });
  }

  it("posts payload with the token header", async () => {
    fakeBridge();
    const port = await listen(server);
    writeBridge(root, port);
    await sendHeartbeat({ clientId: "c1", pid: 42, clientName: "devin", clientVersion: "1.0", serverVersion: "0.1.0" });
    expect(beats).toHaveLength(1);
    expect(beats[0].headers["x-devin-token"]).toBe("tok");
    expect(beats[0].body).toMatchObject({ clientId: "c1", pid: 42, clientName: "devin", clientVersion: "1.0", serverVersion: "0.1.0" });
  });

  it("sends bye on shutdown", async () => {
    fakeBridge();
    const port = await listen(server);
    writeBridge(root, port);
    const h = startHeartbeat(() => ({ name: "devin", version: "2.0" }));
    h.stop();
    await h.bye();
    const bye = beats.find((b) => b.body.bye === true);
    expect(bye).toBeTruthy();
    expect(bye!.body.clientId).toBe(h.clientId);
  });

  it("is silent when the bridge is down", async () => {
    writeBridge(root, 1); // dead port
    await expect(sendHeartbeat({ clientId: "x", pid: 1, serverVersion: "0" })).resolves.toBeUndefined();
    fs.rmSync(path.join(root, "Library", "DevinMCP", "bridge.json"), { force: true });
    await expect(sendHeartbeat({ clientId: "x", pid: 1, serverVersion: "0" })).resolves.toBeUndefined();
  });
});
