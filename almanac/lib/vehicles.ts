import { find, number, readGame, text } from "./game";
import { round } from "./source";

// VehicleSpec.cs, one sheet per vehicle. FuelCell.cs: what one cell holds and weighs.
const one = (source: string, pattern: RegExp) => number(find(source, pattern)[0]);
function read(name: "Drover" | "Trike") {
  const spec = text("VehicleSpec");
  const sheet = find(spec, new RegExp(String.raw`VehicleSpec ${name}=([\s\S]*?)\}\.Finish\(\)`))[0];
  const cells = text("FuelCell");
  const cell = {
    kg: one(cells, /Kilograms\s*=\s*([\d.]+f?)/),
    kWh: one(cells, /Capacity(?:KWh)?\s*=\s*([\d.]+f?)/),
  };
  const slots = (find(sheet, /Cells=new\[\]\{(.*)\}/)[0].match(/new Pose/g) ?? []).length;
  return {
    spec,
    sheet,
    top: one(sheet, /\bTop=([\d.]+)/),
    laden: one(sheet, /TopLaden=([\d.]+)/),
    kg: one(sheet, /\bDry=(\d+)/) + one(sheet, /\bAir=(\d+)/) + slots * cell.kg,
    slots,
    cell: cell.kWh,
  };
}

export const trike = readGame("Cargo trike", () => {
  const { sheet, spec: _, ...vehicle } = read("Trike");
  const [idle, drive] = find(sheet, /new Energy\{Idle=([\d.]+),Drive=([\d.]+)/).map(number);
  const hours = (vehicle.slots * vehicle.cell) / (idle + drive);
  // TrikeFlood.cs, Limit: the motors take in water above this depth.
  const [seam, head] = find(sheet, /Motors=new\(([\d.]+)f,([\d.]+)f/).map(number);
  return { ...vehicle, range: vehicle.top * hours * 3.6, ford: seam + head };
});

export const trikeFacts = [
  ["Seats", "1", "rider"],
  ["Rack", "1", "case"],
  ["Size", "2.2 by 1.0", "m"],
  ...(trike
    ? [
        ["Weight, empty", round(trike.kg), "kg"],
        ["Top speed", String(trike.top), "m/s"],
        ["Top speed with a case", String(trike.laden), "m/s"],
        ["Range at full speed, level ground", round(trike.range), "km"],
        ["Wading depth", round(trike.ford * 100), "cm"],
        ["Power", String(trike.slots), `fuel cells of ${trike.cell} kWh`],
      ]
    : []),
  ["Air for the rider", "20", "minutes"],
];

export const drover = readGame("Drover", () => {
  const { spec, sheet, ...vehicle } = read("Drover");
  return {
    ...vehicle,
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
