import { omitted } from "../../lib/game";
import { wells } from "../../lib/ground";
import { round } from "../../lib/source";
// Facts: lib/ground.ts, from Pools.cs and WellState.cs. Steps: docs/flight-guide.md, Drilling.cs
// (level ground, 3,000 m), FreightEconomy.cs (ship services).
// Runtime/FreightBoard.cs.
export default {
  name: "Oil and brine",
  keywords: ["fluids", "petroleum", "salt water"],
  since: "0119",
  changed: "0199",
  related: ["turnstone", "wells", "ores", "vesper", "ochre"],
  summary: "Light oil lies in Vesper’s basins and lithium brine beneath Ochre’s low salt flats.",
  action: "Find a bed with the ore scanner, land the Turnstone over it and drill.",
  facts: wells
    ? [
        ["Oil, depth in reach", `${wells.oil.shallow} to ${wells.oil.deep}`, "m"],
        ["Brine, depth", String(wells.brine.depth), "m"],
        ["Oil, first flow", round(wells.oil.flow), "L/s"],
        ["Brine, first flow", round(wells.brine.flow), "L/s"],
        ["A full tank of oil", `${round(wells.oil.litres)} L,`, `${round(wells.oil.kg)} kg`],
        ["A full tank of brine", `${round(wells.brine.litres)} L,`, `${round(wells.brine.kg)} kg`],
      ]
    : [omitted],
  hero: {
    src: "/well-turnstone.webp",
    alt: "Turnstone stands on four legs in a meadow, with an orange drill tower amidships.",
  },
  sections: [
    {
      // Runtime/OreSweep.cs (Echo.Warning) and OreDisplay.cs.
      heading: "Find a bed",
      body: "Press N for Ore and Tab for a pulse. Rings on the left screen mark liquids. NEEDS TURNSTONE means your ship can spot the bed but cannot drill it. TOO DEEP means even Turnstone’s pipe falls short. In the Turnstone, the WELL screen also names the nearest bed within 3 km while you fly below 3,000 m. On Vesper your first one lies under the landing site.",
      picture: {
        src: "/well-reservoir.webp",
        alt: "Swift hovers over a glowing blue circle that marks a bed of light oil.",
      },
    },
    {
      heading: "Drill and pump",
      body: `Land on level ground with all four feet down and press DRILL. ${wells ? `In a bed ${wells.first} m down the first oil comes after about ${round(wells.time(wells.first) / 60, 1)} minutes. ` : ""}The flow gets weaker as the bed empties. Press RECOVER and wait for the drill to come up before you take off.`,
      picture: {
        src: "/well-room.webp",
        alt: "Racks of drill pipe in orange frames stand around the drill, seen from its console.",
      },
    },
    {
      heading: "What it is for",
      body: "What you pump stays in the Turnstone as weight. It can go back into the bed, but nobody buys it and no machine burns it.",
      picture: {
        src: "/well-pumping.webp",
        alt: "Turnstone stands lit in a dark meadow under heavy clouds.",
      },
    },
  ],
};
