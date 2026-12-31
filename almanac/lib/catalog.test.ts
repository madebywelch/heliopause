import { cpSync, mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { expect, it } from "vitest";
import swift from "../content/ship/swift";
import { discover } from "../discover.mjs";
import { catalog } from "./catalog";

it("rejects a broken cross-reference", () => {
  expect(() => catalog({ "ship/swift": swift })).toThrow("vesper");
});
it("rejects a change before the first build", () => {
  expect(() => catalog({ "ship/swift": { ...swift, changed: "0001" } })).toThrow("predates");
});
it("requires picture descriptions", () => {
  expect(() => catalog({ "ship/swift": { ...swift, hero: { ...swift.hero, alt: " " } } })).toThrow(
    "alt",
  );
});
it("rejects two kinds claiming the same URL", () => {
  expect(() => catalog({ "ship/swift": swift, "animal/swift": swift })).toThrow(
    "duplicate entry id swift",
  );
});

it("discovers a new kind, page, backlink and search result from one file", async () => {
  mkdirSync(".proof", { recursive: true });
  const root = mkdtempSync(resolve(".proof/site-"));
  try {
    for (const dir of ["app", "content", "lib"]) cpSync(dir, join(root, dir), { recursive: true });
    cpSync("ask/installer.ts", join(root, "ask/installer.ts"));
    mkdirSync(join(root, "content/animal"), { recursive: true });
    writeFileSync(
      join(root, "content/animal/tern.ts"),
      'import swift from "../ship/swift"; export default { ...swift, name: "Tern", related: ["vesper"] };',
    );
    discover(root);
    const { generateStaticParams } = await import(join(root, "app/almanac/[id]/page.tsx"));
    const { entries, index } = await import(join(root, "lib/entries.ts"));
    expect(generateStaticParams()).toContainEqual({ id: "tern" });
    expect(entries.vesper.related).toContain("tern");
    expect(index).toContainEqual(
      expect.objectContaining({
        id: "tern",
        kind: "Animal",
        words: expect.stringContaining("tern animal"),
      }),
    );
  } finally {
    rmSync(root, { recursive: true });
  }
}, 300_000); // Guard against hangs only. Loading the site reads Git history on a shared host.
