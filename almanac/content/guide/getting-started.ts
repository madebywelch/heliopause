// Install and save choices: Tools/Updater/src/view.rs, SessionDisplay.cs.
// Default controls: KeyMap.cs, Hands.cs, HandsTools.cs, Berth.cs, Inventory.cs.
// Starter stock and prices: JourneyStart.cs, HomeShape.cs (Kg minus bars), HomeWheel.cs.
// Ore and power: OreDisplay.cs, Substance.cs, HomeLedger.cs, HomeBoard.cs, HomeFire.cs.
import { photos } from "../../lib/home";

export default {
  name: "Getting started",
  since: "0399",
  changed: "0408",
  keywords: ["first hour", "beginner", "new player", "walkthrough"],
  summary: "Your first hour on Vesper starts aboard Swift.",
  action: "Follow the red stones, build a shelter and fly for the last ingredient in steel.",
  hero: photos.room,
  facts: [
    ["Blocks aboard Swift", "180", "blocks"],
    ["Furnace", "110", "blocks"],
    ["Power post", "60", "blocks"],
  ],
  related: ["first-flight", "multi-tool", "shelter", "furnace", "ores", "home"],
  // docs/download.html, HomeField.cs (rising walls), HomeWheel.cs.
  sections: [
    {
      // SessionDisplay.cs, LoadingView.cs, WayIn.cs and Pipelines.cs.
      heading: "Start a new journey",
      keywords: ["Windows", "Vulkan", "Preparing shaders", "main menu"],
      picture: {
        src: "/0407-menu.webp",
        alt: "New journey is highlighted above Creative in the menu beside Kestrel on the dunes.",
      },
      body: "On a Windows 10 or 11 PC, download Heliopause. Open HeliopauseSetup.exe in Downloads. Check the download size above Install, then choose Install. If Windows blocks the unsigned installer, leave protection on and use the Discord link on the download page.\nChoose Play, then New journey. On Windows your ship stays in view while the game loads. “Preparing shaders” gets the graphics ready for your first flight with Vulkan.\nYou wake inside Swift. The game saves as you go. Choose Continue next time.",
    },
    {
      heading: "Step outside Swift",
      picture: {
        src: "/start-suit.webp",
        alt: "A pilot stands in the grass outside Swift with the visor open.",
      },
      body: "Move the mouse or right stick to look around. Use WASD or the left stick to get up and walk to the side hatch.\nFace the hatch and press E or Square. When the steps unfold, walk down into the grass. Look for a trail of rusty red stones.",
    },
    {
      heading: "Dig up iron",
      picture: {
        src: "/hose-iron.webp",
        alt: "Red and grey chips stream from a striped iron deposit into the digging tool.",
      },
      body: "Follow the stones to a striped red boulder. Hold the backquote key (\u0060) or D-pad down, point up to Dig with the mouse or right stick and release.\nAim at a red band and hold the left mouse button or R2. Listen for a knock as each lump arrives. Open your pack with Tab or D-pad up. Four lumps of iron weigh 12 kg.",
    },
    {
      heading: "Unfold your shelter",
      picture: photos.shelter,
      body: "Close your pack. Pick a flat patch near Swift’s steps so a 30 m cable can reach the ship. Stand on the side where you want the door.\nPress 3 or cycle with R1 to the building crate. Aim at clear ground and click the left mouse button or press R2. Wait for the walls to unfold and the light to come on. Face the door and press E or Square to open it. All 180 blocks are still aboard Swift.",
    },
    {
      heading: "Build a furnace",
      picture: photos.hearth,
      body: "Inside, draw the Builder with 2 or cycle to it with R1. Hold Q or L1 for parts. Scroll or tap R1 to reach Living. Point at Furnace. When the centre shows 110 blocks, release Q or L1. Place it clear of the door with left click or R2. That leaves 70 blocks.\nStow the Builder with 2 or Circle. Press E or Square at the furnace. Shift-click iron or select it and press Triangle to send it to the upper rows. “No power” is fine for now. The iron waits in the side tray.\nWant a chair and table? You’ll need three steel bars. Steel takes iron and graphite.",
    },
    {
      heading: "Fly for graphite and return home",
      picture: {
        src: "/ores-pulse.webp",
        alt: "Swift’s scanner marks a nearby liquid deposit. Look for squares for ore.",
      },
      body: "Back in Swift, press E or Square at the pilot’s chair. Check the left screen for Ore. If it reads Wildlife, switch with N or D-pad down → Scanner mode. Send a pulse with Tab or D-pad down → Scan pulse. Look for square marks.\nStart the engines with I or D-pad left. Rise with Space or R2. Steer with the mouse or right stick and fly forward with W or the left stick. Approach an unknown mark and pulse again until you find graphite.\nBrake with X or Circle above flat ground. Check the gear is down (L or D-pad up). Tap C or L2 to descend. Brake again if you sink too fast. Touch down below 3 m/s. Stand with F or Triangle. Dig one lump of graphite for every four lumps of iron.\nFly back towards Home. Land close to your door so the 30 m cable can reach Swift.",
    },
    {
      heading: "Make your first steel",
      picture: photos.furnace,
      body: "Draw the Builder again. Under Machines, place a Power post for 60 blocks. Stow the Builder. Press E or Square to take the cable at the post and again to connect it beside Swift’s steps. Use E or Square at the lever until the post reads “Charges home”.\nAdd graphite beside the iron. Watch for the coil to glow around the pot and “Making Steel” to appear above it. Shift-click or press Triangle to take steel from the lower rows. On the Builder’s Living page, a chair costs one bar and three blocks. Two more bars and the last seven blocks buy a table. Place the chair where you like the view.",
    },
  ],
};
