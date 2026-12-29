import { sealing } from "../../lib/ground";
import { round } from "../../lib/source";
// Facts: lib/ground.ts, from Items.cs, FoamClump.cs, FoamPress.cs and FoamFiller.cs. Recipe:
// Substance.cs. Ground and doors: FoamYard.cs, FoamBond.cs, docs/flight-guide.md.
// Torn walls: HomeField.cs (Scour, Seal, Refresh) and HomeLedger.cs (Machines).
// Hiss and patch: HomeLeaks.cs.
export default {
  name: "Sealing foam",
  since: "0080",
  changed: "0175",
  related: ["soil-hose", "ores", "swift"],
  summary: "Sealing foam closes holes in a ship’s hull, and it sticks to nearly everything else.",
  action: "Hold O to find the leak. Hold the left button on the hole until the hiss stops.",
  facts: [
    ["One can", String(sealing.spray), "seconds of spray"],
    ["Seals", "about 6", "holes"],
    ["Dries in", round(sealing.dry), "minutes"],
    ["Ship’s supply", round(sealing.store), "cans"],
    ["Refill at the socket", round(sealing.fill), "seconds"],
  ],
  hero: {
    src: "/foam-hull.webp",
    alt: "A can sprays green foam onto a ship’s hull beside lumps of white, red and blue foam.",
  },
  sections: [
    {
      heading: "Get a can",
      body: "Print one from 1 steel and 2 carbon. When it is empty, keep it. Hold E at the foam socket aboard or at home to fill it. A foam refill from 1 aluminium and 2 carbon tops up the ship’s supply.",
      picture: {
        src: "/foam-spray.webp",
        alt: "A can sprays a red jet of foam at a cabin door with lumps in red, blue and green.",
      },
    },
    {
      heading: "Patch a wall or make a step",
      body: "On Ochre, a tornado can tear an outside wall. Air leaks out even without power. Follow the hiss to the split. Spray its centre from either side for about a second until a patch covers it. To make a step, spray a ledge, wait a minute and stand on it. Foam holds doors, drawers and cases until something tears it. Dig away the ground below and it settles into the hole. Foam starts blue. Press T to cycle through coral, green, cream and back to blue.",
      picture: {
        src: "/foam-glass.webp",
        alt: "Lumps of coloured foam stick to a windscreen in front of tall trees.",
      },
    },
  ],
};
