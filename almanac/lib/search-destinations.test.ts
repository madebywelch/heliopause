import { expect, it } from "vitest";
import { GET } from "../app/almanac/search.json/route";
import { search } from "../app/search";
import { entries } from "./entries";

it("takes launcher messages and visor labels to the relevant answer", async () => {
  const { index, destinations } = await GET().json();
  const first = (query: string) => search(query, index, destinations)[0]?.href;
  const disk = "/almanac/launch-help/#there-is-not-enough-room-on-the-disk";
  expect(first("There is not enough room on the disk")).toBe(disk);
  expect(first("Not enough disk space.")).toBe(disk);
  expect(first("The game closed three times")).toBe(
    "/almanac/launch-help/#the-game-closed-three-times",
  );
  expect(first("Furnace")).toBe("/almanac/furnace/");
  expect(first("zzzz-no-match")).toBeUndefined();

  for (const [query, heading] of [
    ["“First iron!”", "First iron"],
    ["Shelter socket", "Your first building"],
    ["Power the furnace", "Power the furnace"],
  ]) {
    const step = entries["getting-started"].sections.findIndex((s) => s.heading === heading);
    expect(step).toBeGreaterThanOrEqual(0);
    expect(first(query)).toBe(`/almanac/getting-started/#step-${step + 1}`);
  }
});
