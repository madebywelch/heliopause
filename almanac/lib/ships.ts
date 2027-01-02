import { omitted, readGame, text as runtime, SourceError } from "./game";
import { system } from "./source";

function number(source: string, key: string) {
  const match = source.match(
    new RegExp(`\\b${key}(?:\\s*\\{get;private set;\\})?\\s*=\\s*([.\\d]+)f?\\s*[,;]`),
  );
  if (!match || !Number.isFinite(Number(match[1])))
    throw new SourceError(`Missing ship figure: ${key}`);
  return Number(match[1]);
}
export const pilotHeight = readGame("pilot height", () => number(runtime("Wading"), "Tall"));
export function wellFact(label: string, key: "Reach" | "Load" | "Litres", unit: string) {
  return (
    readGame(label, () => [
      label,
      format(number(runtime("WellState"), key) / (key === "Load" ? 1000 : 1)),
      unit,
    ]) ?? omitted
  );
}
export const format = (value: number) => value.toLocaleString("en-US");

// ShipType.Size is width, parked height, length. ShipMass scales main thrust by Drive.
export function shipFacts(name: string) {
  return (
    readGame(`${name} ship figures`, () => {
      const hulls = runtime("ShipType");
      const battery = number(runtime("PowerSupply"), "CapacityKWh");
      const reactor = number(runtime("Reactor"), "RatedKW");
      const ship = hulls.split(`ShipType ${name}=new()`)[1]?.split("};")[0];
      const size = ship?.match(/Size=new\(([\d.]+)f,([\d.]+)f,([\d.]+)f\)/);
      if (!ship || !size?.slice(1).every((n) => Number(n) > 0))
        throw new SourceError(`Missing dimensions for ${name}`);
      const drive = number(/\bDrive\s*=/.test(ship) ? ship : hulls, "Drive");
      const range = number(/\bOreRange\s*=/.test(ship) ? ship : hulls, "OreRange");
      // Only enclosed seats count. Swift also has a place to sit in the open hatch.
      const deck = ship.match(/Deck=Layout\.(\w+)/)?.[1];
      const layout = hulls.split(`Layout ${deck}=new()`)[1]?.split("};")[0];
      if (!layout?.includes("LoungeFore=")) throw new SourceError(`Missing seats for ${name}`);
      const passengers = layout.includes("LoungeFore=Vector3.positiveInfinity")
        ? "1 passenger"
        : "2 passengers";
      const facts = [
        ["Length", size[3], "m"],
        ["Width", size[1], "m"],
        ["Parked height", size[2], "m"],
        ["Dry mass", format(number(ship, "DryKg")), "kg"],
        ["Main thrust", format(drive), "× Kestrel"],
        // ProximityFlight.Goal uses PlanetCruise for forward thrust low over Vesper on every hull.
        [
          "Cruise speed target low over Vesper",
          format(number(runtime("ProximityFlight"), "PlanetCruise")),
          "m/s",
        ],
        ["Battery", format(battery), "kWh"],
        ["Reactor", format(reactor), "kW"],
        ["Crew seats", "1 pilot +", passengers],
        ["Ore scan range", format(range / 1000), "km"],
      ];
      if (/\bLiftKN\s*=/.test(ship)) {
        const reserve =
          name === "Swift" && system?.extraGravity && runtime("ShipMass").includes("LiftReserve(");
        facts.push([
          reserve ? "Base lift thrust" : "Lift thrust",
          format(number(ship, "LiftKN")),
          "kN",
        ]);
        if (reserve && system)
          facts.push(["Extra lift at sea level on Vesper", format(system.extraGravity), "m/s²"]);
      }
      if (name === "Swift") {
        facts.push(["New journey load", format(number(runtime("JourneyStart"), "PoorLoad")), "kg"]);
        facts.push(["Sling rating", format(number(runtime("LoadSlings"), "Rated")), "kg"]);
      } else if (name === "Turnstone") {
        return [
          ...facts,
          wellFact("Cargo", "Litres", "L"),
          wellFact("Liquid mass limit", "Load", "kg"),
          wellFact("Drill reach", "Reach", "m"),
        ];
      } else if (/\bLoadKg\s*=/.test(ship))
        facts.push(["Rated load", format(number(ship, "LoadKg")), "kg"]);
      return facts;
    }) ?? [omitted]
  );
}
