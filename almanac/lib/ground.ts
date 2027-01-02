import { find, number, readGame, text } from "./game";

const one = (source: string, pattern: RegExp) => number(find(source, pattern)[0]);
export const wells = readGame("wells", () => {
  const pools = text("Pools");
  const well = text("WellState");
  const [stroke, raise, feed, joint, prime] = find(
    well,
    /Stroke=([\d.]+)f, Raise=(\d+), Feed=([\d.]+)f, Joint=(\d+), Prime=(\d+)/,
  ).map(number);
  // Pools.cs: what lies where. WellState.cs: drill, pump and tank of Turnstone.
  const [brineFlow, oilFlow] = find(pools, /Rate => Kind==Brine \? (\d+) : (\d+)/).map(number);
  const [oilDensity, brineDensity] = find(pools, /kind==Oil \? (\d+) : (\d+)/).map(number);
  const [deep, shallow, spread] = find(pools, /Seed%5==0 \? (\d+) : (\d+)\+Seed%(\d+)/).map(number);
  const [first, prospect] = find(pools, /Seep \? (\d+) : Deep \? (\d+) : Seed%5/).map(number);
  const tank = one(well, /Litres=(\d+)/);
  const load = one(well, /Load=(\d+)/) / 1000;
  const liquid = (density: number, flow: number) => {
    const kg = Math.min(tank * density * 0.001, load);
    return { density, flow: flow / density, litres: Math.round((kg / density) * 1000), kg };
  };
  const wells = {
    oil: { ...liquid(oilDensity, oilFlow), shallow, deep: shallow + spread - 1, tooDeep: deep },
    brine: {
      ...liquid(brineDensity, brineFlow),
      depth: one(pools, /Kind==Brine \? (\d+) : Seep/),
    },
    first,
    prospect,
    reach: one(well, /Reach=(\d+)/),
    // Seconds from DRILL to the first liquid. WellState.cs, Bottom.
    time: (depth: number) => {
      const mm = depth * 1000 + 1620;
      const rods = Math.floor((mm - 1) / (stroke * 1000));
      return raise + rods * feed + joint + (mm / 1000 / stroke - rods) * (feed - joint) + prime;
    },
  };

  return wells;
});
// GroundPump.cs: what the pillow tank holds and how fast the oil pump fills it.
export const pump = readGame("oil pump", () => {
  const source = text("GroundPump");
  const [grams, flow] = find(source, /Capacity=(\d+), Litres=(\d+);/).map(number);
  const density = one(text("Pools"), /kind==Oil \? (\d+) :/);
  const litres = grams / density;
  return { litres, flow, kw: one(source, /KW=([.\d]+)/), minutes: litres / flow / 60 };
});
export const hose = readGame("hose", () => {
  const tool = text("GroundTool");
  const hand = text("GroundHand");
  // GroundTool.cs, GroundHand.cs, GroundJudge.cs and GroundField.cs: the soil hose.
  const [soil, rock] = find(hand, /Speed\(float radius\) => Mathf\.Lerp\(([.\d]+)f,([.\d]+)f/).map(
    number,
  );
  const [open, slow] = find(hand, /Opening => Mathf\.Lerp\(([.\d]+)f,([.\d]+)f/).map(number);
  const pace = one(hand, /Opening\*([.\d]+)f/);
  const radius = one(hand, /Way=([.\d]+)/);
  const hose = {
    passageWidth: 2 * radius,
    passageHeight: radius * one(text("GroundField"), /Tall=([.\d]+)f/),
    reach: one(tool, /Range=(\d+)/),
    holds: one(tool, /Full=(\d+)/),
    deepest: one(tool, /Deepest=(\d+)/),
    narrow: 2 * one(tool, /Least=([.\d]+)f/),
    wide: 2 * one(tool, /Most=([.\d]+)f/),
    swell: one(text("GroundJudge"), /Bulk=([.\d]+)f/),
    heap: (one(text("GroundField"), /Heap=([.\d]+)f/) * 180) / Math.PI,
    // Round cuts use Rate. Level passages still use Opening and Pace.
    digging: find(hand, /_=>Mathf\.Lerp\(([.\d]+)f,([.\d]+)f,hardness/).map(number),
    firm: one(hand, /Layer\.Firm=>([.\d]+)f/),
    dense: one(hand, /Layer\.Dense=>([.\d]+)f/),
    rockSlower: soil / rock,
    walk: [open * pace, slow * pace],
    fell: one(hand, /const float FellTime=([.\d]+)f/),
  };

  return hose;
});
export const sealing = readGame("sealing", () => {
  const foam = text("FoamClump");
  const press = text("FoamPress");
  // Items.cs, FoamClump.cs, FoamPress.cs and FoamFiller.cs: sealing foam.
  const dry = one(foam, /Dry=(\d+)/) / 60;
  const sealing = {
    spray: one(text("Items"), /Can=(\d+)/),
    dry,
    firm: one(press, /Cold\?\d+:(\d+)/) / 60,
    bears: one(press, /Age<([.\d]+)f\*Dry/) * dry,
    store: one(text("FoamFiller"), /Full=(\d+)/),
    fill: one(text("FoamFiller"), /Pour=(\d+)/),
  };

  return sealing;
});
export const ranges = readGame("ranges", () => {
  // PlantLine.cs, Wickwood.cs, Stovecushion.cs, Raintripe.cs: where the cold and the heat
  // take the plants. Each row runs from nothing to full and back to nothing, in °C.
  const line = text("PlantLine");
  const [treesEnd, treesFull, fernsEnd, fernsFull, turfEnd, turfFull] = find(
    line,
    /TreesEnd=(\S+), TreesFull=(\S+), FernsEnd=(\S+), FernsFull=(\S+), TurfEnd=(\S+), TurfFull=(\S+);/,
  ).map(number);
  const band = (source: string, pattern: RegExp) =>
    find(source, pattern).map(number) as [number, number, number, number];
  const rain = find(text("Raintripe"), /mean>=(\d+) \|\| mean<=(-\d+)/).map(number);
  const open_ = Number.POSITIVE_INFINITY;
  const ranges: Record<string, [string, [number, number, number, number]][]> = {
    "vesper-plants": [
      ["Tidewillow", [treesEnd, treesFull, open_, open_]],
      ["Rainfern, Lantern Mat", [fernsEnd, fernsFull, open_, open_]],
      ["Ribbon Sedge", [turfEnd, turfFull, open_, open_]],
    ],
    "lumen-plants": [
      [
        "Wickwood",
        band(
          text("Wickwood"),
          /temperate=SnowReading\.Rise\((\d+),(\d+),mean\)\*\(1-SnowReading\.Rise\((\d+),(\d+)/,
        ),
      ],
      [
        "Stovecushion",
        band(
          text("Stovecushion"),
          /belt=SnowReading\.Rise\((-\d+),(-\d+),mean\)\*\(1-SnowReading\.Rise\((\d+),(\d+)/,
        ),
      ],
      [
        "Duskmantle",
        band(line, /Mantle\(float mean\) => Rise\((-\d+),(-\d+),mean\)\*\(1-Rise\((\d+),(\d+)/),
      ],
      ["Raintripe", [rain[1], -3, 15, rain[0]]],
    ],
  };
  return ranges;
});
