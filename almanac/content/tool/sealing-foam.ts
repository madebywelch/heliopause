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
    "fit hull plate steel hull tear",
    "repair holes",
    "hissing",
    "air leak",
    "Loch",
    "Rumpf",
    "repariere",
  ],
  since: "0080",
  changed: "0248",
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
      // Runtime/HullPuncture.cs, HullDamage.cs (UpdateVent), DamageSurvey.cs, FieldCasting.cs and HeldTools.cs.
      heading: "A silent hole in the hull",
      body: "Look for daylight through torn metal. On Vesper a hole goes quiet when cabin and outside pressure match. Hold O and check the hole count. “No flow” means the hole is still open. Climb into thinner air and the hiss can return. Use the white can with the blue gauge. Spray the hole and check that the count drops. For torn metal on your own ship, you can also print a Hull plate from 4 steel. Carry it in your pack, stand within 2.45 m and press F at Fit hull plate. Each tear takes one plate. Plates won’t fit windows or hatches.",
      picture: {
        src: "/tool-foam.webp",
        alt: "A gloved hand holds the foam gun with its blue gauge facing the pilot.",
      },
    },
    {
      heading: "Fill and use a can",
      body: "No oil? Print a full can from 1 steel and 2 carbon. Hold E at a foam socket at home or aboard to refill it. To top up the ship’s reserve, print a foam refill from 2 carbon and 830 g of oil (1 L). Fill a canister at the black seep and leave it in your pack or ship stores. A full canister makes 20 refills. Stow the gun and press E at the ship’s socket to insert the refill. Real polyurethane foam uses chemicals made from petroleum.",
      picture: {
        src: "/foam-spray.webp",
        alt: "A can sprays a red jet of foam at a cabin door with lumps in red, blue and green.",
      },
    },
    {
      heading: "Patch a wall",
      body: "Flying stones, a ship crash or a tornado on Ochre can tear a wall. Air escapes even without power. Follow the hiss to the split. Spray the centre of the panel from either side for about a second. The hiss stops and a patch stays on the wall. Foam starts blue. Press T to cycle through coral, green, cream and back to blue. Wait a minute before standing on a step you spray. Foam holds doors, drawers and cases until something tears it. Dig away the ground below and it settles into the hole.",
      picture: {
        src: "/foam-glass.webp",
        alt: "Lumps of coloured foam stick to a windscreen in front of tall trees.",
      },
    },
  ],
};
