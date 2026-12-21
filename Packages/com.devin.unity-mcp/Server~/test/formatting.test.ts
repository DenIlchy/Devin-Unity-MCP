import { describe, it, expect } from "vitest";
import { json, text, toolErr } from "../src/tools/helpers.js";
import { BridgeError } from "../src/bridge.js";

describe("output formatting", () => {
  it("json pretty-prints objects", () => {
    const out = json({ a: 1 });
    expect(out.content[0].text).toBe('{\n  "a": 1\n}');
  });

  it("toolErr includes code and message", () => {
    const out = toolErr(new BridgeError("not_found", "missing"));
    expect(out.isError).toBe(true);
    expect(out.content[0].text).toBe("[not_found] missing");
  });

  it("text passes strings through", () => {
    expect(text("hi").content[0].text).toBe("hi");
  });
});
