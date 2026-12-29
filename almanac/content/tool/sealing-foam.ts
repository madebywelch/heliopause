import { omitted } from "../../lib/game";
import { sealing } from "../../lib/ground";
import { round } from "../../lib/source";
// Facts: lib/ground.ts, from Items.cs, FoamClump.cs, FoamPress.cs and FoamFiller.cs. Recipe:
// Substance.cs. Ground and doors: FoamYard.cs, FoamBond.cs, docs/flight-guide.md.
// Runtime/HomeField.cs (Scour, Seal, Mend), HomeLedger.cs (Machines), HomeLeaks.cs, HullSweep.cs, CrashPlume.cs.
export default {
  name: "Sealing foam",
  keywords: [
    "foam gun",
    "patch hull",
    "repair holes",
    "hissing",
    "air leak",
    "Loch",
    "Rumpf",
    "repariere",
  ],
  since: "0080",
  changed: "0238",
  related: ["soil-hose", "ores", "swift", "room", "ochre"],
  summary: "Sealing foam stops air leaks in ships, homes and shelters.",
  action:
    "Aboard ship, hold O to find the leak. Aim at the hole and hold the left button to spray sealing foam.",
  facts: sealing
    ? [
        ["One can", String(sealing.spray), "seconds of spray"],
        ["Seals", "about 6", "holes"],
        ["Dries in", round(sealing.dry), "minutes"],
        ["Ship’s supply", round(sealing.store), "cans"],
        ["Refill at the socket", round(sealing.fill), "seconds"],
      ]
    : [omitted],
  hero: {
    src: "/foam-hull.webp",
    alt: "A can sprays green foam onto a ship’s hull beside lumps of white, red and blue foam.",
  },
  sections: [
    {
      // Runtime/HullDamage.cs (UpdateVent), DamageSurvey.cs, FieldCasting.cs and HeldTools.cs.
      heading: "A silent hole in the hull",
      body: "On Vesper a hole goes quiet when cabin and outside pressure match. Hold O and check the hole count. “No flow” means the hole is still open. Climb into thinner air and the hiss can return. Use the white can with the blue gauge. Spray the hole and check that the count drops.",
      picture: {
        src: "/tool-foam.webp",
        alt: "A gloved hand holds the foam gun with its blue gauge facing the pilot.",
      },
    },
    {
      heading: "Fill and use a can",
      body: "Print a can from 1 steel and 2 carbon. Hold E at a foam socket aboard or at home to refill it. A foam refill from 1 aluminium and 2 carbon tops up the ship’s supply. Spray a step and wait a minute before standing on it. Foam also holds doors, drawers and cases until something tears it. Dig away the ground below and it settles into the hole.",
      picture: {
        src: "/foam-spray.webp",
        alt: "A can sprays a red jet of foam at a cabin door with lumps in red, blue and green.",
      },
    },
    {
      heading: "Patch a wall",
      body: "Flying stones, a ship crash or a tornado on Ochre can tear a wall. Air escapes even without power. Follow the hiss to the split. Spray the centre of the panel from either side for about a second. The hiss stops and a patch stays on the wall. Foam starts blue. Press T to cycle through coral, green, cream and back to blue.",
      picture: {
        src: "/foam-glass.webp",
        alt: "Lumps of coloured foam stick to a windscreen in front of tall trees.",
      },
    },
  ],
};
