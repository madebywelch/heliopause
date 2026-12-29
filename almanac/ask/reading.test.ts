import { expect, it } from "vitest";
import { cut } from "./guide.mjs";
import { reader } from "./reading";

const page = (id: string, name: string, summary: string) => ({
  id,
  name,
  kind: "Page",
  summary,
  facts: [],
  sections: [],
});
const almanac = reader(
  {
    format: 1,
    entries: [
      page("visor", "Visor", "It snaps shut in bad air. Frost melts from it in the sun."),
      page("furnace", "Furnace", "Melts ore into bars. It needs power."),
      page("drover", "Drover", "An open four-wheeler with a bed for two cases."),
    ],
  },
  [{ heading: "Takeoff", text: "Hold Space to climb." }],
);

it("finds what players mean by their own words", () => {
  expect(almanac.pages("why is my helmet frosted")[0]).toBe("visor");
  expect(almanac.pages("how do I smelt")[0]).toBe("furnace");
  expect(almanac.pages("is there a car")[0]).toBe("drover");
  expect(almanac.knows("how do I take off?")).toBe(true);
  expect(almanac.knows("unicorns?")).toBe(false);
});

it("gives the best passages first and keeps the list of all pages when room is short", () => {
  const all = almanac.read("melting ore");
  expect(all.indexOf("### Furnace")).toBeLessThan(all.indexOf("### Visor"));
  expect(all).toContain("### Flight guide: Takeoff\nHold Space to climb.");
  const little = almanac.read("melting ore", all.length - 90);
  expect(little).toContain("### Furnace");
  expect(little).not.toContain("### Drover");
  expect(little).toContain("Drover [drover], Page:");
});

it("quotes the sentence that fits, and none by chance", () => {
  expect(almanac.quote("does frost on the visor melt?")).toEqual({
    answer: "Frost melts from it in the sun.",
    entries: ["visor"],
  });
  expect(almanac.quote("which open source license is it")).toBeUndefined();
});

it("cuts the flight guide so that every table row stands alone", () => {
  const parts = cut(`# Guide
## Controls

| Input | On foot | At the helm |
| --- | --- | --- |
| **C** | | Descend |
| [E](#x) | Use | Roll right |

### Ships
Fly the Kestrel. Never the Sounder. Then land.
`);
  expect(parts).toEqual([
    {
      heading: "Controls",
      text: "C: At the helm: Descend\nE: On foot: Use. At the helm: Roll right",
    },
    { heading: "Controls, Ships", text: "Fly the Kestrel. Then land." },
  ]);
});

it("keeps the new world ahead of an earlier world and resolves a nameless follow-up", () => {
  const worlds = reader(
    {
      format: 1,
      entries: [page("vesper", "Vesper", "A green world."), page("rime", "Rime", "A frozen moon.")],
    },
    [],
  );
  const history = ["How cold is Vesper?\nA green world."];
  expect(worlds.pages("And there?", 4, history)).toEqual(["vesper"]);
  expect(worlds.pages("And on Rime?", 4, history)[0]).toBe("rime");
});
