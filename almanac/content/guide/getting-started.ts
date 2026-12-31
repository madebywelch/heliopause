// Install and save choices: Tools/Updater/src/view.rs, SessionDisplay.cs.
// Default controls: KeyMap.cs, Hands.cs, HandsTools.cs, Berth.cs, Inventory.cs.
// Starter stock and prices: JourneyStart.cs, HomeShape.cs (Kg minus bars), HomeWheel.cs.
// Ore and power: OreDisplay.cs, Substance.cs, HomeLedger.cs, HomeBoard.cs, HomeFire.cs.
import { photos } from "../../lib/home";

export default {
  name: "Getting started",
  since: "0399",
  changed: "0475",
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
      // Landmark.cs (DepositSigns), HandheldScanner.cs (ReadOre), OreDisplay.cs.
      // QuestText.cs (Quest.Iron), HandsTools.cs (BeltButton), JourneyQuests.cs.
      heading: "First iron",
      keywords: ["Dig up iron", "Banded iron"],
      picture: {
        src: "/0472-iron.webp",
        alt: "Three gold stripes mark a dark rock above “Iron 8 m”.",
      },
      body: "Select the multi-tool with 1 or the button shown on your visor. Hold the backquote key (\u0060) or D-pad down. Move the mouse or right stick up to Dig and release.\nFollow the three diagonal stripes marked “Iron” to the dark red rock. Aim at a red band and hold the left mouse button or R2. Listen for a knock as each lump arrives.",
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
      // QuestText.cs (Quest.Room), Items.cs (Building crate), HomeBuild.cs (Ready), HomeFrames.cs (Hints), HomeLedger.cs (Explain).
      heading: "Your first building",
      picture: {
        src: "/0416-entrance.webp",
        alt: "A shelter on flat grass on Vesper with the light on above the door.",
      },
      body: "Pick a flat patch on Swift’s left, opposite the steps, within reach of the 30 m power cable. Stand on the side where you want the door.\nThe building in your inventory is called Building crate. Press 3 or use the button shown on your visor to select it. Aim at clear ground. If you see “Too close to the ship”, aim farther from Swift. To place it, left-click or press R2. Wait for the walls to unfold and the light to come on. Face the door and press E or Square to open it. Look for the Home marker when you head back from a trip.",
    },
    {
      // Runtime/Inventory.cs (DrawPackCraft), HomeCraft.cs (Destination), HomeBuild.cs (CarryingCase).
      // JourneyQuests.cs (CheckWorkshop), QuestText.cs (LoadIron, Short), HomeWheel.cs (Find), HomeLedger.cs (HomeCable.Length).
      heading: "A furnace at home",
      picture: {
        src: "/0458-craft.webp",
        alt: "Furnace is highlighted in Craft. A copper coil wraps around the pot beside the power post’s cable reel.",
      },
      body: "Inside the shelter, select the Builder with 2 or the button on your visor. Hold Q or L1. Turn to Living, point to Furnace and release. Aim at the floor clear of the door. Left-click or press R2 to place it. That spends 110 blocks and leaves 70.\nAlready made a furnace in Craft? Equip it from your belt and place it directly.\nStow your tool. Press E or Square at the furnace. Shift-click iron or select it and press Triangle to send it to the upper rows. One lump in the side tray completes “A furnace at home”, even if the furnace screen is dark.\nYou’ll need four lumps of iron and one of graphite to make steel.",
    },
    {
      // QuestText.cs (MeltCost, WorkshopShort, Heat), JourneyNext.cs (Workshop).
      // Runtime/JourneyStart.cs (bay), Journey.cs (BaySchist), PlaceMap.cs (RememberHome), QuestText.cs (AtOre, GraphiteFlight, LandingStep).
      heading: "Find graphite",
      picture: {
        src: "/drawing-0466-survey.webp",
        alt: "At the main landing site, quartz lies north of Swift, graphite farther north and copper southeast.",
      },
      body: "When “Find graphite” appears on your visor, return to Swift. Press E or Square to sit at the helm. Check the left screen for Ore. If it reads Wildlife, switch with N or D-pad down → More → Scanner mode. Scan for ore with Tab or D-pad down → More → Scan pulse. Look for two stacked layers beside “Graphite” on the left screen. Follow the Graphite arrow. On journeys started from build 0466 it points about 600 to 700 m from your landing site. Older saves can put graphite farther away.\nStart the engines with I or D-pad left. Hold Space or R2 to lift off. Steer with the mouse or right stick and fly forward with W or the left stick. Watch the distance to the Graphite marker.\nWhen the visor says to brake, press X or Circle. Wait for Swift to slow down. Lower the gear with L or D-pad up if needed. Tap C or L2 to descend over flat ground. Touch down below 3 m/s.\nPress F or Triangle to leave the helm. Walk out through the side door. Follow the stacked layers to the dark rock called Graphite schist. Select the multi-tool and use Dig to collect one lump.\nWhen “Power the furnace” appears, fly back to the Home marker. Land with Swift’s left side facing the planned power post, within 30 m.",
    },
    {
      // ShipType.cs (Swift.Side and Swift.Port), QuestText.cs (Heat, Quest.Power, Quest.Steel), HomeWheel.cs, HomeBoard.cs (Lever).
      // MakerDisplay.cs and Crates.cs name the furnace output rows.
      heading: "Power the furnace",
      picture: photos.post,
      body: "Select the Builder. Hold Q or L1 and choose Machines, then Power post. If you already crafted one, equip it from your belt instead. Place it on clear ground beside the shelter within 30 m of Swift’s socket. That leaves 10 blocks.\nWith empty hands, press E or Square to take the cable at the post. If a crewmate has it, Quests tells you. Carry the cable to Swift’s left side, opposite the steps. Face the socket under the small cover and press E or Square to plug in. Return to the post. Press E or Square at the lever until it reads “Charges home”.",
    },
    {
      heading: "First steel",
      picture: photos.furnace,
      body: "Put four lumps of iron and one lump of graphite in the furnace, counting any already in the tray. Watch for the coil to glow around the pot and “Making Steel” to appear above it. The first bar in the tray completes First steel and earns your pilot one point. Shift-click or press Triangle to take steel from the lower rows marked “Bars out”.",
    },
    {
      // Runtime/QuestText.cs (LightStep, Gather), Crafting.cs (Plain), Ore.cs, Substance.cs (Print.Table).
      heading: "A light to carry",
      picture: {
        src: "/0437-quartz.webp",
        alt: "The scanner finds a Quartz reef 2.7 m away beneath pebbly ground.",
      },
      body: "Save one steel bar for the Hand lamp. You’ll also need one glass and one wire.\nIf the ore is far away, follow the quest back to Swift. At the helm, pulse in Ore mode. Follow the “Quartz” arrow and land beside the reef. Scan the ground with the multi-tool, then switch to Dig and collect quartz for glass.",
    },
    {
      // Runtime/QuestText.cs (Missing, InFurnace, Melt), JourneyQuests.cs (Personal).
      heading: "Gather copper for wire",
      picture: {
        src: "/0437-copper.webp",
        alt: "The multi-tool reads Copper ore at 2.5 m beside two rocks on sandy ground.",
      },
      body: "When the visor switches to “Copper”, pulse again at the helm. Follow the Copper marker and dig again. The quest skips rocks in your pack or in the furnace back home, even while they melt.\nBack home, melt quartz and copper separately. Take the glass and wire from the furnace’s “Bars out” rows. With those and the steel bar, print the Hand lamp aboard Swift and choose Take to finish the quest.",
    },
    {
      // Runtime/JourneyQuests.cs (personal progress), Substance.cs (Print.Table), QuestText.cs.
      heading: "Oil canister",
      body: "After the lamp, open Quests and pin “Oil canister”. Print a 20 L canister aboard Swift for three steel bars. Choose Take.\nAt the black seep near your first landing spot, hold the canister and aim at the wet centre. Hold left click or R2. When the gauge rises above zero, you have oil to take home.",
      picture: {
        src: "/oil-canister.webp",
        alt: "A white canister draws oil through a hose at a seep. Its gauge reads 8.5 L.",
      },
    },
    {
      // Runtime/QuestText.cs (Quest.Oil), HomeShape.cs (HomeCost.Of), FreightEconomy.cs,
      // Items.cs (KitKg), CourierManifest.cs (Reach), HomeWheel.cs and HomeLedger.cs (Oil, Hose), QuestWindow.cs (plan.Missing).
      heading: "Oil at home",
      picture: {
        src: "/oil-tank.webp",
        alt: "A pilot pours oil from a white canister into the red inlet on top of the tank.",
      },
      body: "Open Quests and pin “Oil at home” to your visor. Bring your canister of oil back to the shelter.\nThe tank costs 15 blocks and three steel bars. Short of blocks? Read the next line on your visor. If Swift has enough, park within 60 m of home. Otherwise, land on dry ground within 150 m of SITE. At the helm, open Map > Ship > Review purchase and confirm 300 blocks for 360 cr. In a crew, the host buys them.\nBack home, choose Yard > Oil tank in the Builder. Place it on a clear patch of floor. Aim the canister at the red inlet and press E or Square to pour. Even a splash completes the quest.",
    },
    {
      // HomeBoard.cs (SitAtHome), CrewDisplay.cs (ChairPose), HomeShape.cs (HomeCost.Of).
      heading: "Table and chair",
      picture: photos.room,
      body: "You can furnish your shelter before or after collecting oil. In the Builder, open Living. Place a table and a chair in the same building. The table costs two steel bars and seven blocks. The chair costs one steel bar and three blocks.\nStow the Builder. Face an empty chair and press E or Square to sit. Your crewmates can see you sitting at the table.",
    },
  ],
};
