import { wellFact } from "../../lib/ships";
// Runtime/WellPanel.cs, TurnstoneModel.cs (Cuttings), WellState.cs and Pools.cs. Brine is 1,200 g/L.
export default {
  name: "Drilling",
  order: 12,
  since: "0119",
  changed: "0170",
  summary: "Turnstone’s rig drills and pumps through the same pipe.",
  action: "Anchor over a well, watch the tanks fill and recover the pipe before taking off.",
  related: ["turnstone", "wells", "freight"],
  hero: { src: "/drill-room.webp", alt: "Turnstone’s drill assembly inside the rig room." },
  facts: [
    ["Battery to start", "Over 1", "%"],
    wellFact("Tank volume", "Litres", "L"),
    wellFact("Liquid mass limit", "Load", "kg"),
    ["Brine at that limit", "10,000", "L"],
  ],
  sections: [
    {
      heading: "Start the pump",
      body: "Settle on all four feet over a bed. Select DRILL on WELL. The screws anchor the ship and the pipe descends. WELL names the ground it is cutting. After PRIMING, watch the load rise. STOP and RESUME work at the helm and at the console across the drill room.",
      picture: { src: "/drill-head.webp", alt: "The drive grips a length of drill pipe." },
    },
    {
      heading: "Make room in the tanks",
      keywords: ["pump back", "empty tanks", "return liquid"],
      body: "Flow slows as pressure falls. To return liquid, stop with the pipe at the bottom and select PUMP BACK. You can only replace what the bed has lost. Empty the tanks before changing liquids. Select RECOVER and wait until the rig is stowed.",
      picture: { src: "/tanks.webp", alt: "Turnstone’s liquid storage tanks." },
    },
  ],
  drawing: {
    src: "/pump.svg",
    alt: "The pipe descends to the bed. Liquid rises through it and flows into the tanks.",
    caption:
      "Oil fills the tanks by volume. Heavier brine reaches the mass limit with 4,000 L of space left.",
  },
};
