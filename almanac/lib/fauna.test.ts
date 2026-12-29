import { expect, it } from "vitest";
import { entries } from "./entries";
import { animal, onVesper } from "./fauna";
import { shapes } from "./shapes";

const ids = Object.keys(shapes);

it("knows exactly who lives on Vesper", () => {
  expect(onVesper).toEqual([
    "reedhart",
    "frostback",
    "riftstalker",
    "ledgehorn",
    "stonepip",
    "ferndiver",
    "galekite",
  ]);
  expect(() => animal("sailback")).toThrow("does not live");
  expect(() => animal("tidecrown")).toThrow("does not live");
});
it("reads each animal from its own row", () => {
  expect(animal("reedhart")).toMatchObject({ herd: 14, look: 70, leave: 35, view: 300 });
  expect(animal("riftstalker")).toMatchObject({ herd: 4, look: 60, leave: 30, view: 150 });
  expect(animal("ferndiver")).toMatchObject({ herd: 3, look: 25, leave: 12, view: 274 });
  expect(animal("riftstalker").day.map((s) => s.act)).toEqual(["Watch", "Ambush", "Lie"]);
});
it("links Vesper and its animals both ways", () => {
  for (const id of ids) {
    expect(entries.vesper.related).toContain(id);
    expect(entries[id].related).toContain("vesper");
  }
});
