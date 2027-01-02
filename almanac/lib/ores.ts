import { changed, find, number, readGame, SourceError, text } from "./game";
import { fittingCost, fittingName } from "./stock";

// Ore.cs: names, minerals and worlds. Substance.cs: what the furnace and the printer make.
// ShipType.cs: how far each ship's ore pulse goes.
const ore = readGame("Ore", () => text("Ore")) ?? "";
const substance = readGame("Substance", () => text("Substance")) ?? "";
const ships = readGame("ShipType", () => text("ShipType")) ?? "";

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
if (rows.length !== Object.keys(marks).length)
  changed(`Ore table changed: read ${rows.length} ores`);
for (const row of rows) if (!marks[row.id]) changed(`No field mark for ${row.id}`);

const common = readGame("ore locations", () => {
  const table = [
    ...find(ore, /Matter Common\([\s\S]*?\{([\s\S]*?)\};/)[0].matchAll(/=> (draw.*)/g),
  ].map((line) => [...line[1].matchAll(/Matter\.(\w+)/g)].map((m) => m[1]));
  if (table.length !== planets.length) throw new SourceError("Missing Ore.Common rows");
  return table;
});
const share = (id: string) =>
  find(ore, new RegExp(`Matter\\.${id} => Pick\\(world,([^)]+)\\)`))[0]
    .split(",")
    .map((s) => number(s.trim()));

export type Part = { ore: string; or?: string; share: number };
export const lumpKg = readGame("lump weight", () => number(find(substance, /LumpKg=(\d+)/)[0]));
// OreBox.cs, OreFlight sends one lump per beat while digging continuously.
export const oreRate =
  lumpKg &&
  readGame("ore collection rate", () =>
    Math.round((60 * lumpKg) / number(find(text("OreBox"), /Beat=([.\d]+)f/)[0])),
  );
export const boxLumps = readGame("ore box capacity", () =>
  number(find(text("OreBox"), /Most=(\d+)/)[0]),
);
const things: Record<string, string> = {
  "Tool.HullPlate": "Hull plate",
  "Tool.Canister": "Oil canister",
  "Tool.OilPump": "Oil pump",
  "Tool.Lamp": "Hand lamp",
  "Tool.Grip": "Upgrade multi-tool",
  "Tool.Cartridge": "Spare air",
  'Named("Foam")': "Sealing foam",
  'Named("FoamCharge")': "Foam refill",
  "Tool.Monocular": "Field monocular",
  "Tool.Detector": "Handheld life detector",
  "Tool.Box": "Ore box",
  "Tool.Tripod": "Tripod drill",
  "Tool.Builder": "Builder",
  "Tool.Mover": "Soil hose",
  "Tool.Satellite": "Satellite",
  "Tool.Strap": "Cargo strap",
  "Tool.FieldSuit": "Field suit (home only)",
  "Tool.ColdSuit": "Deep cold suit (home only)",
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
function table(kind: string) {
  const rows =
    substance.match(new RegExp(`${kind}\\[\\]\\s+Table\\s*=\\s*\\{([\\s\\S]*?)\\};`))?.[1] ?? "";
  return rows.replace(/\/\/.*/g, "").replace(/\s/g, "");
}
// Substance.cs uses Matter.Air for Keepnut charcoal, which has no ore input.
const smelts = table("Smelt").replace(/new\(Substance\.Carbon,Matter\.Air,[^)]*\)/g, "");
const printer = table("Print");

// Stuff.Table uses explicit tools. Items.table uses the numeric slot in Inventory.Tool.
export function itemName(id: string) {
  const direct = substance
    .replace(/\/\/.*/g, "")
    .match(new RegExp(`Row\\(\\s*Tool\\.${id},\\s*"([^"]+)"`))?.[1];
  if (direct) return direct;
  const slots = find(text("Inventory"), /enum Tool[^{]*\{([^}]+)\}/)[0];
  const table = find(text("Items"), /Info\[\] table\s*=\s*\{([\s\S]*?)\};/)[0];
  const names = table
    .trim()
    .split(/\n/)
    .map((row) => row.trim())
    .filter((row) => row && !row.startsWith("//"))
    .map((row) => (row === "default," ? undefined : find(row, /^new\(\s*"([^"]+)".*\),?$/)[0]));
  let index = 0;
  for (const slot of slots.split(",")) {
    const [name, value] = find(slot.trim(), /^(\w+)(?:\s*=\s*(\d+))?$/);
    if (value) index = number(value);
    const label = names[index];
    if (name === id && label) return label;
    index++;
  }
  throw new SourceError(`Missing game name for ${id}`);
}

function material(id: string) {
  if (!Object.hasOwn(materials, id)) {
    changed(`New substance: ${id}`);
    materials[id] = itemName(id);
  }
}

export const oreName = (id: string) => {
  const name = rows.find((row) => row.id === id)?.name;
  if (!name) throw new SourceError(`No ore ${id}`);
  return name;
};
export const recipes = [
  ...smelts.matchAll(
    /new\(Substance\.(\w+),Matter\.(\w+),([\d.]+)f?,([\d.]+)f((?:,newPart\([^)]*\))*)\)/g,
  ),
].flatMap(
  ([, makes, main, bars, power, ingredients]) =>
    readGame(`furnace recipe ${makes}`, () => {
      material(makes);
      oreName(main);
      const parts = ingredients
        .split(",newPart(")
        .slice(1)
        .map((ingredient): Part => {
          const [ore, share, or] = find(
            ingredient,
            /^Matter\.(\w+),([\d.]+)f(?:,Matter\.(\w+))?\)$/,
          );
          oreName(ore);
          if (or) oreName(or);
          return { ore, share: number(share), or };
        });
      return [{ makes, main, bars: number(bars), power: number(power), parts }];
    }) ?? [],
);

const printRows = [
  ...printer.matchAll(/new\((Tool\.\w+|Named\("\w+"\)),[\d.]+f((?:,\(Substance\.\w+,\d+\))+)\)/g),
];
const toolPrints = printRows.flatMap(
  ([, id, cost]) =>
    readGame(`printer recipe ${id}`, () => {
      let name = things[id];
      if (!name) {
        changed(`The printer makes something new: ${id}`);
        name = itemName(find(id, /^(?:Tool\.|Named\(")(\w+)/)[0]);
      }
      return [
        {
          name,
          blocks: 0,
          oilGrams:
            id === 'Named("FoamCharge")' ? number(find(text("Pools"), /kind==Oil \? (\d+)/)[0]) : 0,
          cost: [...cost.matchAll(/Substance\.(\w+),(\d+)/g)].map(
            ([, what, count]): [string, number] => {
              material(what);
              return [what, number(count)];
            },
          ),
        },
      ];
    }) ?? [],
);

// Substance.cs: Print(HomeKind, float) takes its blocks and bars from HomeCost.Of.
const fittingPrints = [...printer.matchAll(/new\(HomeKind\.(\w+),[\d.]+f\)/g)].flatMap(
  ([, part]) =>
    readGame(`printer recipe ${part}`, () => {
      const { blocks, bars } = fittingCost(part);
      const cost = bars.map(([what, count]): [string, number] => {
        const id = what[0].toUpperCase() + what.slice(1);
        material(id);
        return [id, count];
      });
      return [{ name: fittingName(part), blocks, cost, oilGrams: 0 }];
    }) ?? [],
);
export const prints = [...toolPrints, ...fittingPrints];

function complete(kind: string, rows: string, count: number) {
  if (count && count === rows.match(/\bnew\(/g)?.length) return true;
  changed(`${kind} table missing or incomplete, read ${count} recipes`);
  return false;
}
export const allPrints = complete("Print", printer, prints.length);
export const allRecipes = complete("Smelt", smelts, recipes.length);

// Landmark.cs: DepositSigns.Names assigns shapes in Ore.Table order, then oil and brine.
// The game draws upwards from the centre. Flip the vertical axis in the SVG.
const signs = readGame("ore signs", () => {
  const [table] = find(text("Landmark"), /class DepositSigns[\s\S]*?shapes\s*=\s*\{([\s\S]*?)\};/);
  const shapes = [...table.matchAll(/new\[\]\s*\{([^}]+)\}/g)];
  if (shapes.length !== rows.length + 2) throw new SourceError("Deposit sign count changed");
  return new Map(
    rows.map(({ id }, i) => {
      const strokes = [...shapes[i][1].matchAll(/Line\(([^)]+)\)/g)];
      if (!strokes.length) throw new SourceError(`Missing sign for ${id}`);
      return [id, strokes.map(([, points]) => `M${points}`).join("")];
    }),
  );
});

export const ores = rows.map((row) => {
  const uses = recipes.filter(
    (r) => r.main === row.id || r.parts.some((p) => p.ore === row.id || p.or === row.id),
  );
  const worlds =
    common &&
    readGame(`${row.name} locations`, () => {
      const values = share(row.id);
      if (values.length !== planets.length) throw new SourceError("Missing ore shares");
      return values.map((s, i) =>
        s === 0 ? "none" : common[i].includes(row.id) ? "common" : "some",
      );
    });
  return {
    ...row,
    mark: marks[row.id],
    worlds: worlds ?? [],
    makes: [...new Set(uses.map((r) => materials[r.makes]))],
    sign: signs?.get(row.id),
  };
});

export const pulse = readGame("ore pulse ranges", () => {
  const ranges = [...ships.matchAll(/OreRange(?: \{get;private set;\})?=(\d+)/g)].map((m) =>
    number(m[1]),
  );
  if (!ranges.length) throw new SourceError("Missing OreRange");
  return { least: Math.min(...ranges) / 1000, most: Math.max(...ranges) / 1000 };
});
export const scannerReach = readGame("scanner range", () =>
  number(find(text("LifeDetector"), /IdentificationRange=(\d+)/)[0]),
);
