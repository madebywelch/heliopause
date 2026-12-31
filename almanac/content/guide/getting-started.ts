// Install and save choices: Tools/Updater/src/view.rs, SessionDisplay.cs.
// Default controls: KeyMap.cs, Hands.cs, HandsTools.cs, Berth.cs, Inventory.cs.
// Starter stock and prices: JourneyStart.cs, HomeShape.cs (Kg minus bars), HomeWheel.cs.
// Ore and power: OreDisplay.cs, Substance.cs, HomeLedger.cs, HomeBoard.cs, HomeFire.cs.
import { photos } from "../../lib/home";

export default {
  name: "Getting started",
  since: "0399",
  changed: "0466",
  keywords: ["first hour", "beginner", "new player", "walkthrough"],
  summary: "Your first hour on Vesper starts aboard Swift.",
  action:
    "Follow the First iron markers, build a shelter and fly for the last ingredient in steel.",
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
    "power-post",
    "ores",
    "home",
    "liquids",
    "oil-tank",
  ],
  // docs/download.html, HomeField.cs (rising walls), HomeWheel.cs.
  sections: [
    {
      // SessionDisplay.cs, LoadingView.cs, WayIn.cs, Pipelines.cs, JourneyQuests.cs (BeginQuests, AdvanceQuestPin).
      heading: "Start a new journey",
      // Runtime/WayIn.cs (PrepareShaders), Tools/Windows/WindowsBuilder.cs.
      keywords: [
        "Windows",
        "Direct3D 12",
        "Vulkan",
        "Preparing shaders",
        "main menu",
        "Mac loading pause",
      ],
      picture: {
        src: "/0413-menu.webp",
        alt: "New journey is highlighted above Creative in the menu beside Kestrel on the dunes.",
      },
      body: "On a Windows 10 or 11 PC, download Heliopause. Open HeliopauseSetup.exe in Downloads. PlayerGames LLC signed the installer. If Windows warns you or blocks it, leave protection on and ask for help using the Discord link on the download page.\nCheck the download size above Install, then choose Install.\nChoose Play, then New journey. On Windows your ship stays in view while the game loads. On Direct3D 12 and Vulkan, “Preparing shaders” gets the flight graphics ready before you enter the cabin. On Mac, New journey now skips the long pause just before you see the door.\nThe game saves as you go. Next time, check your ship and location beside Continue.\nYou wake inside Swift. Look at the top left of your visor for First iron. Your visor follows each unfinished quest automatically through “A light to carry”.",
    },
    {
      // PlaceMarks.cs and QuestWindow.cs (FirstIronMark, StarterRock).
      // Runtime/QuestText.cs (FirstIronExit).
      heading: "Step outside Swift",
      keywords: ["side hatch", "First iron", "Door marker"],
      picture: {
        src: "/0451-door.webp",
        alt: "From Swift’s bunk, a gold arrow points left to the side door, 3 m away.",
      },
      body: "Press E or Square to leave the bunk. Follow the “Door” arrow with the mouse or right stick. Walk to the gold diamond with WASD or the left stick.\nFace the door and press E or Square. Walk down the steps. Outside, the marker changes to “Iron”.\nAlready at the helm? If you’re airborne, brake with X or Circle over flat ground. Lower the gear with L or D-pad up and tap C or L2 to descend. Once Swift settles, press F or Triangle to stand.",
    },
    {
      // QuestText.cs (Mine), SettingsTable.cs (Closer look), JourneyQuests.cs and PilotAttributes.cs (PilotProgress.Earn).
      heading: "Dig up iron",
      picture: {
        src: "/0451-iron.webp",
        alt: "A gold diamond marks a rust-red rock beneath the label “Iron 8 m”.",
      },
      body: "Follow the “Iron” marker to the red rock. If you lose the marker, follow the rusty stones uphill. Hold the backquote key (\u0060) or D-pad down, move the mouse or right stick right to Scan and release.\nTo check the rock, hold the right mouse button or L2. If Closer look is set to “Click once”, press it once instead. Keep the dot on bare rock until you see “Banded iron”.\nOpen the tool ring again, point up to Dig and release. Aim at a red band and hold the left mouse button or R2. Listen for a knock as each lump arrives.",
    },
    {
      // JourneyQuests.cs (AdvanceQuestPin), QuestWindow.cs (QuestVisible), QuestText.cs and KeyMap.cs.
      heading: "Watch for the next quest",
      picture: {
        src: "/0456-quests.webp",
        alt: "Ticks mark First iron and Your first building as done. A gold diamond marks A furnace at home as current.",
      },
      body: "Your first lump earns a pilot point. Watch for the tick beside First iron. Two seconds later, “Your first building” takes its place. You can keep digging. Gather four lumps (12 kg) in all for steel. Check your pack with Tab or D-pad up.\nPress F5 or choose More > Quests on a controller. Then open Attributes to spend your point or choose Later to keep it.",
    },
    {
      // HomeBuild.cs (Ready), HomeFrames.cs (Hints), HomeLedger.cs (Explain).
      heading: "Unfold your shelter",
      picture: {
        src: "/0416-entrance.webp",
        alt: "A shelter on flat grass on Vesper with the light on above the door.",
      },
      body: "Pick a flat patch near Swift’s steps so a 30 m cable can reach the ship. Stand on the side where you want the door.\nPress 3 or cycle with R1 to the building crate. Aim at clear ground. If you see “Too close to the ship”, aim farther from Swift. When the unfold prompt appears, left-click or press R2. Wait for the walls to unfold and the light to come on. Face the door and press E or Square to open it. Look for the Home marker when you head back from a trip. All 180 blocks are still aboard Swift.",
    },
    {
      // Runtime/Inventory.cs (DrawPackCraft), HomeCraft.cs (Destination), HomeBuild.cs (CarryingCase).
      // JourneyQuests.cs (CheckWorkshop), QuestText.cs (LoadIron, Short), HomeWheel.cs (Find), HomeLedger.cs (HomeCable.Length).
      heading: "Craft a furnace and load iron",
      picture: {
        src: "/0458-craft.webp",
        alt: "Furnace is highlighted in Craft. A copper coil wraps around the pot beside the power post’s cable reel.",
      },
      body: "Inside the shelter, open your inventory with Tab or D-pad up. If storage opens beside your pack, choose Craft. Select Furnace. Compare the cost with the blocks available, then choose Craft furnace. That spends 110 blocks and leaves 70.\nLook for the highlighted slot. If the furnace is in your pack, move it to the belt. Close the inventory. Press its belt number or cycle to it with R1. Aim the outline at the floor clear of the door. Left-click or press R2 to place it.\nEmpty your hands. Press E or Square at the furnace. Shift-click iron or select it and press Triangle to send it to the upper rows. One lump in the side tray completes “A furnace at home”, even if the screen says “No power”.\nYou’ll need four lumps of iron and one of graphite to make steel.",
    },
    {
      // QuestText.cs (MeltCost, WorkshopShort, Heat), JourneyNext.cs (Workshop).
      // Runtime/JourneyStart.cs (bay), Journey.cs (BaySchist), PlaceMap.cs (RememberHome), QuestText.cs (AtOre).
      heading: "Fly for graphite and return home",
      picture: {
        src: "/drawing-0466-survey.webp",
        alt: "At the main landing site, quartz lies north of Swift, graphite farther north and copper southeast.",
      },
      body: "Pin “Find graphite” in Quests. Back in Swift, press E or Square at the pilot’s chair. Check the left screen for Ore. If it reads Wildlife, switch with N or D-pad down → Scanner mode. Send a pulse with Tab or D-pad down → Scan pulse. Look for the Graphite arrow. On journeys started from build 0466 it points about 600 to 700 m from your landing site. Older saves can put graphite farther away.\nStart the engines with I or D-pad left. Rise with Space or R2. Steer with the mouse or right stick and fly forward with W or the left stick. Follow the arrow until you see Graphite schist.\nBrake with X or Circle above flat ground. Check the gear is down (L or D-pad up). Tap C or L2 to descend. Brake again if you sink too fast. Touch down below 3 m/s. Stand with F or Triangle. Dig one lump of graphite for every four lumps of iron.\nWhile you mine on Vesper, “Power the furnace” and “First steel” count ore in your pack and the furnace tray at home. Both count blocks at home if you still need a power post. Follow the Home marker back to your workshop. Land with Swift’s socket within 30 m of the planned power post.",
    },
    {
      heading: "Make your first steel",
      picture: photos.furnace,
      body: "Open your inventory and choose Craft. Select Power post, then Craft power post. That leaves 10 blocks. Equip it from your belt and place it on clear ground by the shelter within cable reach of Swift. Press E or Square to take the ship cable at the post. If a crewmate has it, Quests tells you. Carry it to the small cover beside Swift’s steps and press the same button to plug it in. Use E or Square at the lever until the post reads “Charges home”.\nAdd graphite beside the iron. Watch for the coil to glow around the pot and “Making Steel” to appear above it. The first bar in the tray completes First steel and earns your pilot one point. Shift-click or press Triangle to take steel from the lower rows.",
    },
    {
      // Runtime/QuestText.cs (LightStep, Gather), Ore.cs, Substance.cs (Print.Table).
      heading: "A light to carry",
      picture: {
        src: "/0437-quartz.webp",
        alt: "The scanner finds a Quartz reef 2.7 m away beneath pebbly ground.",
      },
      body: "Save one steel bar for the Hand lamp. You’ll also need one glass and one wire.\nIf the ore is far away, follow the quest back to Swift. At the helm, pulse in Ore mode. Follow the arrow and land next to the Quartz reef. Scan the ground with the multi-tool, then switch to Dig and collect quartz for glass.",
    },
    {
      // Runtime/QuestText.cs (Missing, InFurnace, Melt), JourneyQuests.cs (Personal).
      heading: "Gather copper for wire",
      picture: {
        src: "/0437-copper.webp",
        alt: "The multi-tool reads Copper ore at 2.5 m beside two rocks on sandy ground.",
      },
      body: "When the visor switches to Copper ore, pulse again at the helm. Follow the Copper marker and dig again. The quest skips rocks in your pack or in the furnace back home, even while they melt.\nBack home, melt quartz and copper separately. Take glass and wire from Bars out. With those and the steel bar, print the Hand lamp aboard Swift and choose Take to finish the quest.",
    },
    {
      // Runtime/JourneyQuests.cs (personal progress), Substance.cs (Print.Table), QuestText.cs.
      heading: "Oil canister",
      body: "Print a 20 L canister aboard Swift for three steel bars. Choose Take.\nAt the black seep near your first landing spot, hold the canister and aim at the wet centre. Hold left click or R2. When the gauge rises above zero, you have oil to take home.",
      picture: {
        src: "/oil-canister.webp",
        alt: "A white canister draws oil through a hose at a seep. Its gauge reads 8.5 L.",
      },
    },
    {
      // Runtime/QuestText.cs (Quest.Oil), HomeShape.cs (HomeCost.Of), FreightEconomy.cs,
      // Items.cs (KitKg), CourierManifest.cs (Reach), HomeWheel.cs and HomeLedger.cs (Oil).
      heading: "Oil at home",
      picture: {
        src: "/oil-tank.webp",
        alt: "A pilot pours oil from a white canister into the red inlet on top of the tank.",
      },
      body: "Open Quests and pin “Oil at home” to your visor. Bring your canister of oil back to the shelter.\nThe tank costs 15 blocks and three steel bars. If you’re short on blocks, land on dry ground within 150 m of SITE. At the helm, open Map > Ship > Review purchase and confirm 300 blocks for 360 cr.\nBack home, choose Yard > Oil tank in the Builder. Place it on a clear patch of floor. Aim the canister at the red inlet and press E or Square to pour. Even a splash completes the quest.",
    },
    {
      // HomeBoard.cs (SitAtHome), CrewDisplay.cs (ChairPose), HomeShape.cs (HomeCost.Of).
      heading: "Table and chair",
      picture: photos.room,
      body: "You can furnish your shelter before or after collecting oil. In the Builder, open Living. Place a table and a chair in the same building. The table costs two steel bars and seven blocks. The chair costs one steel bar and three blocks.\nStow the Builder. Face an empty chair and press E or Square to sit. Your crewmates can see you sitting at the table.",
    },
  ],
};
