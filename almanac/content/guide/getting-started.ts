// Install and save choices: Tools/Updater/src/view.rs, SessionDisplay.cs.
// Default controls: KeyMap.cs, Hands.cs, HandsTools.cs, Berth.cs, Inventory.cs.
// Starter stock and prices: JourneyStart.cs, HomeShape.cs (Kg minus bars), HomeWheel.cs.
// Ore and power: OreDisplay.cs, Substance.cs, HomeLedger.cs, HomeBoard.cs, HomeFire.cs.
import { photos } from "../../lib/home";

export default {
  name: "Getting started",
  since: "0399",
  changed: "0450",
  keywords: ["first hour", "beginner", "new player", "walkthrough"],
  summary: "Your first hour on Vesper starts aboard Swift.",
  action: "Follow the red stones, build a shelter and fly for the last ingredient in steel.",
  hero: photos.room,
  facts: [
    ["Blocks aboard Swift", "180", "blocks"],
    ["Furnace", "110", "blocks"],
    ["Power post", "60", "blocks"],
  ],
  related: [
    "first-flight",
    "multi-tool",
    "shelter",
    "furnace",
    "ores",
    "home",
    "liquids",
    "oil-tank",
  ],
  // docs/download.html, HomeField.cs (rising walls), HomeWheel.cs.
  sections: [
    {
      // SessionDisplay.cs, LoadingView.cs, WayIn.cs, Pipelines.cs, KeyMap.cs and QuestWindow.cs.
      heading: "Start a new journey",
      keywords: ["Windows", "Vulkan", "Preparing shaders", "main menu", "Mac loading pause"],
      picture: {
        src: "/0413-menu.webp",
        alt: "New journey is highlighted above Creative in the menu beside Kestrel on the dunes.",
      },
      body: "On a Windows 10 or 11 PC, download Heliopause. Open HeliopauseSetup.exe in Downloads. Check the download size above Install, then choose Install. If Windows blocks the unsigned installer, leave protection on and use the Discord link on the download page.\nChoose Play, then New journey. On Windows your ship stays in view while the game loads. “Preparing shaders” gets the graphics ready for your first flight with Vulkan. On Mac, New journey now skips the long pause just before you see the door.\nThe game saves as you go. Next time, check your ship and location beside Continue.\nYou wake inside Swift. Press F5 or choose More > Quests on a controller. Follow First iron on your visor from the bunk to the ore.",
    },
    {
      heading: "Step outside Swift",
      keywords: ["side hatch"],
      picture: {
        src: "/start-suit.webp",
        alt: "A pilot stands in the grass outside Swift with the visor open.",
      },
      body: "Move the mouse or right stick to look around. Use WASD or the left stick to get up and walk to the side door.\nFace the door and press E or Square. When the steps unfold, walk down into the grass. Look for a trail of rusty red stones.",
    },
    {
      // QuestText.cs (Mine), SettingsTable.cs (Closer look), JourneyQuests.cs and PilotAttributes.cs (PilotProgress.Earn).
      heading: "Dig up iron",
      picture: {
        src: "/hose-iron.webp",
        alt: "Red and grey chips stream from a striped iron deposit into the digging tool.",
      },
      body: "Follow the stones to a striped red boulder. Hold the backquote key (\u0060) or D-pad down, move the mouse or right stick right to Scan and release.\nFirst iron shows how to aim. Hold the right mouse button or L2. If Closer look is set to “Click once”, press it once instead. Keep the dot on bare rock until you see “Banded iron”.\nOpen the tool ring again, point up to Dig and release. Aim at a red band and hold the left mouse button or R2. Listen for a knock as each lump arrives. Open your pack with Tab or D-pad up. The first lump completes First iron and earns your pilot one point. Close your pack and gather four lumps (12 kg) for steel. In Quests, open Attributes to spend your point or choose Later to keep it.",
    },
    {
      // HomeBuild.cs (Ready), HomeFrames.cs (Hints), HomeLedger.cs (Explain).
      heading: "Unfold your shelter",
      picture: {
        src: "/0416-entrance.webp",
        alt: "A shelter on flat grass on Vesper with the light on above the door.",
      },
      body: "Pick a flat patch near Swift’s steps so a 30 m cable can reach the ship. Stand on the side where you want the door.\nPress 3 or cycle with R1 to the building crate. Aim at clear ground. If you see “Too close to the ship”, aim farther from Swift. When the unfold prompt appears, left-click or press R2. Wait for the walls to unfold and the light to come on. Face the door and press E or Square to open it. All 180 blocks are still aboard Swift.",
    },
    {
      // QuestText.cs (BuildStep, Short), HomeWheel.cs (Find), HomeLedger.cs (HomeCable.Length).
      heading: "Build a furnace",
      picture: photos.hearth,
      body: "In Quests, select “A furnace at home” to check your blocks. The shortage warning counts only the 110 blocks for the furnace. Keep another 60 for the power post.\nInside the shelter, draw the Builder with 2 or cycle to it with R1. Hold Q or L1 for parts. The Builder opens on the page for the part in hand. Follow the visor hint and scroll or tap R1 to reach Living. Point at Furnace. When the centre shows 110 blocks, release Q or L1. Place it clear of the door with left click or R2. That leaves 70 blocks.\nStow the Builder with 2 or Circle. Press E or Square at the furnace. Shift-click iron or select it and press Triangle to send it to the upper rows. “No power” is fine for now. The iron waits in the side tray.\nAim for three steel bars. You’ll need graphite as well as iron.",
    },
    {
      // QuestText.cs (MeltCost, WorkshopShort, Heat), JourneyNext.cs (Workshop).
      heading: "Fly for graphite and return home",
      picture: {
        src: "/ores-pulse.webp",
        alt: "Swift’s scanner marks a nearby liquid deposit. Look for squares for ore.",
      },
      body: "Back in Swift, press E or Square at the pilot’s chair. Check the left screen for Ore. If it reads Wildlife, switch with N or D-pad down → Scanner mode. Send a pulse with Tab or D-pad down → Scan pulse. Look for square marks.\nStart the engines with I or D-pad left. Rise with Space or R2. Steer with the mouse or right stick and fly forward with W or the left stick. Approach an unknown mark and pulse again until you find graphite.\nBrake with X or Circle above flat ground. Check the gear is down (L or D-pad up). Tap C or L2 to descend. Brake again if you sink too fast. Touch down below 3 m/s. Stand with F or Triangle. Dig one lump of graphite for every four lumps of iron.\nWhile you mine on Vesper, “Power the furnace” and “First steel” count ore in your pack and the furnace tray at home. Both count blocks at home if you still need a power post. Follow the Home marker back to your workshop. Land with Swift’s socket within 30 m of the planned power post.",
    },
    {
      heading: "Make your first steel",
      picture: photos.furnace,
      body: "Draw the Builder again. Under Machines, place a Power post for 60 blocks. Stow the Builder. Press E or Square to take the plug at the post and again to connect it beside Swift’s steps. If a crewmate has the plug, Quests tells you. Use E or Square at the lever until the post reads “Charges home”.\nAdd graphite beside the iron. Watch for the coil to glow around the pot and “Making Steel” to appear above it. The first bar in the tray completes First steel and earns your pilot one point. Shift-click or press Triangle to take steel from the lower rows.",
    },
    {
      // Runtime/QuestText.cs (Mine), SettingsTable.cs (Closer look), JourneyQuests.cs, HomeShape.cs and Substance.cs (Print.Table).
      heading: "Seat or oil canister",
      body: "Either choice costs three steel bars. For a seat, open Living on the Builder. Place a chair for one bar and three blocks, then a table for two bars and the last seven blocks.\nTo keep all ten blocks, print a 20 L Oil canister aboard Swift and take it into your pack. The empty canister counts.",
      picture: {
        src: "/oil-canister.webp",
        alt: "A white canister draws oil through a hose at a seep. Its gauge reads 8.5 L.",
      },
    },
    {
      // Runtime/QuestText.cs (LightStep, Gather), Ore.cs, Substance.cs (Print.Table).
      heading: "A light to carry",
      picture: {
        src: "/0437-quartz.webp",
        alt: "The scanner finds a Quartz reef 2.7 m away beneath pebbly ground.",
      },
      body: "Set aside one more steel bar for a Hand lamp. You’ll also need one glass and one wire. Pin “A light to carry” in Quests to find both rocks in one trip.\nPulse in Ore mode at the helm. When the visor says “Land by Quartz reef”, touch down nearby. Scan the ground with the multi-tool, then switch to Dig and collect quartz for glass.",
    },
    {
      // Runtime/QuestText.cs (Missing, InFurnace, Melt), JourneyQuests.cs (Personal).
      heading: "Gather copper for wire",
      picture: {
        src: "/0437-copper.webp",
        alt: "The multi-tool reads Copper ore at 2.5 m beside two rocks on sandy ground.",
      },
      body: "When the visor switches to Copper ore, fly to the next deposit and dig again. The quest skips rocks in your pack or in the furnace back home, even while they melt.\nBack home, melt quartz and copper separately. Take glass and wire from Bars out. With those and the steel bar, print the Hand lamp aboard Swift and choose Take to finish the quest.",
    },
    {
      // Runtime/QuestText.cs (OilStep), HomeShape.cs (HomeCost.Of), FreightEconomy.cs,
      // Items.cs (KitKg), CourierManifest.cs (Reach), HomeWheel.cs and HomeLedger.cs (Oil).
      heading: "Oil at home",
      picture: {
        src: "/oil-tank.webp",
        alt: "A pilot pours oil from a white canister into the red inlet on top of the tank.",
      },
      body: "After the Hand lamp, open Quests and pin “Oil at home” if you want to store oil. Reuse your canister or print one aboard Swift for three steel bars. At the black seep near your first landing spot, aim the canister at the wet centre and hold left click or R2 until the gauge rises.\nThe tank costs 15 blocks and three steel bars. If you’re short on blocks, land on dry ground within 150 m of SITE. At the helm, open Map > Ship > Review purchase and confirm 300 blocks for 360 cr.\nBack home, choose Yard > Oil tank in the Builder. Place it on a clear patch of floor. Aim the canister at the red inlet and press E or Square to pour. Even a splash completes the quest.",
    },
  ],
};
