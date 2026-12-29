import { readFileSync } from "node:fs";
import { join } from "node:path";

function runtime(file: string) {
  return readFileSync(join(process.cwd(), "../Assets/Heliopause/Runtime", `${file}.cs`), "utf8");
}
const hulls = runtime("ShipType");
const well = runtime("WellState");
function number(source: string, key: string) {
  const match = source.match(
    new RegExp(`\\b${key}(?:\\s*\\{get;private set;\\})?\\s*=\\s*([.\\d]+)f?\\s*[,;]`),
  );
  if (!match || !Number.isFinite(Number(match[1]))) throw Error(`Missing ship figure: ${key}`);
  return Number(match[1]);
}
const battery = number(runtime("PowerSupply"), "CapacityKWh");
const reactor = number(runtime("Reactor"), "RatedKW");
export const pilotHeight = number(runtime("Wading"), "Tall");
export const drillReach = number(well, "Reach");
export const liquidLimit = number(well, "Load") / 1000;
export const tankVolume = number(well, "Litres");
export const format = (value: number) => value.toLocaleString("en-US");

// ShipType.Size is width, parked height, length. ShipMass scales main thrust by Drive.
export function shipFacts(name: string) {
  const ship = hulls.split(`ShipType ${name}=new()`)[1]?.split("};")[0];
  const size = ship?.match(/Size=new\(([\d.]+)f,([\d.]+)f,([\d.]+)f\)/);
  if (!ship || !size) throw Error(`Missing dimensions for ${name}`);
  const drive = number(/\bDrive\s*=/.test(ship) ? ship : hulls, "Drive");
  const range = number(/\bOreRange\s*=/.test(ship) ? ship : hulls, "OreRange");
  // Only enclosed seats count. Swift also has a place to sit in the open hatch.
  const deck = ship.match(/Deck=Layout\.(\w+)/)?.[1];
  const layout = hulls.split(`Layout ${deck}=new()`)[1]?.split("};")[0];
  if (!layout?.includes("LoungeFore=")) throw Error(`Missing seats for ${name}`);
  const passengers = layout.includes("LoungeFore=Vector3.positiveInfinity")
    ? "1 passenger"
    : "2 passengers";
  const facts = [
    ["Length", size[3], "m"],
    ["Width", size[1], "m"],
    ["Parked height", size[2], "m"],
    ["Dry mass", format(number(ship, "DryKg")), "kg"],
    ["Main thrust", format(drive), "× Kestrel"],
    ["Battery", format(battery), "kWh"],
    ["Reactor", format(reactor), "kW"],
    ["Crew seats", "1 pilot +", passengers],
    ["Ore scan range", format(range / 1000), "km"],
  ];
  if (/\bLiftKN\s*=/.test(ship)) facts.push(["Lift thrust", format(number(ship, "LiftKN")), "kN"]);
  if (name === "Swift") {
    facts.push(["New journey load", format(number(runtime("JourneyStart"), "PoorLoad")), "kg"]);
    facts.push(["Sling rating", format(number(runtime("LoadSlings"), "Rated")), "kg"]);
  } else if (name === "Turnstone") {
    facts.push(
      ["Cargo", format(tankVolume), "L"],
      ["Liquid mass limit", format(liquidLimit), "kg"],
      ["Drill reach", format(drillReach), "m"],
    );
  } else if (/\bLoadKg\s*=/.test(ship))
    facts.push(["Rated load", format(number(ship, "LoadKg")), "kg"]);
  return facts;
}
