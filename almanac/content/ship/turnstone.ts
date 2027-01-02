import { altKey } from "../../lib/platforms.mjs";
// Builder slots: Runtime/HomeWheel.cs (Pages), HomeShape.cs (Name).
import { shipFacts } from "../../lib/ships";
import { terrainRadar } from "../../lib/start";

// Runtime/ShipType.cs, Expedition.cs, WellState.cs, Drilling.cs and WellPanel.cs.
// Runtime/DriveVoices.cs, RigSound.cs, FreightBoard.cs, LandingStruts.cs, WellMotion.cs, WellSpoil.cs, GroundContour.cs, Strata.cs.
export default {
  name: "Turnstone",
  keywords: ["oil tanker", "drill ship", "liquid cargo", "lithium brine"],
  order: 9,
  ship: {
    work: "Drilling",
    profile:
      "M0 12H22V9H31V13H33V8H43V13H52V0H58V12H65L70 7H88Q96 7 100 18L99 23 82 25V29H85V30H77V29H79V25H30V29H32V30H24V29H27V25L11 24 8 20H0Z M54 2V12H56V2Z M89 9L92 16H98L94 10Z",
  },
  since: "0092",
  changed: "0408",
  summary: "Turnstone is a drilling ship with a rig under the hull and tanks aft.",
  action: "Pump light oil on Vesper or lithium brine on Ochre.",
  facts: [
    ...shipFacts("Turnstone"),
    // Runtime/HomeShipOrder.cs (Bill). Earth is ShipType.cs dry mass less all other
    // supplies, including 400 L of oil at 830 g/L (Pools.cs).
    // Runtime/FreightBoard.cs (TurnstoneBars), HomeShipOrder.cs (TurnstoneBill, Restore).
    ["New plan · hard alloy deposit", "40", "bars"],
    ["Plan · iron ore", "750", "kg"],
    ["Plan · graphite", "180", "kg"],
    ["Plan · wire", "60", "kg"],
    ["Plan · glass", "20", "kg"],
    ["Plan · carbon", "30", "kg"],
    ["Plan · aluminium", "40", "kg"],
    ["Plan · circuits", "12", "kg"],
    ["Plan · oil", "400", "L"],
    ["New plan · earth", "23,536", "kg"],
    ["Plan saved before 0301 · earth", "23,576", "kg"],
  ],
  related: ["home", "pad", "dray", "freight", "wells", "drilling", "vesper", "sealing-foam"],
  hero: {
    src: "/turnstone-gear.webp",
    alt: "Turnstone stands on wide round shoes with its orange mast raised behind the cab.",
  },
  // JourneyRecord.cs (ParkedDrill).
  sections: [
    {
      // Runtime/HomeBoard.cs, HomeLedger.cs (Bars), HomeShipOrder.cs (DrayBerth, Prompt, Give, Capture, Restore).
      heading: "Plan a Turnstone at the Dray berth",
      keywords: ["Materials stored", "Construction unavailable", "Give tray + stock"],
      body: "With the Builder, hold Q and choose Dray outline on the Yard page. Place it on a finished 18 × 36 m deck. Bring 40 hard alloy bars in your pack or nearby ship. Press F at the beacon to reserve them for Turnstone. Plans saved before 0301 need no bars. Press E to open the tray, load it, then press F to give materials and earth from your blocks. Check “Missing” after each delivery. Continue keeps your contributions. Even a full plan stops at “Materials stored”. You can’t build Turnstone here.",
      picture: {
        src: "/home-dray-yard.webp",
        alt: "A green Dray outline marks the shared berth on a steel platform among the trees.",
      },
    },
    {
      // Runtime/HomeShipOrder.cs (Give, Return, ShipOrder).
      heading: "Supply the plan or take materials back",
      body: "Bring oil in canisters. The tray takes the whole last canister even if the plan needs only part of it. Press Shift+F to cancel. Earth returns as blocks. Press E to take returns, then F to refill the tray until you’ve collected everything. The bars come back last. Empty the tray to free the berth.",
      picture: {
        src: "/oil-canister.webp",
        alt: "A pilot fills a white canister from a pool of oil. The gauge reads 8.5 L.",
      },
    },
    // Runtime/OpenDoor.cs, DrayBoarding.cs, BoardingLadder.cs and Rungs.cs.
    {
      heading: "Find the boarding ladder",
      keywords: ["side hatch"],
      body: "Press E to open the side door. Look directly below the doorway for the ladder that drops to the ground. Face it and walk forward to climb. Walk out over the sill to climb down. Your load moves to your back for the climb and swings back into your hands when you stand. When the door shuts, this ladder folds away. The higher ladder beside the door stays in place.",
      picture: {
        src: "/turnstone-ladder.webp",
        alt: "Turnstone’s boarding ladder hangs below the open door. A second ladder runs up the teal hull to the left.",
      },
    },
    ...terrainRadar,
    {
      // Runtime/FoamFiller.cs (Aim, UseHolder, Tick), ShipType.cs (Foam).
      heading: "Grab the foam gun",
      keywords: ["foam holder", "foam socket", "hull breach", "air leak"],
      body: "In the workshop, face the drill room. The gun hangs on the wall to the right of the orange doorway. Tap E or Square to take it and hang it back the same way. It refills in the holder while the ship’s supply lasts.",
      picture: {
        src: "/0384-gun-turnstone.webp",
        alt: "The white foam gun hangs beside an orange door frame. Drill pipes stand in the room behind it.",
      },
    },
    {
      // Tools/Tests/Turnstone/routes.json (cab to the loft), Runtime/Footing.cs, DrillerWalls.cs, KeyMap.cs.
      heading: "Land over the bed",
      body: `Listen for the steady growl of the twin engines. Keep your suit on in the drill room. The sides are closed, but the room has no air. Walk around the rig and through the workshop to the cab. While parked, hold Ctrl to crouch and climb from the cab to the loft. Hold ${altKey} and click WELL. Bring the drill inside the marked radius. Brake with H, level with R and press L if the gear is up. Press V for an outside view. Look for the thick legs with knee braces and wide round shoes. Tap C to descend. Brake with X or H before touchdown.`,
      picture: {
        src: "/turnstone-helm.webp",
        alt: "The centre console beneath Turnstone’s forward windows.",
      },
    },
    {
      // Runtime/WellMotion.cs and Tools/Blender/turnstone/outside.py (tanks).
      // Runtime/TurnstonePlan.cs, HullSweep.cs, Spacewalk.cs and FoamBond.cs.
      heading: "Raise the mast",
      keywords: ["lifeline", "ship impacts", "foam"],
      // Runtime/ShipAcoustics.cs and RigSound.cs.
      body: "Keep other ships clear of the whole arc above the tanks. Select DRILL to start. Listen for the strain of two rams lifting the mast above the tanks, then the click as it locks upright. The rig anchors and pumps automatically. Chips match the ground colour on the WELL screen. The drill rumbles steadily in soil. In rock you can hear it hammer from 8 m away. Outside, the heap keeps the colour of the deepest layer you cut. The rock stays solid when you return. Switch ships and the drill load stays with the parked Turnstone.",
      picture: {
        src: "/drill-head.webp",
        alt: "Turnstone’s drill bit hangs above the open jaws in the floor.",
      },
    },
    {
      heading: "Watch the load",
      body: "On Vesper, listen for oil rising in the sight glass before the tanks start to fill. Read the long glass along each horizontal tank. As the tanks fill, the stern sinks lower. The tanks take one liquid at a time. Brine reaches the weight limit before the tanks look full.",
      picture: {
        src: "/tanks.webp",
        alt: "A bright strip runs the length of a white tank on Turnstone’s rear deck.",
      },
    },
    {
      // Runtime/WellState.cs, RigSound.cs (SeatedMast) and ShipAcoustics.cs.
      heading: "Stow the mast",
      body: "Choose RECOVER. The pumping sound fades as the glass drains. Listen for the hum as the mast lowers and a clunk as it settles over the tanks. A hood folds over the well as the mast settles flat. Watch the tip as it swings down. Ships can hit the mast partway through the turn. Lifelines bend around it and foam stuck to it rides down with it. Wait for the rig to stow before lifting off.",
      picture: {
        src: "/mast.webp",
        alt: "Turnstone’s orange mast lies flat above the white tanks.",
      },
    },
  ],
  drawing: {
    src: "/pump.svg",
    alt: "A pipe reaches down to the liquid bed and feeds the tanks on the ship.",
    caption: "The tanks carry what you pump. Turnstone carries no freight cases.",
  },
};
