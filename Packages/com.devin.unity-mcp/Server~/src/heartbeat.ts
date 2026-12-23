import http from "node:http";
import { randomUUID } from "node:crypto";
import { readBridgeInfo, findProjectRoot, BridgeInfo } from "./bridge.js";

import { SERVER_VERSION } from "./version.js";
const INTERVAL_MS = 5000;

export interface HeartbeatPayload {
  clientId: string;
  pid: number;
  clientName?: string;
  clientVersion?: string;
  serverVersion: string;
  bye?: boolean;
}

function postHeartbeat(info: BridgeInfo, payload: HeartbeatPayload, timeoutMs = 2000): Promise<void> {
  return new Promise((resolve) => {
    const body = JSON.stringify(payload);
    const req = http.request(
      {
        hostname: "127.0.0.1",
        port: info.port,
        path: "/heartbeat",
        method: "POST",
        headers: {
          "content-type": "application/json",
          "x-devin-token": info.token,
          "content-length": Buffer.byteLength(body),
        },
        timeout: timeoutMs,
      },
      (res) => { res.resume(); resolve(); }
    );
    req.on("timeout", () => { req.destroy(); resolve(); });
    req.on("error", () => resolve()); // all failures are silent
    req.end(body);
  });
}

export async function sendHeartbeat(payload: HeartbeatPayload, timeoutMs = 2000): Promise<void> {
  try {
    const info = readBridgeInfo(findProjectRoot());
    await postHeartbeat(info, payload, timeoutMs);
  } catch { /* silent */ }
}

// Returns the payload template + a handle; call stop() to halt the interval.
export function startHeartbeat(getClientVersion: () => { name?: string; version?: string } | undefined) {
  const clientId = randomUUID();
  const build = (bye = false): HeartbeatPayload => {
    const cv = getClientVersion() ?? {};
    return {
      clientId,
      pid: process.pid,
      clientName: cv.name,
      clientVersion: cv.version,
      serverVersion: SERVER_VERSION,
      ...(bye ? { bye: true } : {}),
    };
  };
  void sendHeartbeat(build());
  const timer = setInterval(() => void sendHeartbeat(build()), INTERVAL_MS);
  timer.unref();
  return {
    clientId,
    stop: () => clearInterval(timer),
    bye: () => sendHeartbeat(build(true), 500),
  };
}
