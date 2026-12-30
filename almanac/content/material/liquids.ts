import { omitted } from "../../lib/game";
import { wells } from "../../lib/ground";
import { round } from "../../lib/source";
// Facts: lib/ground.ts, from Pools.cs and WellState.cs. Steps: docs/flight-guide.md, Drilling.cs
// (level ground, 3,000 m), FreightEconomy.cs (ship services).
// Runtime/FreightBoard.cs.
export default {
  name: "Oil and brine",
  keywords: ["fluids", "petroleum", "oil canister", "salt water"],
  since: "0119",
  changed: "0247",
  related: ["turnstone", "wells", "ores", "vesper", "ochre"],
  summary: "Light oil lies in Vesper’s basins and lithium brine beneath Ochre’s low salt flats.",
  action: "Collect oil by hand at the first seep or drill for either liquid in Turnstone.",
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
      // Runtime/Drilling.cs (Starter, Seep), Shore/Lodes.hlsl (SeepFilm).
      // Runtime/Footfalls.cs (Release).
      heading: "The first oil seep",
      body: "On Vesper, look beside your first landing spot for black oil bubbling between the stones. Step in it and your boots squelch. The sticky sound fades over three more steps. Shallow water or a ladder cuts it short. The bed lies under the landing spot itself. As Turnstone pumps oil out of the bed, the wet patch shrinks.",
      picture: {
        src: "/oil-seep.webp",
        alt: "A black slick spreads among grey stones beside the ship’s landing foot on Vesper.",
      },
    },
    {
      // Runtime/Substance.cs (Print.Table), Items.cs (OilCapacity), GroundHand.cs (Dip), HeldTools.cs, CanSound.cs, Soundscape.cs.
      heading: "Fill an oil canister",
      body: "As captain, print an Oil canister from 3 steel aboard ship. Stand at the seep with the canister in hand. Aim at the wet centre within 2.5 m and hold the left mouse button. As oil starts to flow, the bubbles go quiet and you hear a gulp from the canister. Watch the amber gauge rise to 20 L in about 4 seconds. The oil comes from the same bed as the drill.",
      picture: {
        src: "/oil-canister.webp",
        alt: "A white canister held over black oil shows 8.5 L above a partly filled amber bar.",
      },
    },
    {
      // Runtime/Rungs.cs (NeedsStrap, Canister).
      heading: "Climb with the canister",
      body: "Walk up to the side ladder with the canister in hand. It swings onto your back as you climb, leaving both hands free for the rungs.",
      picture: {
        src: "/doors-canister.webp",
        alt: "A pilot climbs towards an open hatch with a white oil canister strapped across the pack.",
      },
    },
    {
      // Runtime/OreSweep.cs (Echo.Warning) and OreDisplay.cs.
      heading: "Find a bed",
      body: "Press N for Ore and Tab for a pulse. Rings on the left screen mark liquids. NEEDS TURNSTONE means your ship can spot the bed but cannot drill it. TOO DEEP means even Turnstone’s pipe falls short. In the Turnstone, the WELL screen also names the nearest bed within 3 km while you fly below 3,000 m.",
      picture: {
        src: "/well-reservoir.webp",
        alt: "Swift hovers over a glowing blue circle that marks a bed of light oil.",
      },
    },
    {
      // Runtime/RigSound.cs and WellState.cs.
      heading: "Drill and pump",
      body: `Land on level ground with all four feet down and press DRILL. ${wells ? `In a bed ${wells.first} m down the first oil comes after about ${round(wells.time(wells.first) / 60, 1)} minutes. ` : ""}You can hear oil rise in the sight glass before it reaches the tanks. As the bed empties, the flow slows and the pitch drops. Press RECOVER and wait for the drill to come up before you take off.`,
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
