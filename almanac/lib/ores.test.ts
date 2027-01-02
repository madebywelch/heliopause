import { readFileSync } from "node:fs";
import { expect, it } from "vitest";
import { ores, prints, pulse, recipes } from "./ores";

const guide = readFileSync("../docs/flight-guide.md", "utf8");

it("reads every ore, recipe and print of the game", () => {
  expect(ores).toHaveLength(19);
  expect(recipes).toHaveLength(9);
  expect(prints).toHaveLength(31);
  expect(prints.find((p) => p.name === "Suit stand")?.cost).toEqual([["Steel", 2]]);
  expect(prints.find((p) => p.name === "Upgrade multi-tool")?.cost).toEqual([["Steel", 1]]);
  expect(prints.find((p) => p.name === "Oil pump")?.cost).toEqual([
    ["Steel", 6],
    ["Wire", 2],
    ["Carbon", 2],
  ]);
  expect(prints.find((p) => p.name === "Large printer")).toMatchObject({
    blocks: 70,
    cost: [
      ["Steel", 5],
      ["Glass", 2],
      ["Wire", 3],
    ],
  });
  expect(prints.find((p) => p.name === "Satellite")?.cost).toEqual([
    ["Aluminium", 8],
    ["Glass", 4],
    ["Cells", 4],
    ["Circuits", 2],
    ["Wire", 2],
  ]);
  expect(prints.find((p) => p.name === "Tripod drill")?.cost).toEqual([
    ["Steel", 15],
    ["Circuits", 2],
    ["Wire", 1],
  ]);
  expect(prints.find((p) => p.name === "Hull plate")?.cost).toEqual([["Steel", 4]]);
  expect(prints.find((p) => p.name === "Oil canister")?.cost).toEqual([["Steel", 3]]);
  expect(prints.find((p) => p.name === "Foam refill")).toMatchObject({
    cost: [["Carbon", 2]],
    oilGrams: 830,
  });
  expect(prints.find((p) => p.name === "Cargo strap")?.cost).toEqual([
    ["Steel", 1],
    ["Carbon", 1],
  ]);
  expect(prints.find((p) => p.name === "Soil hose")?.cost).toEqual([
    ["Steel", 6],
    ["Circuits", 2],
  ]);
  expect(recipes.find((r) => r.makes === "Circuits")?.parts).toEqual([
    { ore: "Silver", or: "Gold", share: 0.25 },
    { ore: "Quartz", or: undefined, share: 0.5 },
    { ore: "Graphite", or: undefined, share: 0.1 },
  ]);
});
it("puts each ore on the worlds the game gives it", () => {
  const worlds = (id: string) => ores.find((o) => o.id === id)?.worlds;
  expect(worlds("Iron")).toEqual(["common", "common", "none", "common"]);
  expect(worlds("Opal")).toEqual(["none", "some", "none", "none"]);
});
it("agrees with the flight guide on what the furnace makes", () => {
  if (!pulse) throw Error("Missing pulse");
  for (const name of [
    "Steel",
    "Glass",
    "Wire",
    "Carbon",
    "Aluminium",
    "Cells",
    "Circuits",
    "Hard alloy",
  ])
    expect(guide).toContain(`| ${name} |`);
  expect(guide).toContain(`**${pulse.least} km** on Swift`);
  expect(guide).toContain(`**${pulse.most} km** on Dray`);
});
