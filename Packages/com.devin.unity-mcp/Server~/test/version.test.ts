import { describe, it, expect } from "vitest";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const serverDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");

describe("version", () => {
  it("server package.json version matches the UPM package version", () => {
    const server = JSON.parse(fs.readFileSync(path.join(serverDir, "package.json"), "utf8"));
    const upm = JSON.parse(fs.readFileSync(path.join(serverDir, "..", "package.json"), "utf8"));
    expect(server.version).toBe(upm.version);
  });
});
