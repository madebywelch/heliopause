import { expect, it } from "vitest";
import { entries } from "./entries";
import { find, number, text } from "./game";

// The pages about the sea hold these numbers in words. When the game changes them, look again.
const field = text("MarineField");
const sea = ["glassfin", "veilray", "ridgewhale"];
const fact = (id: string, label: string) => entries[id].facts.find((f) => f[0] === label)?.[1];

it("keeps the depth and pace of every sea animal", () => {
  const row = (name: string) =>
    find(
      field,
      new RegExp(
        `${name}\\s*MarineSpecies\\.Glassfin=>([\\d.]+)f,\\s*MarineSpecies\\.Veilray=>([\\d.]+)f,\\s*_=>([\\d.]+)f`,
      ),
    ).map(number);
  const room = row("Room\\(MarineSpecies species\\) => species switch\\s*\\{");
  const pace = row("pace=p\\.Species switch \\{");
  sea.forEach((id, i) => {
    expect(fact(id, "Lives in water deeper than")).toBe((room[i] + 0.13).toFixed(1));
    expect(fact(id, "Cruising speed")).toBe(pace[i].toFixed(1));
  });
});
it("keeps sea animals on Vesper, shy and filter feeding", () => {
  find(text("WorldShape"), /HasSeaLife\(int world\) => (world==0);/);
  find(field, /InverseLerp\(2,(9),swimmer\.magnitude\)/);
  find(field, /InverseLerp\(hullRadius\+body\.z,hullRadius\+(9\+danger\*38),distance\)/);
  find(field, /Feeding\?"(FILTER FEEDING)"/);
  for (const id of sea) expect(entries.vesper.related).toContain(id);
});
it("keeps the deep sea thinly settled", () => {
  const [deep, middle] = find(
    field,
    /Fed\(float column\) => column>Room\(MarineSpecies\.Ridgewhale\)\?([\d.]+)f:\s*column>Room\(MarineSpecies\.Veilray\)\?([\d.]+)f:1;/,
  ).map(number);
  const [whale, ray] = find(
    field,
    /trait>([\d.]+)f\?MarineSpecies\.Ridgewhale:\s*column>Room\(MarineSpecies\.Veilray\) && trait>([\d.]+)f/,
  ).map(number);
  // About a fifth as many rays below 8.9 m, and a whale at fewer than one home in ten.
  expect((deep * (whale - ray)) / (middle * (1 - ray))).toBeCloseTo(0.2, 1);
  expect(deep * (1 - whale)).toBeLessThan(0.1);
});
