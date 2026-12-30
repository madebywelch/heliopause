import { omitted } from "../../lib/game";
import { wells } from "../../lib/ground";
import { round } from "../../lib/source";
// Facts: lib/ground.ts, from Pools.cs and WellState.cs. Steps: docs/flight-guide.md, Drilling.cs
// (level ground, 3,000 m), FreightEconomy.cs (ship services).
// Runtime/FreightBoard.cs.
export default {
  name: "Oil and brine",
  keywords: ["fluids", "petroleum", "oil canister", "salt water", "pillow tank", "suction limit"],
  since: "0119",
  changed: "0272",
  related: ["turnstone", "wells", "tripod-drill", "sealing-foam", "ores", "vesper", "ochre"],
  summary: "Light oil lies in Vesper’s basins and lithium brine beneath Ochre’s low salt flats.",
  action:
    "Fill a canister at the seep, pump shallow oil into a pillow tank or drill for either liquid in Turnstone.",
  facts: wells
    ? [
        ["Shallow oil", `${wells.oil.shallow} to ${wells.oil.deep}`, "m"],
        ["Deep oil near the seep on new flights", String(wells.prospect), "m"],
        ["Brine, depth", String(wells.brine.depth), "m"],
        ["Oil, first flow", round(wells.oil.flow), "L/s"],
        ["Brine, first flow", round(wells.brine.flow), "L/s"],
        ["Turnstone, full oil load", `${round(wells.oil.litres)} L,`, `${round(wells.oil.kg)} kg`],
        [
          "Turnstone, full brine load",
          `${round(wells.brine.litres)} L,`,
          `${round(wells.brine.kg)} kg`,
        ],
      ]
    : [omitted],
  hero: {
    src: "/turnstone.webp",
    alt: "Turnstone stands on four legs in a meadow, with an orange drill tower amidships.",
  },
  sections: [
    {
      // Runtime/Drilling.cs (Starter, Seep), Shore/Lodes.hlsl (SeepFilm).
      // Runtime/Footfalls.cs (Release).
      heading: "The first oil seep",
      body: "On Vesper, look beside your first landing spot for black oil bubbling between the stones. On foot, listen for pops within 6 m of the vent. They stop while Turnstone pumps this bed. Step in it and your boots squelch. The sticky sound fades over three more steps. Shallow water or a ladder cuts it short. The bed lies under the landing spot itself. As Turnstone pumps oil out of the bed, the wet patch shrinks.",
      picture: {
        src: "/oil-seep.webp",
        alt: "A black slick spreads among grey stones beside the ship’s landing foot on Vesper.",
      },
    },
    {
      // Runtime/Substance.cs (Print.Table), Items.cs (OilCapacity), GroundHand.cs (Dip), HeldTools.cs, CarryCasting.cs, OilCan.cs, CrewHose.cs, CanSound.cs, Soundscape.cs.
      heading: "Fill an oil canister",
      body: "As captain, print an Oil canister from 3 steel aboard ship. Guests can fill canisters here too. Hold yours at the seep. Aim at the wet centre within 2.5 m and hold the left mouse button. Watch oil climb the clear hose on your canister or a crewmate’s. The bubbles go quiet and the canister gulps. Watch the amber gauge rise to 20 L in about 4 seconds. The oil comes from the same bed as the drill.",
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
      // Runtime/GroundPump.cs (PumpTick, PumpStep).
      heading: "Pump shallow oil on Vesper",
      body: "Park within 30 m. Either pilot can run the pump and fill a canister from the same pillow tank. Drill straight down to oil with the tripod, then fold it to free the ship’s power port. Hold a canister and press E on flat ground beside the hole. Press E at the hole to lower the hose, then E at the hose to connect power. The pump draws 2 kW and knocks as it fills the pillow tank at 5 L/s. If it coughs, compare the oil depth with the suction limit. Press E at the tank to fill your canister. Empty it, then press E at the pump to unplug, again to lift the hose and once more to pack up.",
      picture: {
        src: "/tripod-head.webp",
        alt: "A drill rod enters the ground through the tripod’s white collar.",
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
      body: `Land on level ground with all four feet down and press DRILL. ${wells ? `In a bed ${wells.first} m down the first oil comes after about ${round(wells.time(wells.first) / 60, 1)} minutes. ` : ""}You can hear oil rise in the sight glass before it reaches the tanks. As the bed empties, the flow slows and the pitch drops. Turnstone can pump its load back into the bed. Press RECOVER and wait for the drill to come up before you take off.`,
      picture: {
        src: "/well-room.webp",
        alt: "Racks of drill pipe in orange frames stand around the drill, seen from its console.",
      },
    },
    {
      // Runtime/HomeBoard.cs (OilPrompt, ShowOil), CanSound.cs (Draw), HomeShape.cs (OilLimit), CrewWells.cs (TopUp).
      heading: "Store oil at home",
      body: "Build a 50 L oil tank with the Builder under Yard 6. Hold a canister at the tank. Press E to pour oil in or F to draw it out. A quiet gulp tells you oil reached the canister. Both pilots can use their canisters to top up the same tripod drill. Oil also goes into foam refills and Dray orders.",
      picture: {
        src: "/oil-tank.webp",
        alt: "A pilot tips a white canister over the red inlet of a floor tank.",
      },
    },
  ],
};
