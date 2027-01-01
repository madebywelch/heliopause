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
  changed: "0521",
  related: ["swift", "kestrel", "dray", "heron", "turnstone", "soil-hose", "ores", "room", "ochre"],
  summary: "Sealing foam stops air leaks in ships, homes and shelters.",
  action:
    "Take the foam gun from its holder in your ship. Hold O to find the leak, then aim at the hole and hold the left button to spray.",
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
      // Runtime/FoamFiller.cs (Aim, UseHolder, Exchange, Tick), CrewFoam.cs, FoamYard.cs (Restore).
      heading: "Take the gun and hang it back",
      // Runtime/FoamFiller.cs (Near, AtHolder, Refills).
      keywords: ["foam holder", "foam socket", "empty holder", "where is the foam gun"],
      body: "Every ship starts with a full foam gun beside its foam socket, even in Creative and older journeys. On Swift, look above the crates on the porch wall facing the helm. Stand within 1.3 m and aim at the gun or the lit socket beside the blue tube. If the socket offers a refill, aim at the gun itself. Press E or Square at “Take foam gun”. You need free hands and a free Quick access slot. Then it’s yours to carry, store or use on another ship. Aim the gun at the empty holder and tap E or Square at “Hang foam gun”. It refills from the ship’s supply. The blue tube shows how much is left.",
      picture: {
        src: "/0384-gun-holder.webp",
        alt: "Two views of Swift’s wall. On the left the foam gun hangs in its holder. On the right the holder is empty.",
      },
    },
    {
      // Runtime/Kestrel.cs (Survey), DamageSurvey.cs (DrawDamageSurvey), HullPuncture.cs (Shut).
      heading: "Check a cracked window",
      keywords: ["structural survey", "hull damage", "broken glass"],
      body: "Hold O at the helm or on foot. On foot or during a spacewalk, hold D-pad left to scan and release to stop. At the helm, open More with D-pad down and choose Hull scan. Press Circle to close it. The hull turns transparent in your current view. Follow the arrows at the edge of the screen to damage behind you. If a window has a hole, spray along the edge and check that the hole count drops. Cracks can still show around the foam.",
      picture: {
        src: "/0378-foam.webp",
        alt: "A patch of pale foam fills a gap in Swift’s windscreen. Fine cracks still run across the glass.",
      },
    },
    {
      // Runtime/AirPlan.cs (Rooms, RoomState), ShipAir.cs (Step, SimulateAir).
      heading: "Follow a hiss to a leak",
      keywords: ["air page", "AIR + H2O", "hissing", "hull breach"],
      body: "Open AIR + H2O at the helm. A red ring marks the hole. Look for LEAK beside the room name. With the outside doors and windows shut, Ventilation keeps enough air flowing through the hole to hear it in space. Follow the hiss and spray the torn edge. Back at the helm, a blue ring marks the foam seal.",
      picture: {
        src: "/0469-leak.webp",
        alt: "A red ring on Swift’s room plan marks a leak at the side door.",
      },
    },
    {
      // Runtime/HullPuncture.cs, HullDamage.cs (UpdateVent), DamageSurvey.cs, FieldCasting.cs and HeldTools.cs.
      // Runtime/FoamYard.cs, FoamBond.cs (contact with the cut hull).
      heading: "A silent hole in the hull",
      body: "Look for daylight through torn metal. On the ground in breathable air, a hole can go quiet when cabin and outside pressure match. Hold O and check the hole count. “No flow” means the hole is still open. Climb into thinner air and the hiss can return. Use the white can with the blue gauge. Foam passes through gaps in metal and glass. Spray the torn edge and check that the count drops. For torn metal on your own ship, you can also print a Hull plate from 4 steel. Carry it in your pack, stand within 2.45 m and press F at Fit hull plate. Each tear takes one plate. Plates won’t fit windows or doors.",
      picture: {
        src: "/tool-foam.webp",
        alt: "An orange float sits on top of the blue column in the foam gun’s gauge.",
      },
    },
    {
      // Runtime/FoamFiller.cs and Inventory.cs (Change).
      heading: "Fill the gun and keep it",
      body: "With the gun in hand, aim at the lit ring of a foam socket aboard ship or at home. Hold E or Square until it’s full, then let go. For a spare, print a full can from 1 steel and 2 carbon and put it in Quick access.",
      picture: {
        src: "/foam-spray.webp",
        alt: "A can sprays a red jet of foam at a cabin door with lumps in red, blue and green.",
      },
    },
    {
      // Runtime/Crafting.cs (CanisterOil), MakerPrinter.cs, MakerSound.cs (Pour), Substance.cs (FoamCharge).
      heading: "Feed the printer with oil",
      body: "Fill an oil canister at a black seep. At the ship printer, choose Foam refill. Each refill takes 2 carbon and 830 g of oil (1 L). The printer draws from your pack first, then ship stores. Guests must carry their own oil. Listen for the canister landing and oil trickling into the printer. Watch the level fall on the canister beside the printer. A full canister makes 20 refills.",
      picture: {
        src: "/printer-oil.webp",
        alt: "A white oil canister stands beside the lit printer with a line running to its cap.",
      },
    },
    {
      heading: "Top up the ship’s reserve",
      body: "Look for a ribbed blue cartridge with an orange seal near the tip. Stow the foam gun and press E at the ship’s foam socket to insert the refill. Each one adds a full can to the ship’s supply.",
      picture: {
        src: "/foam-refill.webp",
        alt: "Metal clips hold the blue cartridge above an orange grip ring.",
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
