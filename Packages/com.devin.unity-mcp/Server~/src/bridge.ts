import fs from "node:fs";
import path from "node:path";
import http from "node:http";

export interface BridgeInfo {
  port: number;
  token: string;
  pid: number;
  unityVersion: string;
  projectPath: string;
  domainGeneration: number;
}

export interface CommandResult {
  ok: boolean;
  result?: unknown;
  error?: { code: string; message: string };
  gen?: number;
}

export class BridgeError extends Error {
  code: string;
  constructor(code: string, message: string) {
    super(message);
    this.code = code;
  }
}

export class DomainReloadedError extends BridgeError {
  constructor() {
    super("domain_reloaded", "Unity domain reloaded mid-request; the operation may not have run. Retry the call.");
  }
}

export function findProjectRoot(cwd = process.cwd()): string {
  const env = process.env.UNITY_PROJECT_PATH;
  if (env) return path.resolve(cwd, env);
  let dir = cwd;
  for (;;) {
    if (fs.existsSync(path.join(dir, "ProjectSettings", "ProjectVersion.txt"))) return dir;
    const parent = path.dirname(dir);
    if (parent === dir) throw new BridgeError("no_project", "not inside a Unity project and UNITY_PROJECT_PATH unset");
    dir = parent;
  }
}

// process.kill(pid, 0) probing: ESRCH = dead, EPERM = alive but not ours.
// Unknown pid shapes are assumed alive rather than failing closed.
export function isPidAlive(pid: number): boolean {
  if (!pid || typeof pid !== "number") return true;
  try {
    process.kill(pid, 0);
    return true;
  } catch (e) {
    return (e as NodeJS.ErrnoException).code === "EPERM";
  }
}

export function readBridgeInfo(projectRoot: string): BridgeInfo {
  const p = path.join(projectRoot, "Library", "DevinMCP", "bridge.json");
  let raw: string;
  try {
    raw = fs.readFileSync(p, "utf8");
  } catch {
    throw new BridgeError("no_bridge", `no bridge.json at ${p} — is the Unity Editor open with this project?`);
  }
  const info = JSON.parse(raw) as BridgeInfo;
  if (!isPidAlive(info.pid))
    throw new BridgeError("editor_not_running", `Unity Editor (pid ${info.pid}) is not running — open the project in Unity`);
  return info;
}

function post(info: BridgeInfo, tool: string, params: unknown, timeoutMs: number): Promise<CommandResult> {
  return new Promise((resolve, reject) => {
    const body = JSON.stringify({ tool, params });
    const req = http.request(
      {
        hostname: "127.0.0.1",
        port: info.port,
        path: "/command",
        method: "POST",
        headers: {
          "content-type": "application/json",
          "x-devin-token": info.token,
          "content-length": Buffer.byteLength(body),
        },
        timeout: timeoutMs,
      },
      (res) => {
        const chunks: Buffer[] = [];
        res.on("data", (c) => chunks.push(c));
        res.on("end", () => {
          try {
            resolve(JSON.parse(Buffer.concat(chunks).toString("utf8")) as CommandResult);
          } catch {
            reject(new BridgeError("bad_response", "unparseable bridge response"));
          }
        });
      }
    );
    req.on("timeout", () => { req.destroy(new BridgeError("request_timeout", "bridge request timed out")); });
    req.on("error", reject);
    req.end(body);
  });
}

function isConnError(e: unknown): boolean {
  if (e instanceof BridgeError && (e.code === "bad_response" || e.code === "request_timeout")) return true;
  return e instanceof Error && /ECONNREFUSED|ECONNRESET|EPIPE|socket hang up|ETIMEDOUT/i.test(e.message);
}

// Errors worth retrying through (connection drops, domain reloads). Anything
// else is a real failure and must propagate.
export function isTransient(e: unknown): boolean {
  if (isConnError(e)) return true;
  return e instanceof BridgeError && ["conn_dropped", "domain_reloaded", "unreachable"].includes(e.code);
}

const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));

export interface CallOptions {
  timeoutMs?: number;
  idempotent?: boolean;
}

// Sends a command. Idempotent requests retry through connection failures
// (domain reload); non-idempotent ones surface a DomainReloadedError.
export async function call(tool: string, params: unknown, opts: CallOptions = {}): Promise<unknown> {
  const { timeoutMs = 120000, idempotent = false } = opts;
  const root = findProjectRoot();
  const deadline = Date.now() + timeoutMs;
  let lastErr: unknown = null;

  for (;;) {
    const info = readBridgeInfo(root);
    try {
      const res = await post(info, tool, params, Math.min(timeoutMs, Math.max(5000, deadline - Date.now())));
      if (!res.ok) {
        const e = res.error ?? { code: "unknown", message: "unknown error" };
        // A domain reload regenerates the token; if we read bridge.json before
        // the new domain rewrote it, our token is briefly stale — retry.
        if (e.code === "unauthorized" && Date.now() < deadline) {
          lastErr = new BridgeError(e.code, e.message);
          await sleep(250);
          continue;
        }
        throw new BridgeError(e.code, e.message);
      }
      return res.result;
    } catch (e) {
      lastErr = e;
      if (!isConnError(e) || Date.now() >= deadline) break;
      if (!idempotent) {
        // If the bridge comes back with a different generation, the request died with the domain.
        await sleep(400);
        try {
          const info2 = readBridgeInfo(root);
          await healthCheck(info2);
          if (info2.domainGeneration !== info.domainGeneration) throw new DomainReloadedError();
        } catch (e2) {
          if (e2 instanceof DomainReloadedError) throw e2;
          throw new BridgeError("unreachable", `bridge unreachable after connection drop: ${(e as Error).message}`);
        }
        throw new BridgeError("conn_dropped", `connection dropped mid-request: ${(e as Error).message}`);
      }
      await sleep(250);
    }
  }
  if (lastErr instanceof BridgeError) throw lastErr;
  throw new BridgeError("unreachable", `bridge unreachable: ${(lastErr as Error)?.message ?? lastErr}`);
}

export function healthCheck(info: BridgeInfo, timeoutMs = 3000): Promise<void> {
  return new Promise((resolve, reject) => {
    const req = http.get({ hostname: "127.0.0.1", port: info.port, path: "/health", timeout: timeoutMs }, (res) => {
      res.resume();
      res.statusCode === 200 ? resolve() : reject(new BridgeError("unhealthy", `health ${res.statusCode}`));
    });
    req.on("timeout", () => req.destroy(new BridgeError("timeout", "health timeout")));
    req.on("error", reject);
  });
}

export interface UnityState {
  isCompiling: boolean;
  isUpdating: boolean;
  isPlaying: boolean;
  isPaused: boolean;
  isPlayOrWillChange: boolean;
  domainGeneration: number;
  [k: string]: unknown;
}

// Polls state until the editor is idle, domainGeneration has been stable
// ~500ms, and the optional predicate accepts the state.
export async function waitForIdle(
  timeoutMs = 120000,
  until?: (s: UnityState) => boolean
): Promise<UnityState> {
  const deadline = Date.now() + timeoutMs;
  let lastGen = -1;
  let stableSince = 0;
  for (;;) {
    if (Date.now() > deadline) throw new BridgeError("timeout", "timed out waiting for Unity to become idle");
    let st: UnityState;
    try {
      st = (await call("state", {}, { idempotent: true, timeoutMs: Math.min(10000, timeoutMs) })) as UnityState;
    } catch (e) {
      if (isConnError(e) || (e as BridgeError).code === "unreachable") {
        await sleep(300);
        continue;
      }
      throw e;
    }
    const now = Date.now();
    if (st.domainGeneration !== lastGen) {
      lastGen = st.domainGeneration;
      stableSince = now;
    }
    if (!st.isCompiling && !st.isUpdating && now - stableSince >= 500 && (until?.(st) ?? true)) return st;
    await sleep(300);
  }
}
