import { shipFacts } from "../../lib/ships";
import { terrainRadar } from "../../lib/start";

// Runtime/ShipType.cs, ShipMass.cs, Expedition.cs, ShipCargo.cs and LandingStruts.cs, KestrelBoarding.cs and Rungs.cs.
// First public Kestrel playtest in git history, 645d2317.
export default {
  name: "Kestrel",
  keywords: ["survey ship", "passenger ship"],
  order: 6,
  ship: {
    work: "Surveys",
    profile:
      "M0 6H9L15 2 55 0 81 2 95 8 100 15 95 20 81 23H76L79 29H81V30H73V29H75L72 23H26L23 29H25V30H17V29H19L22 22 9 20 0 21Z M78 5L89 8 96 14H81Z M45 6H64V10H45Z",
  },
  since: "0008",
  changed: "0408",
  summary: "Kestrel is a survey cutter with room for two guests on the settee.",
  action: "Scan for ore and bring back cases on the cabin deck.",
  facts: shipFacts("Kestrel"),
  related: ["swift", "dray", "freight", "sealing-foam"],
  hero: { src: "/kestrel.webp", alt: "Kestrel on its landing gear in the evening light." },
  sections: [
    {
      // Runtime/LoadingView.cs (Escape), WayIn.cs (AdvanceWay, LeaveWay), Hands.cs (Ctx.Entry).
      heading: "From the menu to touchdown",
      keywords: ["loading", "wake up", "back to menu"],
      body: "While Kestrel wakes up, press Esc or Circle when you see Back to menu. To land beside a pickup, press H to brake and R to level. If the gear is up, press L to lower it. Leave clear ground for the side ladder. Tap C to descend and brake with X or H before touchdown.",
      picture: {
        src: "/kestrel-helm.webp",
        alt: "The view over Kestrel’s instruments from the pilot’s chair.",
      },
    },
    ...terrainRadar,
    {
      // Runtime/BoardingLadder.cs and Tools/Blender/Kestrel/Game/hullwork.py.
      heading: "Use the side ladder",
      keywords: ["side hatch"],
      body: "Press F to stand. Press E at the side door. The outer panel slides forward and the ladder drops below the sill. Leave room beside the hull. A glancing blow can dent the open door. Dents and foam patches travel with the panel. Walk over the sill to climb down. Face the ladder and walk forward with a case. It swings onto your back as you climb.",
      picture: {
        src: "/kestrel-ladder.webp",
        alt: "Kestrel’s green-striped door has slid forward. A narrow ladder reaches the grass below the door.",
      },
    },
    {
      // Runtime/FoamFiller.cs (Aim, UseHolder, Tick), ShipType.cs (Foam).
      heading: "Grab the foam gun",
      keywords: ["foam holder", "foam socket", "hull breach", "air leak"],
      body: "Come in by the side door and look at the wall straight ahead. Tap E or Square to take it and hang it back the same way. It refills in the holder while the ship’s supply lasts.",
      picture: {
        src: "/0384-gun-kestrel.webp",
        alt: "The foam gun hangs over a thin orange rail on Kestrel’s white wall, left of the lockers.",
      },
    },
    {
      heading: "Keep the aisle open",
      body: "As you come back aboard, look left for the rack. Set cases down gently so their feet grip the deck. While parked, Kestrel leans towards the heavier side.",
      picture: {
        src: "/kestrel-salon.webp",
        alt: "The aisle beside Kestrel’s lounge leads back toward the door.",
      },
    },
  ],
  drawing: {
    src: "/cutter.svg",
    alt: "From the helm, walk aft past the lounge to the side ladder.",
    caption:
      "The side door serves both people and freight. Leave a path from the ladder to the helm.",
  },
};
