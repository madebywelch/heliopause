// Run pnpm first-hours for the full comparison. pnpm check also runs it, quietly.
// Read the same entries as the guide, including interpolated and generated facts.
// Never derive expected values from the wording being checked.
import { expect, it } from "vitest";
import { breathing } from "../app/guide";
import flight from "../content/guide/first-flight";
import first from "../content/guide/getting-started";
import home from "../content/home/home";
import room from "../content/home/room";
import shelter from "../content/home/shelter";
import air from "../content/machine/air-unit";
import battery from "../content/machine/battery";
import dock from "../content/machine/cell-dock";
import furnace from "../content/machine/furnace";
import panel from "../content/machine/home-panel";
import oilTank from "../content/machine/oil-tank";
import post from "../content/machine/power-post";
import solar from "../content/machine/solar-panel";
import wind from "../content/machine/wind-turbine";
import ore from "../content/material/ores";
import swift from "../content/ship/swift";
import tool from "../content/tool/multi-tool";
import hose from "../content/tool/soil-hose";
import vesper from "../content/world/vesper";
import { find, number, text } from "./game";
import { itemName, prints } from "./ores";
import { system } from "./source";
import { suits } from "./start";
import { fittingCost } from "./stock";

type Page = { name: string; facts: unknown[]; action: string; sections: { body: string }[] };
const sources = new Map<string, string>();
function cs(file: string) {
  if (!sources.has(file)) sources.set(file, text(file).replace(/\/\/[^\n]*/g, ""));
  return sources.get(file) ?? "";
}
function value(file: string, pattern: RegExp | string) {
  const re =
    typeof pattern === "string"
      ? new RegExp(`\\b${pattern}\\s*=\\s*([.\\d_]+)f?\\s*[,;]`)
      : pattern;
  return number(find(cs(file), re)[0]);
}
const words = [
  "zero",
  "one",
  "two",
  "three",
  "four",
  "five",
  "six",
  "seven",
  "eight",
  "nine",
  "ten",
];
const report: string[] = [];
const differences: string[] = [];
function compare(label: string, actual: unknown, expected: unknown) {
  const same = actual === expected;
  const line = `${label} | game ${expected} | page ${actual ?? "(missing)"}`;
  report.push(`${same ? "MATCH" : "DIFF"} ${line}`);
  if (!same) differences.push(line);
}
function fact(page: Page, label: string, amount: string | number, unit: string) {
  const row = page.facts.find((r) => Array.isArray(r) && r[0] === label);
  compare(
    `${page.name} / ${label}`,
    Array.isArray(row) ? row.slice(1).join(" ") : undefined,
    `${amount} ${unit}`,
  );
}
function prose(page: Page) {
  return [page.action, ...page.sections.map((s) => s.body)].join("\n");
}
function says(page: Page, ...phrases: string[]) {
  const body = prose(page);
  for (const phrase of phrases)
    compare(page.name, body.includes(phrase) ? phrase : undefined, phrase);
}

it("compares first journeys with the game source", () => {
  if (!system) throw Error("Missing world tables");
  const world = system.world("vesper");
  const scale =
    (value("Squall", /Exp\(-h \/ (\d+)\)/) * world.pressure) /
    value("WorldAtmosphere", /return (\d+) \* Squall/);
  const storm = value("WorldAtmosphere", /1 - ([.\d]+)f \* severity/);
  const least = (value("OutsideAir", "SeaLevel") * value("OutsideAir", "Least")) / 100;
  // Invert the exponential below Squall's upper atmosphere fade. Both pressure
  // and partial pressure must suffice. The visor is already open on ascent.
  const altitude = (oxygen: number, loss = 0) =>
    (
      (scale *
        Math.log(
          (1 - loss) *
            Math.min(world.oxygen / oxygen, world.pressure / value("OutsideAir", "Bends")),
        )) /
      1000
    ).toFixed(1);
  const fair = altitude(least),
    rough = altitude(least, storm);
  const easy = altitude(value("OutsideAir", "EasyKPa"), storm);
  says(
    vesper,
    `breathe easily up to ${Number(easy)} km`,
    `${rough} km in a storm`,
    `${fair} km in clear weather`,
  );
  compare(
    "First flight / Vesper",
    breathing.find((w) => w.id === "vesper")?.answer,
    `Yes, up to about ${fair} km in clear weather`,
  );

  const hull = find(cs("ShipType"), /ShipType Swift=new\(\)\s*\{([\s\S]*?)\};/)[0];
  const [width, height, length] = find(hull, /Size=new\(([.\d]+)f,([.\d]+)f,([.\d]+)f\)/);
  const format = (n: number) => n.toLocaleString("en-US");
  fact(swift, "Width", width, "m");
  fact(swift, "Length", length, "m");
  fact(swift, "Parked height", height, "m");
  fact(swift, "Dry mass", format(number(find(hull, /DryKg=(\d+)/)[0])), "kg");
  fact(swift, "New journey load", format(value("JourneyStart", "PoorLoad")), "kg");
  fact(swift, "Sling rating", format(value("LoadSlings", "Rated")), "kg");
  fact(swift, "Battery", format(value("PowerSupply", "CapacityKWh")), "kWh");
  fact(swift, "Reactor", format(value("Reactor", "RatedKW")), "kW");
  fact(
    swift,
    "Cruise speed target low over Vesper",
    format(value("ProximityFlight", "PlanetCruise")),
    "m/s",
  );
  fact(swift, "Main thrust", number(find(hull, /Drive=([.\d]+)f/)[0]), "× Kestrel");
  const reserve = system.extraGravity && cs("ShipMass").includes("LiftReserve(");
  fact(
    swift,
    reserve ? "Base lift thrust" : "Lift thrust",
    number(find(hull, /LiftKN=([.\d]+)/)[0]),
    "kN",
  );
  const legs = value("HullDamage", /LegsIntact \{ get; private set; \} = (\d+)/);
  find(cs("Expedition"), /bool LegsReady => GearDown \|\| GearBlocked;/);
  says(swift, `GEAR ${legs}/${legs}`, "Even on broken legs");
  const parked = value("OreEye", /Clamp\((\d+)\+/);
  const most = value("OreEye", "Most") / 1000;
  const pulse =
    number(
      find(
        hull.includes("OreRange=") ? hull : cs("ShipType"),
        /OreRange\s*(?:\{get;private set;\})?=(\d+)/,
      )[0],
    ) / 1000;
  fact(swift, "Passive nose sensor when parked", parked, "m");
  fact(swift, "Passive nose sensor at full reach", most, "km");
  fact(swift, "Ore scan range", pulse, "km");
  fact(swift, "Maximum clearance for a pulse", pulse, "km");
  const hand = value("Expedition", "HandReach");
  says(
    swift,
    `from ${parked} m when parked to ${most} km`,
    `within ${pulse} km`,
    `within ${hand} m of the door`,
    `within ${hand} m. At the printer`,
    `Below ${value("FlightControls", "HoverSpeed")} m/s`,
    `less than ${value("LoadSlings", /float reach=([.\d]+)f/)} m`,
    `after ${value("Expedition", /steadySeconds>(\d+)/)} seconds`,
    `Wildlife reaches ${value("LifeDetector", "Range")} m and Ore reaches ${pulse} km`,
    `about ${value("GroundGrid", "Stays")} seconds`,
  );
  const [bottom, top, delay] = find(
    cs("Expedition"),
    /Clearance is <(\d+) or >(\d+) \|\| Time.time-sankAt>(\d+)/,
  );
  says(swift, `within ${delay} seconds of descending to a hover ${bottom} to ${top} m`);
  const [slow, fast] = find(cs("ProximityFlight"), /gearStowed \? 0 : ([.\d]+)f,(\d+)\)/);
  for (const page of [swift, flight]) says(page, `up to ${fast} m/s`, `about ${slow} m/s`);
  says(
    flight,
    `shuts ${value("DoorHabits", "Linger")} seconds`,
    `at ${value("ShipAir", "Comfort")} °C`,
    `adds ${value("FreightEconomy", /\+(\d+)\*\(4-hull.LegsIntact/)} credits`,
    `another ${value("PilotAttributes", /Strength=>Burden.Free\+(\d+)\*rank/)} kg`,
  );
  fact(flight, "Safe touchdown on land", `under ${value("HullDamage", "GearLimit")}`, "m/s");

  for (const [, name, tank, low, high, belt, pack] of cs("Outfit").matchAll(
    /new\("([^"]+)",(\d+),(-?\d+),(\d+),(\d+),(\d+),/g,
  )) {
    if (name === "everyday clothes")
      says(flight, `${words[+belt]} belt slots and ${pack} pack slots`);
    if (name === "cabin suit") {
      says(flight, `${words[+belt]} slots on the belt and ${words[+pack]} in the pack`);
      fact(flight, "Air in the cabin suit", +tank / 60, "minutes");
    }
    if (name.endsWith(" suit")) {
      const row = suits.find((s) => s.name.toLowerCase() === name);
      compare(
        name,
        row && `${row.minutes} min, ${row.low} to ${row.high} °C`,
        `${+tank / 60} min, ${low} to ${high} °C`,
      );
    }
  }
  says(flight, `bottle holds ${value("Items", "Bottle") / 60} minutes`);
  const stock = value("JourneyStart", "PoorStock");
  const crate = value("Items", "KitKg");
  const price = value("FreightEconomy", "StockPrice");
  const count = value("FreightEconomy", /StockKg=(\d+)\*Items.KitKg/);
  const site = value("CourierManifest", "Reach");
  const supply = value("HomeLedger", "Hose");
  const cable = value("HomeLedger", "Length");
  const reach = value("HomeShape", "Reach");
  const cost = (kind: string) => value("HomeShape", new RegExp(`HomeKind\\.${kind}=>(\\d+),`));
  const oven = cost("Furnace"),
    pole = cost("PowerPost");
  fact(first, "Blocks aboard Swift", stock, "blocks");
  fact(first, "Furnace", oven, "blocks");
  fact(first, "Shelter power cable", cable, "m");
  fact(home, "Building parts per home", format(value("HomeShape", "Parts")), "parts");
  fact(home, "Fittings per home", format(value("HomeShape", "Fittings")), "fittings");
  fact(home, "New journey", stock, "blocks");
  fact(home, "Ship supply range", supply, "m");
  fact(shelter, "Building crate", crate, "kg");
  fact(furnace, "Cost", oven, "blocks");
  fact(post, "Cost", pole, "blocks");
  for (const page of [post, shelter]) fact(page, "Power cable", cable, "m");
  for (const page of [first, flight, home, post]) says(page, `within ${supply} m`);
  for (const page of [first, flight, home])
    says(page, `${count * crate} blocks`, `${price} cr`, `within ${site} m`);
  for (const page of [first, flight])
    says(page, `${oven} blocks and leaves ${stock - oven}`, `${pole} blocks`);
  for (const page of [first, post, shelter, furnace]) says(page, `${cable} m`);
  says(tool, `furnace uses ${oven} blocks`);
  says(post, `within ${reach} m of a deck and ${cable} m`);
  fact(post, "Home cable to nearest deck", reach, "m");
  fact(post, "Transfer limit", value("HomePower", "CableKW"), "kW");
  const keep = value("HomePower", "Keep") * 100;
  fact(post, "Home bank protected", keep, "%");
  fact(furnace, "Battery reserve", keep, "%");
  says(furnace, `last ${keep}%`, `within ${value("OreBox", "Tipping")} m`);
  const capacity = value("HomePower", "Battery");
  fact(battery, "Capacity", capacity, "kWh");
  fact(battery, "Charge efficiency", 100 * value("HomePower", "Efficiency"), "%");
  fact(battery, "Maximum discharge", value("HomePower", "BatteryKW"), "kW");
  says(battery, `0.6 kW shortfall lasts ${capacity / 0.6} hours`);
  fact(dock, "Each full cell", value("FuelCell", "Capacity"), "kWh");
  fact(air, "Filling", value("HomePower", "FillKW"), "kW");
  fact(air, "Target pressure", value("HomeAir", "Standard"), "kPa");
  fact(air, "Full power, sealed room", value("HomeAir", "Comfort"), "°C");
  const ample = value("OutsideAir", "Least") + value("OutsideAir", /Ample=Least\+(\d+)/);
  fact(
    air,
    "One empty cell to breathable",
    `≈${Math.ceil(Math.max(ample / value("HomeAir", "FillOxygen"), value("OutsideAir", "Bends") / value("HomeAir", "FillPressure")))}`,
    "s",
  );
  for (const page of [wind, solar]) fact(page, "Ground cable", reach, "m");
  fact(solar, "Collector", value("HomeSources", "Area"), "m²");
  fact(solar, "Folds flat above", value("HomeSources", "Stow"), "m/s");
  fact(wind, "Starts at", value("HomeSources", "Cut"), "m/s");
  fact(wind, "Maximum", value("HomeSources", "Rated"), "kW");
  fact(wind, "Spacing", value("HomeSources", "Wake"), "m");
  says(
    wind,
    `Above ${value("HomeSources", "Brake")} m/s`,
    `below ${value("HomeSources", "Release")} m/s`,
  );
  for (const [page, kind] of [
    [solar, "Solar"],
    [battery, "Battery"],
    [wind, "Turbine"],
    [dock, "Dock"],
  ] as const) {
    for (const [id, n] of fittingCost(kind).bars)
      fact(page, `${id[0].toUpperCase() + id.slice(1)} included`, n, "kg");
  }

  const kg = value("Substance", "LumpKg");
  const dig = value("GroundTool", "Range");
  const beat = value("OreBox", "Beat");
  const box = value("OreBox", "Reach");
  fact(ore, "One lump", kg, "kg");
  fact(ore, "A full ore box", value("OreBox", "Most") * kg, "kg of ore");
  fact(ore, "Reach of the hand scanner", value("LifeDetector", "IdentificationRange"), "m");
  fact(ore, "Fresh ore audible within", value("CellarerAudio", /if\(d>=(\d+)\) return/), "m");
  fact(
    ore,
    "Cellarer chimney scan range",
    value("ColonyCellarer", /distance=Min\(limit,(\d+)\)/),
    "m",
  );
  const [steps, start, step] = find(
    cs("ColonyCellarer"),
    /for\(int i=0;i<=(\d+);i\+\+\)\s*\{\s*float depth=(\d+)\+i\*([.\d]+)f/,
  ).map(number);
  fact(ore, "Depth sampled by Cellarers", `${start} to ${start + steps * step}`, "m");
  says(
    ore,
    `over ${value("Burden", "Free")} kg`,
    `after ${words[value("OreSweep", "GlowSeconds")]} seconds`,
  );
  says(
    ore,
    `clears after ${words[value("Messages", /NotifyVisible\(text,(\d+)\)/)]} seconds`,
    `within ${Math.sqrt(value("Strata", /double best=([\d.]+);\s*foreach\(var body in aimed\)/)).toFixed(0)} m of your aim`,
  );
  const pit = Math.floor(value("Leap", /reach=Mathf.Clamp\(([\d.]+)f-lifted/));
  for (const page of [first, hose]) says(page, `pit up to ${pit} m deep`);
  says(
    hose,
    `${100 * value("GroundHand", /belowLip=.*feet.y>([.\d]+);/)} cm below`,
    `cut wall up to ${value("GroundHand", /Raycast\(eye.position,eye.forward,out var face,(\d+),/)} m away`,
  );
  const bay = find(cs("JourneyStart"), /Start\[\] bay=\{([\s\S]*?)\};/)[0];
  const distances = [...bay.matchAll(/\((-?\d+),(-?\d+)\)\)/g)].map(
    ([, x, z]) => Math.round(Math.hypot(+x, +z) / 100) * 100,
  );
  for (const page of [first, ore])
    says(
      page,
      `${dig} m of the Graphite`,
      `within ${box} m`,
      `${Math.min(...distances)} to ${Math.max(...distances)} m`,
    );
  says(
    first,
    `Within ${value("QuestWindow", "ApproachReach")} m the mark`,
    `Step within ${hand} m and aim`,
    `${value("Items", /OilCapacity => (\d+)\*/)} L Oil canister`,
    `seep within ${value("GroundHand", /hit.distance>([.\d]+)f/)} m`,
  );
  for (const page of [ore, hose])
    fact(page, "Continuous digging in ore", `about ${Math.round((60 * kg) / beat)}`, "kg/min");
  fact(hose, "Reach", dig, "m");
  fact(
    hose,
    "Width, set with the wheel",
    `${2 * value("GroundTool", "Least")} to ${2 * value("GroundTool", "Most")}`,
    "m",
  );
  fact(hose, "Canister", value("GroundTool", "Full"), "m³");
  fact(hose, "Deepest cut", value("GroundTool", "Deepest"), "m");
  const tools = ["Mover", "Detector", "Monocular"];
  const mass = tools.reduce(
    (total, id) => total + value("Items", new RegExp(`new\\("${itemName(id)}".*?,1,([.\\d]+)f\\)`)),
    0,
  );
  says(hose, `weigh ${mass.toFixed(1)} kg`);
  const modes = find(cs("HandsTools"), /enum ToolMode \{ ([^}]+) \}/)[0].split(", ");
  for (const [i, direction] of ["Up", "Right", "Left"].entries())
    fact(tool, direction, modes[i], itemName(tools[i]));
  const [minimum, gap] = find(
    cs("Hands"),
    /CanResume\([^)]*minimum=([.\d]+)f\) =>\s*worked>=minimum && Time.time-lastHeld<=([.\d]+)f/,
  ).map(number);
  const fraction = (n: number) => ({ 4: "quarter", 10: "tenth" })[1 / n] ?? n;
  says(tool, `first ${fraction(minimum)} of a second`, `up to a ${fraction(gap)} of a second`);
  for (const id of ["Iron", "Graphite", "Quartz", "Copper"]) {
    const name = find(cs("Ore"), new RegExp(`new\\(Matter\\.${id},"([^"]+)"`))[0];
    says(ore, `${id} (${name})`);
  }
  const kw = value("Maker", "KW");
  fact(furnace, "Maximum draw", kw, "kW");
  fact(furnace, "Delivery per furnace", 1, `bar every ${value("Maker", "Interval")} s`);
  fact(furnace, "Large printer at idle", value("HomePower", "PanelKW") * 1000, "W");
  says(furnace, `out of ${kw} kW`);
  for (const [input, output] of [
    ["Iron", "Steel"],
    ["Quartz", "Glass"],
    ["Copper", "Wire"],
  ]) {
    const energy = value(
      "Substance",
      new RegExp(`new\\(Substance\\.${output},Matter\\.${input},[.\\d]+f?,([.\\d]+)f`),
    );
    fact(furnace, `${output} from ${input.toLowerCase()}`, energy, "kWh per melt");
  }
  const share = value("Substance", /Matter.Iron,[^\n]*new Part\(Matter.Graphite,([.\d]+)f/);
  says(furnace, `one lump of Graphite for every ${words[1 / share]} lumps of Iron`);
  says(
    first,
    `Gather ${words[1 / share]} (${kg / share} kg)`,
    `a ${fraction(share)} of a lump of Graphite`,
  );

  // Print.Seconds sums only bars. The separate block cost does not add time.
  const seconds = value("Substance", "Bar");
  const recipes = find(cs("Substance"), /Print\[\] Table\s*=\s*\{([\s\S]*?)\};/)[0];
  const toolRows = recipes.replace(/Named\("(\w+)"\)/g, "Tool.$1");
  const rows = [...toolRows.matchAll(/new\(Tool\.(\w+),[.\d]+f,([^\n]+)\)/g)];
  function costOf(id: string) {
    const row = rows.find((r) => r[1] === id);
    if (!row) throw Error(`Missing Print.Table row for ${id}`);
    return [...row[2].matchAll(/\(Substance\.(\w+),(\d+)\)/g)].map(
      ([, kind, count]) => [kind, +count] as const,
    );
  }
  const duration = (id: string) => seconds * costOf(id).reduce((total, [, n]) => total + n, 0);
  for (const [, id] of rows) {
    const name =
      id === "Grip"
        ? find(cs("Substance"), /Name => Makes==Tool.Grip\?"([^"]+)"/)[0]
        : itemName(id);
    const label = id.endsWith("Suit") ? `${name} (home only)` : name;
    const recipe = prints.find((p) => p.name === label);
    compare(`Printer / ${label}`, JSON.stringify(recipe?.cost), JSON.stringify(costOf(id)));
    if (id.endsWith("Suit")) fact(furnace, `${name} at full power`, duration(id), "s");
  }
  const fittings = [...recipes.matchAll(/new\(HomeKind\.(\w+),/g)];
  compare("Printer / number of recipes checked", rows.length + fittings.length, prints.length);
  find(cs("Substance"), /RefillOil => Pool.Density\(Pool.Oil\);/);
  compare(
    "Printer / foam refill oil (g)",
    prints.find((p) => p.name === itemName("FoamCharge"))?.oilGrams,
    value("Pools", /kind==Oil \? (\d+)/),
  );
  for (const [, kind] of fittings) {
    const label = find(cs("HomeShape"), new RegExp(`HomeKind\\.${kind}=>"([^"]+)"`))[0];
    const recipe = prints.find((p) => p.name === label);
    const price = fittingCost(kind);
    const bars = price.bars.map(([id, n]) => [id[0].toUpperCase() + id.slice(1), n]);
    compare(
      `Printer / ${label}`,
      recipe && JSON.stringify([recipe.blocks, ...recipe.cost]),
      JSON.stringify([price.blocks, ...bars]),
    );
  }
  const materials = (id: string) =>
    costOf(id)
      .map(([what, n]) => `${n} ${what.toLowerCase()}`)
      .join(" and ");
  says(
    tool,
    `take ${materials("Builder")} to the ship printer`,
    `multi-tool and ${words[costOf("Grip")[0][1]]} steel bar`,
  );
  says(hose, `${materials("Mover")} in about ${duration("Mover")} seconds`);
  const parts = (id: string) => costOf(id).map(([what, n]) => `${words[n]} ${what.toLowerCase()}`);
  const [steel, glass, wire] = parts("Lamp");
  says(
    first,
    `${steel} bar for the Hand lamp`,
    `${glass} and ${wire}`,
    `${parts("Box")[0]} bars and ${parts("Box")[1]}`,
    `Collect ${parts("Canister")[0]} bars`,
  );
  const tank = fittingCost("OilTank"),
    table = fittingCost("Table"),
    chair = fittingCost("Chair");
  says(
    first,
    `tank costs ${tank.blocks} blocks and ${words[tank.bars[0][1]]} steel bars`,
    `Table for ${words[table.bars[0][1]]} bars and ${words[table.blocks]} blocks`,
    `Chair for ${words[chair.bars[0][1]]} bar and ${words[chair.blocks]} blocks`,
  );

  // Belt indices are zero based. The first branch of LoadBelt is New journey.
  for (const [id, name] of [
    ["Grip", "multi-tool"],
    ["Builder", "Builder"],
    ["Kit", "building crate"],
    ["Cartridge", "spare air"],
  ]) {
    const [journey, creative] = find(
      cs("Inventory"),
      new RegExp(`Slots\\[poor\\?(\\d+):(\\d+)\\]=ItemStack.Of\\(Tool\\.${id}\\)`),
    ).map((n) => number(n) + 1);
    says(flight, `${name} on ${journey}`);
    if (id === "Kit") {
      says(first, `Press ${journey} or use the button`);
      says(shelter, `crate with ${journey} in a new journey or ${creative} in Creative`);
    }
    if (id === "Grip") says(first, `multi-tool with ${journey} or`);
    if (id === "Builder") {
      says(tool, `Press ${journey} in New journey or ${creative} in Creative`);
      says(home, `Builder with ${journey} in New journey or ${creative} in Creative`);
    }
  }
  const key = (id: string) => find(cs("KeyMap"), new RegExp(`"${id}","[^"]+",Key\\.(\\w+)`))[0];
  const button = (act: string, context: string) => {
    const code = find(
      cs("Hands"),
      new RegExp(`new\\(Act\\.${act},[^,]*Ctx\\.${context}\\b[^,]*,Btn\\.(\\w+)`),
    )[0];
    return ["Up", "Down", "Left", "Right"].includes(code) ? `D-pad ${code.toLowerCase()}` : code;
  };
  const pair = (id: string, act: string, ctx: string) => `${key(id)} or ${button(act, ctx)}`;
  says(
    first,
    `When you see “Open”, tap ${pair("foot.use", "Use", "Foot")}`,
    `press ${pair("foot.hose", "Even", "Earth")}`,
    `left mouse button or ${button("Dig", "Earth")}`,
    `press ${button("Place", "Kit")} to place the whole shelter`,
    `press ${pair("foot.pack", "Pack", "Feet")} to open your pack`,
    `press ${button("Send", "Pack")} to move it to “Ore in”`,
    `Open Quests with ${key("all.quests")}`,
  );
  says(
    tool,
    `hold the ${key("foot.tools") === "Backquote" ? "backtick" : key("foot.tools")} key`,
    `hold ${button("Tools", "Feet")} and point`,
    `Builder with ${button("NextTool", "Foot")}`,
    `right mouse button or ${button("Inspect", "Foot")}`,
  );
  says(home, `Hold ${key("foot.parts")} and scroll`, `Hold ${key("foot.use")} to close the frames`);
  says(
    flight,
    `hold ${pair("foot.parts", "Parts", "Build")} for parts`,
    `press ${key("all.outside")} to see the ship`,
    `within ${value("CrewParty", "BoardingRange")} m of each other`,
    `Below ${value("Avionics", /flying && game.Local.Clearance<(\d+)\) Primary\(-47,"AGL"/)} m in flight`,
    `within ${value("GroundKeep", /Clearance<=(\d+)/)} m of the ground and flying at ${value("GroundKeep", /Velocity.sqrMagnitude<=(\d+)\*/)} m/s`,
  );
  says(
    swift,
    `press ${pair("ship.stand", "Leave", "Flight")} to stand`,
    `Press ${pair("ship.gear", "Gear", "Flight")} to lower`,
    `Hold only ${pair("ship.sink", "Sink", "Helm")}`,
    `tap ${pair("ship.brake", "Brake", "Flight")} once`,
    `Brake with ${key("ship.hover")}`,
    `Press ${key("ship.level")} to level`,
    `press ${key("ship.cruise")} and release`,
    `Hold ${key("all.scan")} to see through`,
    `Press ${key("ship.rollRight")} again to roll right`,
  );
  says(
    ore,
    `press ${key("ship.scanMode")} to switch`,
    `press ${key("ship.pulse")}`,
    `Start the engines with ${key("ship.engine")}`,
  );
  says(
    first,
    `engines with ${pair("ship.engine", "Engine", "Flight")}`,
    `Hold ${pair("ship.rise", "Rise", "Helm")} to lift off`,
  );
  // Order is deliberately different from the saved enum. Allow explanatory
  // sections between quests, but require each title in sequence.
  const order = find(cs("JourneyQuests"), /Quest\[\] Route=\{([^}]+)\}/)[0];
  const names = find(cs("JourneyQuests"), /Name\(Quest quest\) => quest switch\s*\{([^}]+)\}/)[0];
  const titles = new Map(
    [...names.matchAll(/Quest\.(\w+)\s*=>\s*"([^"]+)"/g)].map((m) => [m[1], m[2]]),
  );
  const headings = first.sections.map((s) => s.heading);
  // Reserved outings enter the guide when their cards become available.
  const hidden = new Set(
    [...cs("JourneyQuests").matchAll(/Quest\.(\w+)\s*=>\s*false/g)].map((m) => m[1]),
  );
  const route = order
    .split(",")
    .map((q) => q.trim().slice("Quest.".length))
    .filter((q) => !hidden.has(q))
    .map((q) => titles.get(q));
  compare(
    "Getting started / quest order",
    headings.filter((h) => route.includes(h)).join(" → "),
    route.join(" → "),
  );
  const melt = first.sections.find((s) => s.heading === titles.get("Steel"))?.body ?? "";
  const stepsInOrder = [
    "Ore in",
    "Close the furnace window",
    "glass above the pot",
    "Reopen the furnace",
    "take steel",
  ];
  compare(
    "First steel / tray and furnace glass",
    stepsInOrder
      .filter((s) => melt.includes(s))
      .sort((a, b) => melt.indexOf(a) - melt.indexOf(b))
      .join(" → "),
    stepsInOrder.join(" → "),
  );
  find(cs("HomeFire"), /glass\?\$"\{BatchSeconds\(state\)\} s left"/);
  const wait = words[value("QuestWindow", /QuestResultUntil=Time.unscaledTime\+(\d+)/)];
  says(first, `${wait[0].toUpperCase() + wait.slice(1)} seconds later`);
  says(tool, `within ${value("CrewReplica", /new CrewHose\(c,g\),(\d+)\)/)} m of a crewmate`);
  const choices = find(cs("HomeCraft"), /Choices=\{([^}]+)\}/)[0].match(/HomeKind\.\w+/g);
  compare(
    "Craft / first two tiles",
    choices?.slice(0, 2).join(", "),
    "HomeKind.Furnace, HomeKind.PowerPost",
  );
  says(post, "second tile in the top row");
  for (const [file, page, labels] of [
    ["QuestWindow", first, ["Shelter socket", "Power cable"]],
    ["PlaceMarks", first, ["Ship socket"]],
    [
      "HomeBoard",
      post,
      ["Take the power cable", "Connect the power cable", "Let the ship charge your home"],
    ],
    ["HeldTools", home, ["STEP OUTSIDE TO BUILD"]],
    ["Inventory", tool, ["Combine three tools"]],
    ["Crafting", first, ["Open the printer"]],
    [
      "MakerDisplay",
      furnace,
      ["Ore in", "Bars out", "Printing", "Take", "Waits for power", "Make room in Bars out"],
    ],
    ["HomeFire", furnace, ["No power"]],
    ["MakerDisplay", tool, ["Upgrade multi-tool"]],
  ] as const) {
    for (const label of labels)
      compare(
        `${page.name} / ${file}.cs / ${label}`,
        prose(page).includes(label) ? label : undefined,
        cs(file).includes(label) ? label : "(removed)",
      );
  }

  const [tilt, drift] = find(
    cs("DebrisField"),
    /Angle\(pose,level\)>(\d+) \? "TOO STEEP[^;]*?drift.magnitude>=(\d+)/,
  );
  says(flight, `more than ${tilt}°`, `touch down below ${drift} m/s`);
  find(cs("Expedition"), /AtParkedDoor\(ray,ReachFor\(Use.Parked\)\)/);
  says(flight, `other ship’s door from within ${hand} m`);
  const sockets = (part: string) =>
    value("HomeLedger", new RegExp(`HomeKind\\.${part} && HomeShape.Socket.*?taken\\|=(\\d+)<<n`))
      .toString(2)
      .replaceAll("0", "").length;
  fact(shelter, "Door socket", sockets("FieldDoor"), "fuel cell");
  fact(dock, "Sockets", sockets("Dock"), "cells");
  find(
    cs("HomeLedger"),
    /HomeKind.Panel or HomeKind.PowerPost && site.Has\(edit.Kind\)\) no=HomeRefusal.Single/,
  );
  fact(panel, "Limit", 1, "per home");
  says(post, "A home takes one post");
  find(cs("HomeBoard"), /HomeLever.Off=>HomeLever.ToShip, _=>HomeLever.FromShip/);
  for (const page of [furnace, post]) says(page, "twice from off or once");
  const period = find(cs("HomeBuild"), /kW (average over [^"]+)"/)[0];
  find(cs("HomeSources"), /SolarSystem.DayOf\(at.World\)\/Samples/);
  for (const page of [wind, solar]) says(page, period);
  const leaves = value("HomeSources", /kind==HomeKind.SolarArray\?(\d+):1/);
  says(solar, `as much power as ${leaves === 20 ? "twenty" : leaves} single panels`);
  const watts = value("HomePower", "PanelKW") * 1000;
  fact(panel, "Draw", watts, "W");
  fact(room, "Wall thermometer", watts, "W");
  fact(room, "Heater or cooler power limit", value("HomeAir", "MaxKW"), "kW");
  fact(
    room,
    "Cold warning threshold",
    value("HomeAir", /Limit => Target-(\d+)/),
    "°C below target",
  );
  fact(room, "Highest target", value("HomeAir", "MaxTarget"), "°C");
  fact(room, "Cooling forecast", value("HomeAir", "Horizon") / 60, "min");
  fact(room, "Bare frame", value("HomeShape", "FrameKg"), "kg steel");
  const frameBars = value("HomeShape", /const int Fittings=(\d+)/);
  fact(room, "Door beyond the frame", frameBars, "kg steel");
  fact(room, "Window beyond the frame", frameBars, "kg glass");
  for (const part of ["Deck", "Wall", "Window", "Door", "Roof", "Steps"])
    fact(room, part, cost(part), "kg");
  const density = value("Pools", /kind==Oil \? (\d+)/);
  fact(oilTank, "Oil per litre", format(density), "g");
  fact(oilTank, "Oil when full", format(density * value("HomeShape", /OilLimit => (\d+)\*/)), "g");
  fact(oilTank, "Reach from inlet", value("HeldTools", "TankReach"), "m");

  if (process.env.FIRST_HOURS)
    console.log(
      report.join("\n"),
      `\n${report.length - differences.length} matches, ${differences.length} differences`,
    );
  expect(differences).toEqual([]);
});
