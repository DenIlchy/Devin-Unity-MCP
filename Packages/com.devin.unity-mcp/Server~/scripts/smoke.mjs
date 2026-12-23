// Drives the MCP server over stdio against the live Editor.
// Usage: node scripts/smoke.mjs   (run from Server~ with UNITY_PROJECT_PATH set or cwd inside the project)
import { spawn } from "node:child_process";
import path from "node:path";
import fs from "node:fs";
import readline from "node:readline";

const serverJs = path.resolve("dist/index.js");
const child = spawn("node", [serverJs], {
  env: { ...process.env, UNITY_PROJECT_PATH: process.env.UNITY_PROJECT_PATH ?? "../../.." },
  stdio: ["pipe", "pipe", "inherit"],
});
child.on("exit", (c) => { if (c) console.error("server exited", c); });

const rl = readline.createInterface({ input: child.stdout });
const pending = new Map();
let nextId = 1;
rl.on("line", (line) => {
  if (!line.trim()) return;
  const msg = JSON.parse(line);
  if (msg.id && pending.has(msg.id)) {
    pending.get(msg.id)(msg);
    pending.delete(msg.id);
  }
});

function rpc(method, params = {}) {
  const id = nextId++;
  return new Promise((resolve, reject) => {
    pending.set(id, resolve);
    child.stdin.write(JSON.stringify({ jsonrpc: "2.0", id, method, params }) + "\n");
    setTimeout(() => { if (pending.has(id)) { pending.delete(id); reject(new Error("rpc timeout " + method)); } }, 240000);
  });
}

let failures = 0;
function check(name, cond, extra = "") {
  console.log(`${cond ? "PASS" : "FAIL"} ${name} ${extra}`);
  if (!cond) failures++;
}

async function tool(name, args = {}) {
  const res = await rpc("tools/call", { name, arguments: args });
  if (res.error) throw new Error(`${name}: ${JSON.stringify(res.error)}`);
  const r = res.result;
  if (r.isError) throw new Error(`${name}: ${r.content[0].text}`);
  return r;
}
const textOf = (r) => r.content.find((c) => c.type === "text")?.text ?? "";
const jsonOf = (r) => JSON.parse(textOf(r));

const projectRoot = path.resolve(process.env.UNITY_PROJECT_PATH ?? "../../..");
const smokeDir = path.join(projectRoot, "Assets", "DevinMcpSmoke");
const badScript = path.join(smokeDir, "SmokeBad.cs");

try {
  await rpc("initialize", { protocolVersion: "2024-11-05", capabilities: {}, clientInfo: { name: "smoke", version: "0" } });
  child.stdin.write(JSON.stringify({ jsonrpc: "2.0", method: "notifications/initialized" }) + "\n");

  // 1. state
  const st = jsonOf(await tool("unity_state"));
  check("state", !!st.unityVersion, st.unityVersion);

  // 2. execute
  const ex = jsonOf(await tool("unity_execute", { code: "return 1+1;" }));
  check("execute 1+1", ex.result === 2, JSON.stringify(ex.result));

  // 2b. concurrency: state answers while execute compiles off the main thread
  const order = [];
  const exP = tool("unity_execute", { code: "return 42;" }).then(() => order.push("execute"));
  await new Promise((r) => setTimeout(r, 200));
  const stP = tool("unity_state").then(() => order.push("state"));
  await Promise.all([exP, stP]);
  check("state answered while execute compiling", order[0] === "state", order.join(","));

  // 3. create + find GameObject (destroy leftovers from prior runs first)
  await tool("unity_execute", { code: 'foreach (var go in UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (go.name == "McpSmokeObj") UnityEngine.Object.DestroyImmediate(go); return "ok";' });
  await tool("unity_execute", { code: 'new GameObject("McpSmokeObj"); return 1;' });
  const h = jsonOf(await tool("unity_hierarchy", { root: "McpSmokeObj" }));
  check("hierarchy finds object", h.tree.includes("McpSmokeObj#"), h.tree.trim());

  // 4. set position
  const set = jsonOf(await tool("unity_set", { target: "McpSmokeObj", component: "Transform", values: { "m_LocalPosition.y": 3 } }));
  check("set position", (set.applied ?? []).includes("m_LocalPosition.y"), JSON.stringify(set));
  const pos = jsonOf(await tool("unity_execute", { code: 'return GameObject.Find("McpSmokeObj").transform.position.y;' }));
  check("position applied", Math.abs(pos.result - 3) < 0.001, JSON.stringify(pos.result));

  // 4b. set vector as object form
  const setV = jsonOf(await tool("unity_set", { target: "McpSmokeObj", component: "Transform", values: { m_LocalPosition: { x: 1, y: 2, z: 3 } } }));
  check("set vector object", (setV.applied ?? []).includes("m_LocalPosition"), JSON.stringify(setV));
  const posV = jsonOf(await tool("unity_execute", { code: 'var p = GameObject.Find("McpSmokeObj").transform.position; return $"{p.x},{p.y},{p.z}";' }));
  check("vector object applied", posV.result === "1,2,3", JSON.stringify(posV.result));

  // 5. screenshot
  const shot = await tool("unity_screenshot", { source: "game", max_res: 256 });
  const img = shot.content.find((c) => c.type === "image");
  const png = img ? Buffer.from(img.data, "base64") : Buffer.alloc(0);
  check("screenshot png", png.length > 100 && png[0] === 0x89 && png[1] === 0x50, `${png.length} bytes`);

  // 5b. log cursor captured before a compile/domain-reload cycle
  const cursor = (jsonOf(await tool("unity_state"))).logCursor ?? 0;
  await tool("unity_execute", { code: 'UnityEngine.Debug.Log("SMOKE_BEFORE"); return 1;' });

  // 6. bad script -> refresh reports error
  fs.mkdirSync(smokeDir, { recursive: true });
  fs.writeFileSync(badScript, "public class SmokeBad { void M() { this does not compile } }\n");
  const ref1 = jsonOf(await tool("unity_refresh", { timeout: 120000 }));
  check("refresh reports compile error", ref1.errors > 0, JSON.stringify(ref1).slice(0, 200));

  // 7. fix -> refresh clean
  fs.writeFileSync(badScript, "public class SmokeBad { void M() { } }\n");
  const ref2 = jsonOf(await tool("unity_refresh", { timeout: 120000 }));
  check("refresh clean after fix", ref2.errors === 0, JSON.stringify(ref2).slice(0, 200));

  // 7b. console cursor survives the domain reload: both markers readable
  await tool("unity_execute", { code: 'UnityEngine.Debug.Log("SMOKE_AFTER"); return 1;' });
  const logs = jsonOf(await tool("unity_console", { since_cursor: cursor, types: ["log"], max: 500 }));
  const msgs = (logs.entries ?? []).map((e) => e.message ?? "");
  check("console cursor across compile", msgs.some((m) => m.includes("SMOKE_BEFORE")) && msgs.some((m) => m.includes("SMOKE_AFTER")),
    `${msgs.length} entries since ${cursor}`);

  // 8. play enter/exit + gameview screenshot
  const pe = jsonOf(await tool("unity_play", { action: "enter", timeout: 120000 }));
  check("play enter", pe.state.isPlaying === true);
  const gshot = await tool("unity_screenshot", { source: "gameview", max_res: 256 });
  const gimg = gshot.content.find((c) => c.type === "image");
  const gpng = gimg ? Buffer.from(gimg.data, "base64") : Buffer.alloc(0);
  check("gameview screenshot png", gpng.length > 100 && gpng[0] === 0x89 && gpng[1] === 0x50, `${gpng.length} bytes`);
  const px = jsonOf(await tool("unity_play", { action: "exit", timeout: 120000 }));
  check("play exit", px.state.isPlaying === false);
} catch (e) {
  console.log("FAIL exception:", e.message);
  failures++;
} finally {
  // cleanup: destroy object + delete script folder
  try {
    await tool("unity_execute", { code: 'foreach (var go in UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (go.name == "McpSmokeObj") UnityEngine.Object.DestroyImmediate(go); return "ok";' });
    fs.rmSync(smokeDir, { recursive: true, force: true });
    fs.rmSync(smokeDir + ".meta", { force: true });
    await tool("unity_refresh", { timeout: 60000 });
  } catch (e) {
    console.log("cleanup warning:", e.message);
  }
  child.kill();
}
console.log(failures === 0 ? "SMOKE: all passed" : `SMOKE: ${failures} failed`);
process.exit(failures === 0 ? 0 : 1);
