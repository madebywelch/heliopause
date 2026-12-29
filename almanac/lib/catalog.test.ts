import { expect, it } from "vitest";
import { catalog } from "./catalog";
import { entries } from "./entries";

it("rejects a broken cross-reference", () => {
  expect(() => catalog({ swift: entries.swift })).toThrow("vesper");
});
it("rejects a change before the first build", () => {
  expect(() => catalog({ ...entries, swift: { ...entries.swift, changed: "0001" } })).toThrow(
    "predates",
  );
});
it("requires picture descriptions", () => {
  expect(() =>
    catalog({ ...entries, swift: { ...entries.swift, hero: { ...entries.swift.hero, alt: " " } } }),
  ).toThrow("alt");
});
