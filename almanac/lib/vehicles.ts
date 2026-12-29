import { find, number, readGame, text } from "./game";
import { round } from "./source";

// VehicleSpec.cs, the sheet of the Drover. FuelCell.cs: what one cell holds and weighs.
export const drover = readGame("Drover", () => {
  const spec = text("VehicleSpec");
  const sheet = find(spec, /VehicleSpec Drover=([\s\S]*?)\}\.Finish\(\)/)[0];
  const cells = text("FuelCell");
  const one = (source: string, pattern: RegExp) => number(find(source, pattern)[0]);
  const cell = {
    kg: one(cells, /Kilograms\s*=\s*([\d.]+f?)/),
    kWh: one(cells, /Capacity(?:KWh)?\s*=\s*([\d.]+f?)/),
  };
  const slots = (find(sheet, /Cells=new\[\]\{(.*)\}/)[0].match(/new Pose/g) ?? []).length;
  return {
    top: one(sheet, /\bTop=([\d.]+)/),
    laden: one(sheet, /TopLaden=([\d.]+)/),
    kg: one(sheet, /\bDry=(\d+)/) + one(sheet, /\bAir=(\d+)/) + slots * cell.kg,
    slots,
    cell: cell.kWh,
    hub: one(find(spec, /Wheel Corner\(([\s\S]*?)\};/)[0], /Radius=([\d.]+)/),
    full: one(sheet, /FullBed=(\d+)/),
  };
});
export const droverFacts = [
  ["Seats", "1", "driver"],
  ["Bed", "2", "cases"],
  ["Size", "2.55 by 1.46", "m"],
  ...(drover
    ? [
        ["Weight, empty", round(drover.kg), "kg"],
        ["Top speed", String(drover.top), "m/s"],
        [`Top speed with ${drover.full} kg or more`, String(drover.laden), "m/s"],
        ["Power", String(drover.slots), `fuel cells of ${drover.cell} kWh`],
      ]
    : []),
  ["Air for the driver", "20", "minutes"],
];
