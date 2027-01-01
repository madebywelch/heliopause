// Install and save choices: Tools/Updater/src/view.rs, SessionDisplay.cs.
// Default controls: KeyMap.cs, Hands.cs, HandsTools.cs, Berth.cs, Inventory.cs.
// Starter stock and prices: JourneyStart.cs, HomeShape.cs (Kg minus bars), HomeWheel.cs.
// Ore and power: OreDisplay.cs, Substance.cs, HomeLedger.cs, HomeBoard.cs, HomeFire.cs.
import { highPort, photos } from "../../lib/home";

export default {
  name: "Getting started",
  since: "0399",
  changed: "0514",
  keywords: ["first hour", "beginner", "new player", "walkthrough"],
  summary: "Your first hour on Vesper starts aboard Swift.",
  action:
    "Follow the First iron markers, build a shelter and fly for the last ingredient in steel.",
  hero: photos.room,
  facts: [
    ["Blocks aboard Swift", "180", "blocks"],
    ["Furnace", "110", "blocks"],
    ["Shelter power cable", "30", "m"],
  ],
  related: [
    "first-flight",
    "multi-tool",
    "shelter",
    "furnace",
    "power-post",
    "ores",
    "freight",
    "home",
    "liquids",
    "oil-tank",
  ],
  // docs/download.html, HomeField.cs (rising walls), HomeWheel.cs.
  sections: [
    {
      // Tools/Updater/src/account/mod.rs (Session), draw.rs and view.rs.
      heading: "Install and play on Windows",
      keywords: ["launcher", "guest", "sign in", "reserved pilot name"],
      picture: {
        src: "/0504-launcher.webp",
        alt: "The Windows launcher shows Pilot and Sign out below the Heliopause logo. Play is at the bottom left.",
      },
      body: "On a Windows 10 or 11 PC, download Heliopause. Open HeliopauseSetup.exe in Downloads. PlayerGames LLC signed the installer. If Windows warns you or blocks it, leave protection on and ask for help using the Discord link on the download page.\nCheck the download size above Install, then choose Install.\nWhen the launcher says “Ready to play”, choose Play to fly as a guest.\nTo fly under your reserved name, choose Sign in below the logo and finish in your browser. Wait for your name to appear in the launcher, then choose Play.",
    },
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
      body: "In the game, choose New journey. On Windows your ship stays in view while the game loads. On Direct3D 12 and Vulkan, “Preparing shaders” gets the flight graphics ready before you enter the cabin. On Mac, New journey now skips the long pause just before you see the door.\nThe game saves as you go. Next time, check your ship and location beside Continue.\nYou wake inside Swift. Look at the top left of your visor for First iron. Your visor follows each unfinished quest automatically through “A light to carry”.",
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
      body: "Press E or Square to leave the bunk. Follow the “Door” arrow with the mouse or right stick. Walk to the gold diamond with WASD or the left stick.\nFace the door and press E or Square. Walk down the steps. Outside, the marker changes to “Iron”.\nAlready at the helm? If you’re airborne, follow the descent cues to flat, dry ground. Tap X or Circle to brake. Wait for Swift to slow down. If the gear is up, lower it with L or D-pad up. Hold only C or L2 until touchdown. Once Swift settles, press F or Triangle to stand.",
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
      body: "Select the multi-tool with 1 or the button shown on your visor. Hold the backtick key (`) just left of 1 on a US keyboard or D-pad down. Move the mouse or right stick up to Dig and release.\nFollow the three diagonal stripes marked “Iron” to the dark red rock. Aim at a red band and hold the left mouse button or R2. If you see “Too close”, step back and aim at the band again. Listen for a knock as each lump arrives.",
    },
    {
      // JourneyQuests.cs (AdvanceQuestPin), QuestWindow.cs (QuestVisible), QuestText.cs and KeyMap.cs.
      heading: "Watch for the next quest",
      picture: {
        src: "/0456-quests.webp",
        alt: "Ticks mark First iron and Your first building as done. A gold diamond marks A furnace at home as current.",
      },
      body: "Your first lump earns a pilot point. Watch for the tick beside First iron. Two seconds later, “Your first building” takes its place. You can keep digging. One lump of iron starts a melt. Gather four (12 kg) to use a whole lump of graphite. Check your pack with Tab or D-pad up.\nOpen Quests from Pause, press F5 or choose More > Quests on a controller. Then open Attributes to spend your point or choose Later to keep it.",
    },
    {
      // QuestText.cs (Quest.Room), Items.cs (Building crate), HomeBuild.cs (Ready), HomeFrames.cs (Hints), HomeLedger.cs (Explain).
      heading: "Your first building",
      picture: {
        src: "/0486-socket.webp",
        alt: "The shelter’s lamp is dark. A plug sits under a black cover to the right of the double doors.",
      },
      body: "Pick a flat patch on Swift’s left, opposite the steps, so a 30 m cable can reach the ship. Stand on the side where you want the door.\nThe building in your inventory is called Building crate. Press 3 or use the button shown on your visor to select it. Aim at clear ground. If you see “Too close to the ship”, aim farther from Swift. Left-click once or press R2 to place the whole shelter.\nFollow “Shelter socket” to the right of the door. Free your hands, step close and aim at the socket. When E or Square appears, press it to take the power cable. Follow “Ship socket” to Swift’s left side, opposite the steps. Step close and aim at the socket. At “Connect the power cable”, press E or Square. The lamp above the door lights up and “Your first building” ticks off. Face the door and press E or Square to open it. Look for the Home marker when you head back from a trip.",
    },
    {
      // Runtime/Inventory.cs (DrawPackCraft), HomeCraft.cs (Destination), HomeBuild.cs (CarryingCase).
      // JourneyQuests.cs (CheckWorkshop), QuestText.cs (FitStep, Short), HomeLedger.cs (HomeCable.Length).
      heading: "A furnace at home",
      picture: {
        src: "/0458-craft.webp",
        alt: "Furnace is highlighted in Craft. A copper coil wraps around the pot beside the power post’s cable reel.",
      },
      body: "Inside the shelter, press Tab or D-pad up to open your pack. Choose Craft, select Furnace and choose Craft furnace. That spends 110 blocks and leaves 70.\nCheck the belt slot the building crate left empty. If the furnace went into your pack, move it to your belt. Equip it and aim at the floor clear of the door. Left-click or press R2 to place it. That completes “A furnace at home”. If Swift is supplying power, “Power the furnace” also ticks off.",
    },
    {
      // QuestText.cs (MeltCost, WorkshopShort, Heat), JourneyNext.cs (Workshop).
      // Runtime/JourneyStart.cs (bay), Journey.cs (BaySchist), PlaceMap.cs (RememberHome), QuestText.cs (AtOre, OreFlight, Mine, SurfaceFlight, ReleaseThrust, LandingStep).
      // SwiftModel.cs (AimChair), OreSweep.cs, FreightPin.cs (OreLead).
      // ProximityFlight.cs (LevelApproachDistance), QuestText.cs (SurfaceFlight, LandingStep).
      // QuestText.cs (Mine, SelectDig, Equip), GroundTool.cs (Range).
      heading: "Find graphite",
      picture: {
        src: "/drawing-0466-survey.webp",
        alt: "At the main landing site, quartz lies north of Swift, graphite farther north and copper southeast.",
      },
      body: "When “Find graphite” appears on your visor, return to Swift. Aim at the pilot seat or just beside it and press E or Square to sit down. Check the left screen for Ore. If it reads Wildlife, switch with N or D-pad down → More → Scanner mode. Scan for ore with Tab or D-pad down → More → Scan pulse. Look for two stacked layers beside “Graphite” on the left screen. Follow the Graphite arrow. Match the distance on the marker to the one on your quest. Another pulse keeps the same find even if you’ve flown closer to another deposit. On journeys started from build 0466 it points about 600 to 700 m from your landing site. Older saves can put graphite farther away.\nStart the engines with I or D-pad left. Hold Space or R2 to lift off. When the visor says to climb, keep holding to clear the trees. If you’re upside down, press R once or choose D-pad down → More → Level the ship. Wait for Swift to level out. If prompted to turn, use the mouse or right stick. Fly forward with W or the left stick.\nThe faster you fly, the farther from the mark the quest tells you to brake. Release thrust and tap X or Circle once. At BRAKING, wait. If you stop short, follow the arrow again.\nOver the mark, leave the gear down if it’s already out. If it’s up, follow the descent cues. Hold C or L2 to descend, release to coast and brake when prompted. At “Lower the landing gear”, press L or D-pad up. Over flat, dry ground, hold only C or L2 until touchdown. Let go before touchdown to hover.\nPress F or Triangle to leave the helm. Follow the arrow to the side door. Outside, the arrow points to the ore. Look for dark Graphite schist under the stacked layers. On new solo journeys in the western bay, it sticks up above the soil. Walk within 6 m of the Graphite mark. Follow the visor prompt to equip the multi-tool. To switch to Dig, hold the backtick key (`) just left of 1 on a US keyboard or D-pad down, move up and release. If the visor shows a depth in metres, keep digging at the Graphite mark until you collect one lump. Otherwise dig the exposed rock.",
    },
    {
      // QuestText.cs (ReturnHome, SurfaceFlight, LandingStep, LeaveShip), PlaceMap.cs (HomeLabel), HomeLedger.cs (HomeCable.Length).
      heading: "Fly home with graphite",
      picture: {
        src: "/start-door.webp",
        alt: "Swift on her landing gear with the steps down.",
      },
      body: "Back at the helm, follow the visor to Home or the name you gave your shelter. Start the engines and lift off. Follow the turns and climb when prompted. At the brake cue, release W or centre the left stick. Let go of any climb or descent control. Tap X or Circle once and wait for Swift to slow down.\nAim to park with Swift’s left socket within 30 m of the shelter socket. Follow the descent and brake cues. When prompted, lower the gear with L or D-pad up. Hold C or L2 over flat ground to land. When Swift settles, check the visor. If “Power the furnace” or “First steel” says the cable can’t reach Swift, start the engines if needed and hold Space or R2 to lift off. Park closer to the shelter or power post.\nOnce in reach, press F or Triangle to stand. Follow the arrow to the side door and press E or Square to open it.",
    },
    {
      // ShipType.cs (Swift.Side and Swift.Port), QuestText.cs (Arrival, ReturnHome, Heat, Quest.Power, Quest.Steel), HomeCraft.cs, HomeBoard.cs (Lever).
      // MakerDisplay.cs and Crates.cs name the furnace output rows.
      // Runtime/JourneyQuests.cs (CheckRoom, CheckPower), HomeLedger.cs, QuestWindow.cs (WorkshopMark).
      heading: "Power the furnace",
      picture: photos.port,
      body: "In Quests, look under “What it takes”. The brake cue appears once, on the flight home. The cable step tells you to connect Swift.\nTakeoff leaves the power cable on the ground. Even if your visor already says “First steel”, reconnect the shelter. Follow “Power cable” to where Swift stood. The mark stays until you can pick up the plug. Free your hands, aim at it and press E or Square. Carry it to the socket on Swift’s left side, opposite the steps, and aim at it up close. Press the same button when “Connect the power cable” appears. The shelter light comes back on. If a crewmate has the cable, wait for them to plug it in.\nIf Swift is too far away or you need your hands free, follow the marker back to the shelter socket or power post. Aim at it and tap E or Square to stow the cable.",
    },
    highPort,
    {
      // Runtime/Substance.cs (Smelt.Table, Batch), Maker.cs (Quest.Steel), QuestText.cs (Heat, Melt), QuestWindow.cs (TrayTarget).
      // MakerSound.cs (Bars), MakerFurnace.cs.
      heading: "First steel",
      picture: photos.furnace,
      body: "With empty hands, press E or Square at the furnace. Shift-click each lump or select it and press Triangle to move it to “Ore in”. Load iron first, then one lump of graphite. Each melt uses one lump of iron and a quarter of the graphite. At “Wait for the steel”, look for the glowing coil around the pot. Listen for a ring as the steel lands in “Bars out”. The first bar in the tray completes First steel and earns your pilot one point. Shift-click or press Triangle to take steel from the lower rows marked “Bars out”.",
    },
    {
      // Runtime/QuestText.cs (LightStep, Gather), Crafting.cs (Plain), Ore.cs, Substance.cs (Print.Table).
      heading: "A light to carry",
      picture: {
        src: "/0437-quartz.webp",
        alt: "The scanner finds a Quartz reef 2.7 m away beneath pebbly ground.",
      },
      body: "Save one steel bar for the Hand lamp. You’ll also need one glass and one wire.\nIf the next ore is far away, follow the marks to Swift’s side door and then the helm. Check that the scanner is set to Ore. If Quartz is already marked, follow it. Otherwise send a scan pulse. Start the engines with I or D-pad left. Hold Space or R2 to lift off. Follow the “Quartz” arrow and brake with X or Circle when the visor tells you to. Land beside the reef. Walk to the Quartz mark. Choose Dig on the multi-tool. Follow the visor’s directions left or right and aim down at the mark. When the quest says “Hold”, hold the left mouse button or R2 to dig up quartz for glass.",
    },
    {
      // Runtime/QuestText.cs (Missing, InFurnace, Melt), JourneyQuests.cs (Personal).
      // GroundHand.cs (Look), GroundOre.cs (TargetEdge).
      // Runtime/OreDisplay.cs, OreSweep.cs (FollowingSelection).
      heading: "Gather copper for wire",
      picture: {
        src: "/0437-copper.webp",
        alt: "The multi-tool reads Copper ore at 2.5 m beside two rocks on sandy ground.",
      },
      body: "If the quest sends you back aboard after mining quartz, check Swift’s left screen. When it reads COPPER, follow the Copper mark for wire. You can fly straight there without another pulse. On foot, walk to the mark and select Dig. If you see “Step closer”, move towards the mark. Aim down at it until the quest says “Hold”. Hold the left mouse button or R2. Keep aiming there as the soil clears. Watch the beam catch the exposed copper. The quest skips rocks in your pack or in the furnace back home, even while they melt.\nOnce you have both ores, follow Home or your shelter’s name. Land within cable reach, reconnect Swift and melt quartz and copper separately. Take the glass and wire from the furnace’s “Bars out” rows. With those and the steel bar, print the Hand lamp aboard Swift and choose Take to finish the quest.",
    },
    {
      // Runtime/JourneyQuests.cs, QuestText.cs (Copper), Substance.cs (Print.Table),
      // Crafting.cs (TakeBox), FreightPin.cs, Freight.cs, LoadSlings.cs.
      // Runtime/QuestWindow.cs (VisibleIron), QuestText.cs (DigIron, Supplies).
      heading: "Copper by air",
      keywords: ["ore box", "slings", "carbon"],
      body: "After taking the Hand lamp, you can start an optional delivery. Open Quests with F5 or More > Quests. Select “Copper by air” and choose Pin to visor.\nThe Ore box costs four steel bars and one carbon. Short of steel? Follow the Iron mark to nearby exposed rock. Choose Dig and aim at a red band. When the quest changes from “Dig one lump of iron” to a button prompt, hold the left mouse button or R2. Melt the iron with graphite for steel.\nFor carbon, take the iron out of the furnace and melt graphite alone. Take the carbon from “Bars out”. With all the supplies in your pack, the quest above the tray points you to Swift.\nAt Swift’s printer, print the marked Ore box. Choose Take with your hands free. On a friend’s ship, the captain takes the box.\nStep outside and follow SLINGS to the side opposite the door. Aim low. At “Hang it in the slings”, tap E or Square.",
      picture: {
        src: "/0511-carbon.webp",
        alt: "Four steel bars and one carbon sit in the pack. Above the furnace tray, Copper by air says to print the Ore box aboard Swift.",
      },
    },
    {
      // Runtime/QuestText.cs (Load, Return, Deliver), QuestWindow.cs (BoxMark),
      // Messages.cs (Collected), HomeBoard.cs (TipBox), OreBox.cs (QuestBits.Copper), CrewHomes.cs (ServeTip).
      heading: "Fly copper home in an ore box",
      body: "At the helm, pulse in Ore mode and follow Copper. Land and step outside. Follow the Ore box mark. Tap E or Square to let the box down. Wait for it to land, then tap again to pick it up.\nAim at dry ground within 10 m of the copper and tap E or Square to set the box down. Dig until you see “in ore box”. If you see “in Pack”, move the box closer and dig again.\nPick up the loaded box. Follow SLINGS to the side opposite Swift’s door. Aim low and tap E or Square at “Hang it in the slings”. Follow Home and land by your shelter. Let the box down and carry it to the furnace. At “Tip in”, tap E or Square. If the tray is full, set the box down and clear a slot in “Ore in”.\nKeep aiming at the furnace to see how many kilograms went in. Copper in the tray completes the quest for the whole crew, even if the furnace says “No power”.",
      picture: {
        src: "/0484-copper.webp",
        alt: "Green copper ore falls into the furnace tray. The message below the pot confirms 18 kg went in.",
      },
    },
    {
      // Runtime/JourneyQuests.cs (personal progress), Substance.cs (Print.Table), QuestText.cs.
      // GroundHand.cs (Dip), Drilling.cs (Wet).
      heading: "Oil canister",
      body: "For the optional oil trip, open Quests and pin “Oil canister”. Print a 20 L canister aboard Swift for three steel bars. Choose Take.\nAt the black seep near your first landing spot, hold the canister and aim at any wet patch within 2.5 m, even at the edge. At “Fill canister”, hold left click or R2. When the gauge rises above zero, you have oil to take home.",
      picture: {
        src: "/oil-canister.webp",
        alt: "A white canister draws oil through a hose at a seep. Its gauge reads 8.5 L.",
      },
    },
    {
      // Runtime/QuestText.cs (Quest.Oil), HomeShape.cs (HomeCost.Of), FreightEconomy.cs,
      // Items.cs (KitKg), CourierManifest.cs (Reach), HomeCraft.cs and HomeLedger.cs (Oil, Hose), QuestWindow.cs (plan.Missing).
      heading: "Oil at home",
      picture: {
        src: "/oil-tank.webp",
        alt: "A pilot pours oil from a white canister into the red inlet on top of the tank.",
      },
      body: "Open Quests and pin “Oil at home” to your visor. Bring your canister of oil back to the shelter.\nThe tank costs 15 blocks and three steel bars. Short of blocks? Read the next line on your visor. If Swift has enough, park within 60 m of home. Otherwise, land on dry ground within 150 m of SITE. At the helm, open Map > Ship > Review purchase and confirm 300 blocks for 360 cr. In a crew, the host buys them.\nBack home, put the steel in your pack. Open Craft and make an Oil tank. Equip it from your belt and place it on a clear patch of floor. Aim the canister at the red inlet and press E or Square to pour. Even a splash completes the quest.",
    },
    {
      // HomeBoard.cs (SitAtHome), CrewDisplay.cs (ChairPose), HomeShape.cs (HomeCost.Of).
      heading: "Table and chair",
      picture: photos.room,
      body: "You can furnish your shelter before or after collecting oil. Put three steel bars in your pack and open Craft. Make a Table for two bars and seven blocks, then a Chair for one bar and three blocks. Equip each from your belt and place both in the same building.\nWith empty hands, face an empty chair and press E or Square to sit. Your crewmates can see you sitting at the table.",
    },
  ],
};
