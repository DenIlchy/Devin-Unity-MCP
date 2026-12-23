// Bundles dist/index.js with esbuild. Injects the package version and sets the
// shebang banner here so the output is identical from any shell.
import { build } from "esbuild";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import path from "node:path";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const pkg = JSON.parse(readFileSync(path.join(root, "package.json"), "utf8"));

await build({
  entryPoints: [path.join(root, "src", "index.ts")],
  bundle: true,
  platform: "node",
  format: "esm",
  outfile: path.join(root, "dist", "index.js"),
  legalComments: "none",
  banner: { js: "#!/usr/bin/env node" },
  define: { __SERVER_VERSION__: JSON.stringify(pkg.version) },
});
console.log(`built dist/index.js (v${pkg.version})`);
