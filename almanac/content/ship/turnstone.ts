import { shipFacts } from "../../lib/ships";

// Runtime/ShipType.cs, Expedition.cs, WellState.cs, Drilling.cs and WellPanel.cs.
// Runtime/DriveVoices.cs, RigSound.cs, FreightBoard.cs, LandingStruts.cs, WellMotion.cs, WellSpoil.cs, GroundContour.cs, Strata.cs.
export default {
  name: "Turnstone",
  keywords: ["oil tanker", "drill ship", "liquid cargo"],
  order: 9,
  ship: {
    work: "Drilling",
    profile:
      "M0 12H22V9H31V13H33V8H43V13H52V0H58V12H65L70 7H88Q96 7 100 18L99 23 82 25V29H85V30H77V29H79V25H30V29H32V30H24V29H27V25L11 24 8 20H0Z M54 2V12H56V2Z M89 9L92 16H98L94 10Z",
  },
  since: "0092",
  changed: "0275",
  summary: "Turnstone is a drilling ship with a rig under the hull and tanks aft.",
  action: "Pump light oil on Vesper or lithium brine on Ochre.",
  facts: shipFacts("Turnstone"),
  related: ["freight", "wells", "drilling", "vesper", "sealing-foam"],
  hero: {
    src: "/turnstone-gear.webp",
    alt: "Turnstone stands on wide round shoes with its orange mast raised behind the cab.",
  },
  sections: [
    // Runtime/OpenDoor.cs, DrayBoarding.cs, BoardingLadder.cs and Rungs.cs.
    {
      heading: "Find the boarding ladder",
      body: "Press E to open the side hatch. Look directly below the doorway for the ladder that drops to the ground. Face it and walk forward to climb. Walk out over the sill to climb down. Your load moves to your back for the climb and swings back into your hands when you stand. When the hatch shuts, this ladder folds away. The higher ladder beside the door stays in place.",
      picture: {
        src: "/turnstone-ladder.webp",
        alt: "Turnstone’s boarding ladder hangs below the open door. A second ladder runs up the teal hull to the left.",
      },
    },
    {
      // Tools/Tests/Turnstone/routes.json (cab to the loft), Runtime/Footing.cs, DrillerWalls.cs, KeyMap.cs.
      heading: "Land over the bed",
      body: "Listen for the steady growl of the twin engines. Keep your suit on in the drill room. The sides are closed, but the room has no air. Walk around the rig and through the workshop to the cab. While parked, hold Ctrl to crouch and climb from the cab to the loft. Hold Alt or Option and click WELL. Bring the drill inside the marked radius. Brake with H, level with R and press L if the gear is up. Press V for an outside view. Look for the thick legs with knee braces and wide round shoes. Tap C to descend. Brake with X or H before touchdown.",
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
      body: "Keep other ships clear of the whole arc above the tanks. Select DRILL to start. Listen for the strain of two rams lifting the mast above the tanks, then the click as it locks upright. The rig anchors and pumps automatically. Chips match the ground colour on the WELL screen. The drill rumbles steadily in soil. In rock you can hear it hammer from 8 m away. Outside, the heap keeps the colour of the deepest layer you cut. The rock stays solid when you return.",
      picture: { src: "/drill-head.webp", alt: "The drive grips a length of drill pipe." },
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
        alt: "A shiny ram supports Turnstone’s orange mast halfway down over the white tanks.",
      },
    },
  ],
  drawing: {
    src: "/pump.svg",
    alt: "A pipe reaches down to the liquid bed and feeds the tanks on the ship.",
    caption: "The tanks carry what you pump. Turnstone carries no freight cases.",
  },
};
