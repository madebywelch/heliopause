import { find, number, text } from "./source";

// Ore.cs: names, minerals and worlds. Substance.cs: what the furnace and the printer make.
// Wares.cs: the two colours of a lump. ShipType.cs: how far each ship's ore pulse goes.
const ore = text("Ore");
const substance = text("Substance");
const wares = text("Wares");
const ships = text("ShipType");

// How to know it in the field, and where. Colours: Shore/Lodes.hlsl. Places: Ore.Drive,
// Strata.Sand (black sand) and Strata.cs, line 197 (platinum beside chromite).
const marks: Record<string, string> = {
  Quartz: "Pale, rust-stained ribs that stand out of the ground.",
  Copper: "Green and blue crust on brown rock, in volcanic country.",
  Iron: "Dark red rock in stripes, often a long ridge.",
  Gold: "Pale, rust-stained quartz with yellow specks, in folded hills.",
  Aluminium: "Rust-orange ground on warm, wet land below 90 m.",
  Titanium: "Black streaks on a beach, up to 4 m above the water.",
  Graphite: "Glossy dark grey layers in folded hills.",
  Zinc: "Rust-brown rock full of holes.",
  Nickel: "Dark red ground with green patches, on warm, wet land.",
  Tin: "Pale rock that glitters in the sun.",
  Lithium: "Pale rock with large crystals.",
  Silver: "Thin veins with a pink crust, where the land has split.",
  Uranium: "Yellow crust on sandy brown rock.",
  Chromite: "Thin black bands in pale grey rock.",
  Opal: "Blue-grey nodules that flash as you move, in dry basins.",
  Meteorite: "Loose, heavy black stones on flat, low ground.",
  RareEarth: "Pale rock streaked with brown. On Rime it is black, white and red.",
  Platinum: "A thin layer that lies beside chromite.",
  Diamond: "Blue-grey rock in a round patch, with red and green grains.",
};
export const planets = ["Vesper", "Ochre", "Lumen", "Rime"] as const;

const rows = [...ore.matchAll(/new\(Matter\.(\w+),"([^"]+)","([^"]+)",/g)].map(
  ([, id, name, mineral]) => ({ id, name, mineral }),
);
if (rows.length !== Object.keys(marks).length) throw Error("The game has other ores now");

const common = [
  ...find(ore, /Matter Common\([\s\S]*?\{([\s\S]*?)\};/)[0].matchAll(/=> (draw.*)/g),
].map((line) => [...line[1].matchAll(/Matter\.(\w+)/g)].map((m) => m[1]));
const share = (id: string) =>
  find(ore, new RegExp(`Matter\\.${id} => Pick\\(world,([^)]+)\\)`))[0]
    .split(",")
    .map((s) => number(s.trim()));

export type Part = { ore: string; or?: string; share: number };
export const recipes = [
  ...substance.matchAll(
    /new\(Substance\.(\w+),Matter\.(\w+),([\d.]+)f?,([\d.]+)f((?:,new Part\([^)]*\))*)\)/g,
  ),
].map(([, makes, main, bars, power, parts]) => ({
  makes,
  main,
  bars: number(bars),
  power: number(power),
  parts: [...parts.matchAll(/Matter\.(\w+),([\d.]+)f(?:,Matter\.(\w+))?/g)].map(
    ([, id, part, or]): Part => ({ ore: id, share: number(part), or }),
  ),
}));
export const lumpKg = number(find(substance, /LumpKg=(\d+)/)[0]);
export const boxLumps = number(find(text("OreBox"), /Most=(\d+)/)[0]);

const things: Record<string, string> = {
  "Tool.Lamp": "Hand lamp",
  "Tool.Cartridge": "Spare air",
  'Named("Foam")': "Sealing foam",
  'Named("FoamCharge")': "Foam refill",
  "Tool.Monocular": "Monocular",
  "Tool.Detector": "Life detector",
  "Tool.Box": "Ore box",
  "Tool.Mover": "Soil hose",
};
export const materials: Record<string, string> = {
  Steel: "Steel",
  Glass: "Glass",
  Aluminium: "Aluminium",
  Wire: "Wire",
  Carbon: "Carbon",
  Cells: "Cells",
  Circuits: "Circuits",
  Alloy: "Hard alloy",
};
export const prints = [
  ...substance.matchAll(/new\((Tool\.\w+|Named\("\w+"\)),[\d.]+f((?:,\(Substance\.\w+,\d+\))+)\)/g),
].map(([, id, cost]) => {
  if (!things[id]) throw Error(`The printer makes something new: ${id}`);
  return {
    name: things[id],
    cost: [...cost.matchAll(/Substance\.(\w+),(\d+)/g)].map(
      ([, what, count]) => [what, number(count)] as [string, number],
    ),
  };
});

export const ores = rows.map((row) => {
  const [rock, mineral] = wares
    .match(new RegExp(`Matter\\.${row.id}=>\\(0x(\\w{6}),0x(\\w{6})`))
    ?.slice(1) ?? [undefined, undefined];
  const uses = recipes.filter(
    (r) => r.main === row.id || r.parts.some((p) => p.ore === row.id || p.or === row.id),
  );
  const worlds = share(row.id).map((s, i) =>
    s === 0 ? "none" : common[i].includes(row.id) ? "common" : "some",
  );
  return {
    ...row,
    mark: marks[row.id],
    worlds,
    makes: [...new Set(uses.map((r) => materials[r.makes]))],
    colours: uses.length && rock ? [`#${rock}`, `#${mineral}`] : undefined,
  };
});
export const oreName = (id: string) => {
  const name = ores.find((o) => o.id === id)?.name;
  if (!name) throw Error(`No ore ${id}`);
  return name;
};

const ranges = [...ships.matchAll(/OreRange(?: \{get;private set;\})?=(\d+)/g)].map((m) =>
  number(m[1]),
);
export const pulse = { least: Math.min(...ranges) / 1000, most: Math.max(...ranges) / 1000 };
export const scannerReach = number(find(text("LifeDetector"), /IdentificationRange=(\d+)/)[0]);
