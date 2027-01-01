import { readFileSync } from "node:fs";
import { expect, it } from "vitest";
import { hose, pump, ranges, sealing, wells } from "./ground";

const guide = readFileSync("../docs/flight-guide.md", "utf8");

it("agrees with the flight guide on the soil hose", () => {
  if (!hose) throw Error("Missing ground data");
  expect(guide).toContain(`from ${hose.narrow} to ${hose.wide} m`);
  expect(guide).toContain(`It holds ${hose.holds} m³`);
  expect(guide).toContain(`down to ${hose.deepest} m`);
  expect(hose.rockSlower).toBeCloseTo(2.8, 1);
  expect(hose.fell).toBe(1.5);
});
it("reads wells and their tank", () => {
  if (!wells) throw Error("Missing ground data");
  expect(guide).toContain(`the ${wells.reach} m drill limit`);
  expect(wells.oil).toMatchObject({ shallow: 12, deep: 25, tooDeep: 300, litres: 14000 });
  expect(wells.oil.flow).toBeCloseTo(35, 0);
  expect(wells.brine.flow).toBeCloseTo(41.7, 1);
  expect(wells.brine).toMatchObject({ depth: 15, litres: 10000, kg: 12000 });
  expect(wells.first).toBe(18);
  expect(wells.prospect).toBe(90);
  expect(wells.time(18)).toBeCloseTo(74.6, 0);
});
it("reads the oil pump and its pillow tank", () => {
  if (!pump) throw Error("Missing pump data");
  expect(pump).toMatchObject({ flow: 5, kw: 2 });
  expect(pump.litres).toBeCloseTo(1445.8, 1);
  expect(pump.minutes).toBeCloseTo(4.8, 1);
});
it("reads foam and the edges of the plants", () => {
  if (!ranges || !sealing) throw Error("Missing ground data");
  expect(sealing).toMatchObject({ spray: 20, dry: 10, firm: 1, store: 10, fill: 7 });
  expect(ranges["vesper-plants"][0][1].slice(0, 2)).toEqual([2, 8]);
  expect(ranges["lumen-plants"][1][1]).toEqual([-5, -3, 6, 8]);
});
