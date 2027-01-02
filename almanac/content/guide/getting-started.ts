// Install and save choices: Tools/Updater/src/view.rs, SessionDisplay.cs.
// Default controls: KeyMap.cs, Hands.cs, HandsTools.cs, Berth.cs, Inventory.cs.
// Starter stock and prices: JourneyStart.cs, HomeShape.cs (Kg minus bars), HomeWheel.cs.
// Stock purchases: FreightDepot.cs, CourierManifest.cs, FreightEconomy.cs, Items.cs (KitKg).
// Ore and power: OreDisplay.cs, Substance.cs, HomeLedger.cs, HomeBoard.cs, HomeFire.cs.
import { highPort, photos } from "../../lib/home";
import { linuxStart, windowsAndLinux } from "../../lib/platforms.mjs";

export default {
  name: "Getting started",
  since: "0399",
  // PilotExperience.cs (QuestXP, Levels), Instruments.cs (HoldHint), MakerDisplay.cs.
  changed: "0553",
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
  // Swift door, socket and printer positions: ShipType.cs. BoardingSteps.cs, WreckExit.cs, Expedition.cs (HandReach), Crafting.cs (AimPrinter).
  // HomeBoard.cs (PostPrompt, HandlePost), GroundHand.cs (Mine), GroundOre.cs (MarkedBlock), OpenDoor.cs (CallHold), QuestWindow.cs (QuestBoarding).
  // docs/download.html, HomeField.cs (rising walls), HomeWheel.cs.
  sections: [
    {
      // Tools/Updater/src/account/mod.rs (Session), draw.rs and view.rs.
      heading: windowsAndLinux ? "Start on Windows or Linux" : "Install and play on Windows",
      keywords: ["launcher", "guest", "sign in", "reserved pilot name"],
      picture: {
        src: "/0504-launcher.webp",
        alt: "The Windows launcher shows Pilot and Sign out below the Heliopause logo. Play is at the bottom left.",
      },
      body: `${windowsAndLinux ? `${linuxStart}\n` : ""}On Windows 10 or 11, choose Download for Windows. Check your browser’s downloads for HeliopauseSetup.exe from dl.playheliopause.com. If both match, double-click the file in Downloads.\nIf “Windows protected your PC” says the app is unrecognized, choose More info. The launcher is unsigned. Choose Run anyway only if you trust the download. If Windows reports a threat or blocks the app, stop and leave protection on.\nCheck the download size above Install, then choose Install.\nWhen the launcher says “Ready to play”, choose Play to fly as a guest.\nTo fly under your reserved name, choose Sign in below the logo and finish in your browser. Wait for your name to appear in the launcher, then choose Play.\nNext time, open Heliopause from the Start menu to check for updates. Downloads pause while you play and resume when you quit. If you chose Pause, choose Resume in the launcher.\nChoose Make a report to save a ZIP on your desktop. Review it before sharing.`,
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
        ...(windowsAndLinux ? [] : ["Mac loading pause"]),
      ],
      picture: {
        src: "/0413-menu.webp",
        alt: "New journey is highlighted above Creative in the menu beside Kestrel on the dunes.",
      },
      body: `In the game, choose New journey. On Windows your ship stays in view while the game loads. On Direct3D 12 and Vulkan, “Preparing shaders” gets the flight graphics ready before you enter the cabin.${windowsAndLinux ? "" : " On Mac, New journey now skips the long pause just before you see the door."}\nThe game saves as you go. Next time, check your ship and location beside Continue.\nYou wake in Swift’s bunk on Vesper. Look at the top left of your visor for First iron. Your visor follows each unfinished quest automatically through “A light to carry”.`,
    },
    {
      // CrewParty.cs (LockedFor), CrewDoor.cs (ForDeck), HomeField.cs (ShipNear).
      // Expedition.cs (StartingOutfit), Dressing.cs (FurnishCloset), Outfit.cs.
      // PlaceMarks.cs and QuestWindow.cs (FirstIronMark, StarterRock).
      // Runtime/QuestText.cs (LeaveShip, SideDoor, LandingStep), QuestWindow.cs (AnswerMissedUse).
      // JourneyStart.cs (WakeInSwift), Berth.cs (Morning, FinishWake), Expedition.cs (Use.CargoDoor).
      heading: "Step outside Swift",
      keywords: ["bunk", "cabin door", "side hatch", "First iron", "Door marker"],
      picture: {
        src: "/0544-cabin-door.webp",
        alt: "The “E Open” prompt appears on Swift’s wood-panelled cabin door beside the light switch.",
      },
      body: `Open the cabin door
You stand up facing the cabin door. For more light, tap the switch beside it.
When you see “Open”, tap E or Square.
Walk through with WASD or the left stick.
Turn with the mouse or right stick to follow the gold “Door” marker.

Leave through the side door
Face Swift’s side door. Tap E or Square to open it.
“Close door” means the way is open.
Walk outside with W or the left stick. The marker changes to “Iron”.
You can breathe on Vesper in your jacket and boots. Leave the cabin suit in Swift’s hold.

Door still shut?
“Step closer to the door” or “Aim at the door”. Walk up to the mark and face it.
“Hold for options”. Hold E or Square for the door menu.

Already at the helm?
Follow the descent cues to flat, dry ground.
Release thrust. When prompted, tap X or Circle once to brake.
Wait for Swift to slow down. Lower the gear with L or D-pad up if needed.
Tap or hold C or L2 as the visor says.
Once Swift settles, press F or Triangle to stand.

In a crew
Once you’ve landed, tap E or Square to open a friend’s locked side door from inside.`,
    },
    {
      // QuestWindow.cs (ApproachReach), Groundwork.cs (IronApproach).
      // Landmark.cs (DepositSigns), HandheldScanner.cs (ReadOre), OreDisplay.cs.
      // QuestText.cs (Quest.Iron), HandsTools.cs (BeltButton), JourneyQuests.cs.
      // Leap.cs (Catch), Hands.cs (Act.Jump, CanResume), GroundHand.cs (lastChip), ClawRig.cs, GroundOre.cs (OrePin, QuestEdge).
      heading: "First iron",
      keywords: ["Dig up iron", "Banded iron"],
      picture: {
        src: "/0472-iron.webp",
        alt: "Three gold stripes mark a dark rock above “Iron 8 m”.",
      },
      body: `Select Dig
Select the multi-tool with 1 or the button shown for its slot on your visor.
Hold the backtick key (\`) or D-pad down. On a US keyboard it’s just left of 1.
Point up to Dig with the mouse or right stick, then release.

Collect one lump
Walk to the three diagonal stripes marked “Iron”.
Within 40 m the mark can shift to exposed rock. Follow it.
Aim at a red band. Look for “Fe”, the symbol for iron, on the tool’s round screen.
When the visor says “Hold”, hold the left mouse button or R2.
The ring closes and the percentage under Fe starts over.
A knock means the iron is in your pack.

Left your multi-tool in Swift?
Stand by the side door and press Tab or D-pad up.
Move the multi-tool from Swift’s hold to your pack.
If it’s off your belt, move it to a belt slot.

Trouble digging?
“Too far away”. Move closer and aim lower.
“Too close”. Step back and aim at the band again.
“Switch from Level to Dig”. If prompted, press R or R3.
“SOIL”. Aim at a red band. From rusty ground, look uphill for chipped ridges.
Lost your grip? Keep aiming at the same spot and press again right away.

Stuck in a pit?
In a pit up to 2 m deep, walk into the wall and tap Space or Cross to catch the rim.
Can’t reach it? Step back and dig a ramp.`,
    },
    {
      // JourneyQuests.cs (AdvanceQuestPin), QuestWindow.cs (QuestVisible), QuestText.cs and KeyMap.cs.
      // CrewGear.cs (FirstIron), CrewDoor.cs (StartingQuest).
      heading: "How much iron is enough?",
      picture: {
        src: "/0456-quests.webp",
        alt: "Five quests have ticks. A gold diamond marks First steel as the current quest.",
      },
      body: `Check the tick
First iron ticks off. Its 40 XP earn your first level and one pilot point.
Two seconds later, “Your first building” takes its place.

Check your pack
One lump of iron starts a melt. Gather four (12 kg) to use a whole lump of graphite.
Open your pack with Tab or D-pad up.
Choose Attributes if you see storage. Select +1 to spend the point or close the pack to keep it.

In a crew
A friend’s lump can advance your visor. Only the miner gets the iron, tick and quest XP.
For your own tick, open Quests and select First iron.
Choose “Pin to visor” and dig your own lump.
Once you pin it, another pilot’s first lump won’t move your mark.`,
    },
    {
      // QuestText.cs (Quest.Room), Items.cs (Building crate), HomeBuild.cs (Ready), HomeFrames.cs (Hints), HomeYard.cs (AroundSwift), HomeLedger.cs (Explain).
      heading: "Your first building",
      picture: {
        src: "/0486-socket.webp",
        alt: "The Shelter socket marker points to the cable beside the double doors. The quest says to stow it because Swift is too far away.",
      },
      body: `Place the Building crate
Pick flat ground on Swift’s left, opposite the steps, within reach of the 30 m cable.
Stand on the side where you want the door.
Close your pack. Press 3 or use the button on your visor to select the Building crate.
Aim at clear ground. Left-click once or press R2 to place the whole shelter.

Take the power cable
Free your hands. Follow “Shelter socket” to the right of the door.
Step close and aim at the socket.
At “Take the power cable”, tap E or Square. Look for “Ship socket”.

Connect the power cable
Walk to Swift’s left side, opposite the steps.
If the hull blocks you, follow “Walk around Swift’s nose” or “Walk around Swift’s tail”.
Aim at the low socket toward the tail from close by.
At “Connect the power cable”, tap E or Square once.
The lamp above the shelter door lights up. “Your first building” ticks off.
Face the door and tap or hold E or Square to open it. Follow Home on later trips.

Cable too short?
“Swift is too far” or “Cable tight”. Return to “Shelter socket” beside the door.
Aim at the socket. At “Stow the power cable”, tap E or Square.
Park Swift closer, then take the cable again.

Can’t place the crate?
“Too close to the ship”. Aim farther from Swift.
Crate missing from your belt? Select it in your pack.

In a crew
If the socket names a crewmate, they have the cable. Let them connect it.`,
    },
    {
      // Runtime/Inventory.cs (DrawPackCraft, ReadPad), DroppedItems.cs, CrewPiles.cs, HomeCraft.cs (Destination), HomeBuild.cs (CarryingCase).
      // JourneyQuests.cs (CheckWorkshop), QuestText.cs (FitStep, Short), HomeLedger.cs (HomeCable.Length).
      heading: "A furnace at home",
      picture: {
        src: "/0458-craft.webp",
        alt: "Furnace is selected in Craft. It costs 110 of Swift’s 180 blocks. A gold diamond marks Craft furnace.",
      },
      body: `Craft the furnace
Inside the shelter, press Tab or D-pad up to open your pack.
Choose Craft, then select Furnace.
Choose “Craft furnace”. That spends 110 blocks and leaves 70.

Place the furnace
Check the belt slot the Building crate left empty.
If the furnace is in your pack, select it and choose “Move to belt”.
Close the pack. Equip the furnace with the belt number or button shown.
Aim at the shelter floor. Move the preview away from the door if it won’t fit.
Left-click or press R2 to place the furnace.
“A furnace at home” ticks off. If Swift supplies power, “Power the furnace” ticks off too.

Can’t craft?
Still holding the plug? Aim at “Shelter socket” and tap E or Square to stow it.
Pack full? Store a stack or select one and drop it with Q or R3.
Missing blocks? Land your own Swift on dry ground within 60 m of home.
At touchdown, press I or D-pad left if asked to stop the engines.
Still short? Land near SITE. At the helm, choose Map → Ship → Review purchase.

In a crew
Boarding a friend’s Swift won’t give you their blocks. Ask the host to buy more.`,
    },
    {
      // QuestText.cs (MeltCost, WorkshopShort, Heat), JourneyNext.cs (Workshop).
      // Runtime/JourneyStart.cs (bay), Journey.cs (BaySchist), PlaceMap.cs (RememberHome), QuestText.cs (AtOre, FlightStep, Mine, SurfaceFlight, ReleaseThrust, LandingStep).
      // QuestWindow.cs (HelmMark), SwiftModel.cs (AimChair), OreSweep.cs, FreightPin.cs (OreLead).
      // ProximityFlight.cs (LevelApproachDistance), QuestText.cs (SurfaceFlight, LandingStep).
      // QuestText.cs (Mine, SelectDig, Equip), GroundTool.cs (Range).
      // CrewGear.cs (FirstGraphite).
      heading: "Find graphite",
      picture: {
        src: "/drawing-0466-survey.webp",
        alt: "At the main landing site, quartz lies north of Swift, graphite farther north and copper southeast.",
      },
      body: "If you’re following “Find graphite” automatically, your visor switches to “Power the furnace” when another Swift pilot finds their first Graphite. To get your own tick, pin “Find graphite” again. Once you pin it, another pilot’s first lump won’t move your mark.\nAt “Find graphite”, go around Swift to the light above the side door. If the door is shut, tap E or Square to open it. Walk up the middle of the steps. An amber glow under the door means the steps are blocked. Walk straight into the low sill. From a pit, look up and tap E or Square at “Climb aboard”. If you see “Helm door”, face it and tap E or Square to open it. At “Helm”, aim at the pilot seat and press E or Square to sit down. At “Unload cargo before lift-off”, leave cargo on the ground. For a box in the slings, step outside, aim at the box and tap E to lower it. If Swift is buried, start the engines and hold Space or R2 to pull free. Check the right screen for Ore. If it reads Wildlife, switch with N or D-pad down → More → Scanner mode. If Graphite is already marked, follow it. Otherwise scan for ore with Tab or D-pad down → More → Scan pulse. Look for two stacked layers beside “Graphite” on the right screen. Follow the Graphite arrow. Match the distance on the marker to the one on your quest. Other ores may show only a symbol. Aim at one to see its name and distance. Another pulse keeps the same find even if you’ve flown closer to another deposit. On a new solo journey in the western bay, look about 600 to 700 m from your landing site. Elsewhere, follow the distance on the marker.\nStart the engines with I or D-pad left. Hold Space or R2 to lift off. When the visor says to climb, keep holding to clear the trees. If you’re upside down, press R once or choose D-pad down → More → Level the ship. Wait for Swift to level out. Turn with the mouse or right stick. With mouse steering off, use the left and right arrow keys. Fly forward with W or the left stick.\nAt “Get ready to brake” or a cue to coast, release W or centre the left stick. Let go of climb and descent. If you see a countdown, wait for “Tap”. Swift sounds a warning at the brake cue. Tap X or Circle once. If Swift is already braking, wait. If you stop short, follow the arrow again. If you overshoot, wait for HOLD and turn as directed before flying forward again.\nAt GEAR 4/4, leave the legs down. At GEAR UP, follow the descent cues. Hold C or L2 to descend, release to coast and brake when prompted. At “Lower the landing gear”, press L or D-pad up. Watch the visor as you descend. A fast descent brings the brake cue sooner. If the visor calls for another brake before landing, tap X or Circle once and wait. Watch the cue for C or L2. At “Tap”, use short taps to descend. At “Hold”, hold only that control over flat, dry ground until touchdown. Release early to hover.\nPress F or Triangle to stand. If Swift shows “Still” and a height, you’re hovering. Finish landing and try again. Follow the arrow to the side door. Press E or Square if it’s closed and walk out. Outside, the arrow points to the ore. Look for silver folds in dark Graphite schist under the stacked layers. On new solo journeys in the western bay, it sticks up above the soil. Walk within 6 m of the Graphite mark. If it shifts to exposed rock, aim there. Follow the visor prompt to equip the multi-tool. To switch to Dig, hold the backtick key (`) just left of 1 on a US keyboard or D-pad down, move up and release. Follow any left or right cue. Step closer or aim down at the Graphite mark as directed. If you see “Switch from Level to Dig”, press R or R3. At “Hold”, hold the left mouse button or R2 on the exposed rock or the mark. Aim at the quest mark so the beam tries nearby exposed Graphite first. A depth in metres means the rock is buried. If you dig a hole first, keep aiming at the mark. At “Too far away”, step closer and aim down again. Stop when a lump reaches your pack.",
    },
    {
      // QuestText.cs (ReturnHome, SurfaceFlight, LandingStep, LeaveShip), PlaceMap.cs (HomeLabel, ReturnMark, Travel), HomeLedger.cs (HomeCable.Length).
      // Expedition.cs (OfferGroundPickup, OfferReturn), OpenDoor.cs (CallHold).
      heading: "Fly home with graphite",
      picture: {
        src: "/start-door.webp",
        alt: "Two orange-edged steps lead up to Swift’s open side door. A lamp lights the sill.",
      },
      body: "Lost Swift? Your visor normally points to Home once you have a shelter. Without a home here, it points to parked Swift. If it points elsewhere, press M, select Swift’s arrow and choose Follow landing spot. Close the map with Escape or Circle. Walk to Swift’s side door. The flag stays here after takeoff. Before boarding, reopen the map, select the flag and choose Stop following to restore Home.\nStuck outside with Swift landed? Empty your hands and look away from anything you can use. Under the hull or in a deep pit, stand still and hold E or Square for one second, even without a prompt. Elsewhere, push against the obstacle for two seconds without moving, then hold E or Square while still pushing. You can’t call from inside a home.\nBack at the helm, follow the visor to Home or the name you gave your shelter. Start the engines and lift off. Follow the turns and climb when prompted. Release W or centre the left stick when prompted. Let go of climb and descent. If you see a countdown, coast until “Tap”. At the brake cue, tap X or Circle once and wait for Swift to slow down.\nAim to park with Swift’s left socket within 30 m of the shelter socket. Once you start down near Home, the visor keeps guiding you through braking and gear changes. When prompted, lower the gear with L or D-pad up. Brake again only if prompted. Tap C or L2 if prompted to descend in short steps. When the visor says to hold to land, keep C or L2 down until touchdown. If asked to stop the engines after landing, press I or D-pad left. When Swift settles, check the visor. If “Power the furnace” or “First steel” says the cable can’t reach Swift, start the engines if needed and hold Space or R2 to lift off. Park closer to the shelter or power post.\nOnce in reach, press F or Triangle to leave the helm. Walk to the side door, open it with E or Square if needed and step outside.",
    },
    {
      // ShipType.cs (Swift.Side and Swift.Port), QuestText.cs (Arrival, ReturnHome, Heat, Charge, Quest.Power, Quest.Steel), HomeCraft.cs, HomeBoard.cs (Lever).
      // HomeBoard.cs (PumpCableStow), HomeLedger.cs (CableAsk), HomeYard.cs (AroundSwift, CarryPrompt), HomeLedger.cs (Explain).
      // MakerDisplay.cs and Crates.cs name the furnace output rows.
      // Runtime/JourneyQuests.cs (CheckRoom, CheckPower), HomeLedger.cs, QuestWindow.cs (WorkshopMark).
      heading: "Power the furnace",
      picture: photos.port,
      body: "Takeoff drops the cable. Boarding with the plug drops it too. Reconnect Swift even if “Power the furnace” already has a tick and your visor says “First steel”. Follow “Power cable” to the loose plug. Free your hands, step close and aim at it. At “Take the power cable”, tap E or Square.\nCan’t see the plug in the grass? Aim at the socket beside the shelter door. Tap E or Square at “Wind in the power cable”, then tap again to take it.\nFollow “Ship socket” to Swift’s left side, opposite the steps. If Swift blocks the way, follow “Walk around Swift’s nose” or “Walk around Swift’s tail”. Step close and aim at the socket. Press the same button at “Connect the power cable”. The shelter light comes back on. If a crewmate has the cable, wait for them to connect it. If they disconnect, follow “Power cable” to pick it up.\nIf “Fly back” still shows at the shelter, check where you left Swift. To free your hands, aim at the shelter socket or power post and tap E or Square to stow the power cable. At “Swift is too far”, park her within 30 m of the socket. At “Oil pump connected”, stow it first, then follow the mark to the pump and press E or Square to unplug it. Go back for the power cable.\nNo shelter socket or home power? Craft a Power post in your pack for 60 blocks. Move it to your belt, equip it and place it on Swift’s left, opposite the steps. Press E or Square at the post to take the cable and again at Swift to connect.\nIf the visor marks “Power post lever”, press E or Square twice from off or once at “Let the ship charge your home”. Look for “The ship is charging your home”. If the furnace still needs more power, check Swift’s power.",
    },
    highPort,
    {
      // Runtime/Substance.cs (Smelt.Table, Batch), Maker.cs (Quest.Steel), QuestText.cs (Heat, Melt), QuestWindow.cs (TrayTarget).
      // MakerSound.cs (Bars), MakerFurnace.cs, HomeFire.cs (Waits).
      heading: "First steel",
      picture: photos.furnace,
      body: "At “Door around corner”, follow the marker around the shelter. Step inside and follow “Furnace”. With empty hands, press E or Square at the furnace. Shift-click one lump of Iron or select it and press Triangle to move it to “Ore in”. When the quest asks for Graphite, move one lump there too. Each melt uses one lump of Iron and a quarter of a lump of Graphite. Look for “Making Steel” once the melt starts. Close the furnace window. Look at the glass above the pot for the progress bar and seconds left. Listen for a ring as the steel lands in “Bars out”. When “Ore in” is empty, the glass lists the finished bars above “Ready to take”. The first bar in the tray completes First steel and earns 40 XP. Reopen the furnace with E or Square. Shift-click or press Triangle to take steel from the lower rows marked “Bars out”.",
    },
    {
      // Maker.cs (CopperForWire), MakerDisplay.cs, LoadSlings.cs, Latch.cs (ScanPress).
      // Runtime/QuestText.cs (LightStep, Gather), Crafting.cs (Plain), Ore.cs, Substance.cs (Print.Table).
      heading: "A light to carry",
      picture: {
        src: "/0437-quartz.webp",
        alt: "A row of white quartz blades stands out against the grass on Vesper.",
      },
      body: "Save one steel bar for the Hand lamp. You’ll also need one glass and one wire.\nIf Copper is nearby, you can mine it first. If the next ore is far away, follow the marks to Swift’s side door and then the helm. Check that the scanner is set to Ore. If Quartz is already marked, follow it. Otherwise send a scan pulse. Start the engines with I or D-pad left. Hold Space or R2 to lift off. Follow the “Quartz” arrow. Release thrust at “Get ready to brake”. If “Coast” shows a countdown, wait. When asked to tap the brake, press X or Circle once. Land beside the reef. Leave the helm and walk out through the side door. Walk to the Quartz mark. If the tool is blocked, step to one side for a clear view of the rock. At “Choose Dig”, switch the multi-tool to Dig. Follow the visor’s directions left or right and aim down at the mark. At “Hold”, hold the left mouse button or R2 on the Quartz reef for glass.",
    },
    {
      // Runtime/QuestText.cs (Missing, InFurnace, Melt), JourneyQuests.cs (Personal).
      // GroundHand.cs (Look), GroundOre.cs (TargetEdge), HandheldScanner.cs (SurfaceOre).
      // Runtime/OreDisplay.cs, OreSweep.cs (FollowingSelection).
      // Wares.cs (Dim), MakerDisplay.cs (DrawPrinter), QuestWindow.cs (QuestPrint), Crafting.cs (UpgradeSlot), ClawRig.cs.
      heading: "Gather copper for wire",
      picture: {
        src: "/0528-copper.webp",
        alt: "Blue and green crust runs along the cracks between brown copper rocks.",
      },
      // QuestWindow.cs (PrinterApproach).
      body: "If the quest sends you back aboard after mining quartz, check Swift’s right screen. Look for COPPER. If you picked Quartz on the screen yourself, it can still point to Quartz. Follow the quest’s Copper mark for wire. You can fly straight there without another pulse. On foot, walk to the mark and select Dig. At “Step closer”, move toward the mark. Aim down at it. At “Hold”, hold the left mouse button or R2. Keep aiming there as the soil clears. Look for green and blue seams crossing on loose copper. Keep digging until the quest sends you home. One lump of poor Copper can fall short of one Wire. The quest counts what you’ve packed and what’s melting at home.\nOnce you have both ores, follow Home or your shelter’s name. If Swift is still plugged in, walk back. Otherwise fly back, land within cable reach and reconnect Swift. Check the power before loading the furnace. Melt Quartz for glass and Copper for wire. If “Next Wire” shows a percentage and there’s no Wire in “Bars out”, add another lump of Copper. Take the glass and wire from the furnace’s “Bars out” rows. Bring both and the steel bar to Swift. Follow “Around Swift” to “Side door” and walk inside. The printer faces the side door across the cabin. Step within 2 m and aim at it. At “Open the printer”, tap E or Square. With “A light to carry” pinned, Hand lamp comes first. Choose Print, then Take to finish the quest. Equip the lamp and aim at a nearby wall. The cool white beam dims up close. In a pit, the work light dims when you switch the Hand lamp on. Switch it off and the work light still lights the wall. At night the light on the back of the lamp fades to amber.\nWant to mine and dig faster? Bring your multi-tool and one more steel bar to Swift’s printer. Select “Upgrade multi-tool” and press Print. When it finishes, press “Upgrade multi-tool”. Look for amber fins beside the round screen and a + on the belt icon.",
    },
    {
      // Runtime/JourneyQuests.cs, QuestText.cs (Copper), Substance.cs (Print.Table),
      // Crafting.cs (TakeBox), FreightPin.cs, Freight.cs, LoadSlings.cs.
      // Runtime/QuestWindow.cs (VisibleIron), QuestText.cs (DigIron, Supplies).
      heading: "Copper by air",
      keywords: ["ore box", "slings", "carbon"],
      body: "After taking the Hand lamp, you can start an optional delivery. Open Quests with F5 or More > Quests. Select “Copper by air” and choose Pin to visor.\nThe Ore box costs four steel bars and one carbon. Short of steel? Follow the Iron mark to nearby exposed rock. Choose Dig and aim at a red band. When the quest changes from “Dig one lump of Iron” to a button prompt, hold the left mouse button or R2. Melt the iron with graphite for steel.\nOnce you have four bars, shift-click any Iron left in “Ore in” or select it and press Triangle. Leave Graphite alone in the furnace for carbon. Take the carbon from “Bars out”. With all the supplies in your pack, the quest above the tray points you to Swift.\nAt Swift’s printer, print the marked Ore box. Choose Take with your hands free. On a friend’s ship, the captain takes the box.\nStep outside and follow SLINGS to the side opposite the door. Aim low. At “Hang it in the slings”, tap E or Square.",
      picture: {
        src: "/0511-carbon.webp",
        alt: "Four steel bars and one carbon sit in the pack. Above the furnace tray, Copper by air says to print the Ore box aboard Swift.",
      },
    },
    {
      // Runtime/QuestText.cs (Load, Return, Deliver), QuestWindow.cs (BoxMark),
      // Messages.cs (Collected), HomeBoard.cs (TipBox), OreBox.cs (Reach, QuestBits.Copper), CrewHomes.cs (ServeTip).
      heading: "Fly copper home in an ore box",
      body: "At the helm, switch to Ore and follow Copper. If there’s no mark, press Tab or choose More → Scan pulse. Land and step outside. Follow the Ore box mark. Tap E or Square to let the box down. Step aside so the box can come down. Once it lands, tap again to pick it up.\nAim at dry ground within 10 m of the copper and tap E or Square to set the box down. If asked to move it closer, pick it up with the same button and set it beside the rock.\nIf Dig is ready, aim straight at the copper. At “Choose Scan”, hold the backtick key (`) just left of 1 on a US keyboard or D-pad down, point right and release. Hold the left mouse button or R2 at the mark until you see “Copper”. A reading like “0.6 m down” or “0.6 m in” tells you how much ground covers the ore. Stay there when you release. “Choose Dig” stays on the visor. Open the ring again, point up and release.\nStep closer or aim down if prompted. At “Hold”, hold the left mouse button or R2 on the copper until you see “→ ore box”. If you see “→ Pack”, move the box closer and dig again.\nPick up the loaded box. Follow SLINGS to the side opposite Swift’s door. Aim low and tap E or Square at “Hang it in the slings”. Follow Home and land by your shelter. Let the box down and carry it to the furnace. At “Tip in”, tap E or Square. If the tray is full, set the box down and clear a slot in “Ore in”.\nKeep aiming at the furnace to see how many kilograms went in. Copper in the tray completes the quest for the whole crew, even if the furnace says “No power”.",
      picture: {
        src: "/0484-copper.webp",
        alt: "Green copper ore falls into the furnace tray. The message below the pot confirms 18 kg went in.",
      },
    },
    {
      // Runtime/JourneyQuests.cs (CheckPack, AnnounceQuests), Substance.cs (Print.Table), QuestText.cs.
      // GroundHand.cs (Dip), Drilling.cs (Wet).
      heading: "Oil canister",
      body: "For the optional oil trip, open Quests and pin “Oil canister”. Collect three steel bars from the furnace. Print the 20 L Oil canister aboard Swift. The quest ticks when your printer finishes. Choose Take. A canister you pick up also counts.",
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
      body: "Pin “Oil at home”. If you chose Take at the printer, “Carry an oil canister” is already ticked. Otherwise, pick up the canister where you left it. If you can’t see the black seep, sit at the helm, switch to Ore and send a scan pulse. Follow Oil to the seep.\nSelect the canister and aim at the wet middle of the seep within 2.5 m. At “Fill canister”, hold the left mouse button or R2. Once the gauge rises above zero, bring the oil home.\nThe tank costs 15 blocks and three steel bars. Short of blocks? Read the next line on your visor. If Swift has enough, park within 60 m of home. Otherwise, land on dry ground within 150 m of SITE. At the helm, open Map > Ship > Review purchase and confirm 300 blocks for 360 cr. In a crew, the host buys them.\nBack home, put the steel in your pack. Open Craft and make an Oil tank. Move it to your belt, equip it and left-click or press R2 to place it on a clear patch of floor. Follow the visor to select a canister with oil. If it’s in your pack, move it to your belt first. Aim it at the red inlet and press E or Square to pour. Even a splash completes the quest.",
    },
    {
      // HomeBoard.cs (SitAtHome), CrewDisplay.cs (ChairPose), HomeShape.cs (HomeCost.Of).
      heading: "Table and chair",
      picture: photos.room,
      body: "You can furnish your shelter before or after collecting oil. Put three steel bars in your pack and open Craft. Craft a Table for two bars and seven blocks and a Chair for one bar and three blocks. Either can go first. Move each to your belt, equip it and left-click or press R2 to place it on the floor. Both must be in the same building.\nWith empty hands, face an empty chair and press E or Square to sit. Your crewmates can see you sitting at the table.",
    },
    {
      // Runtime/QuestText.cs (RidgePlan, AtRidge, LookingBack), ShipAir.cs (RefreshAir).
      heading: "How high can I land?",
      picture: {
        src: "/0543-ridge.webp",
        alt: "How high can I land? in Quests lists the climb, landing and look back at Home.",
      },
      body: "After taking the Hand lamp, pin “How high can I land?” in Quests. You can skip the ore box and oil trips. Board your own Swift and close the side door before takeoff. Pick any ridge at least 100 m above Home. The High ground mark is one suggestion. Land on a flat patch.\nIf the air outside is thin, press Tab or D-pad up and put on the cabin suit from the hold before opening the door. Step outside, close any open menus and centre the Home mark in your view. Stay within 100 m of Swift until you see the tick. Come back aboard and close the door to seal Swift again.",
    },
    {
      // JourneyQuests.cs (Available), QuestText.cs (Linger, SuitWorkshop).
      heading: "Long enough to linger",
      picture: {
        src: "/start-suit.webp",
        alt: "A pilot in a field suit stands in the grass with the visor open.",
      },
      body: "A full field suit gives you more time outside Swift in orbit. In Quests, pin “Long enough to linger” to gather ore, then “A workshop for suits” to power a large printer. Both are optional. Scan for the ore on your visor. It changes as you dig because richer ore makes more bars. Bring the last load home. Your pack, Swift’s hold, ore boxes and stores at home all count.",
    },
    {
      heading: "A workshop for suits",
      picture: photos.furnace,
      body: "Put Iron in the furnace before Graphite so the furnace makes steel. Copper makes wire and Quartz makes glass. Take the bars to your own Swift. Choose Large printer at the ship printer, then Print. It also uses building blocks. Watch the part grow on the printer screen beside the time left and power draw. Take the finished printer, move it to your belt and place it on a finished floor at home. Connect the shelter to Swift if the printer has no power. One powered printer counts for the whole crew.",
    },
    {
      heading: "Dressed for vacuum",
      // Substance.cs (Print), QuestText.cs (Quest.Vacuum, Quest.Orbit), JourneyQuests.cs, LumenQuests.cs.
      picture: photos.suit,
      body: "At a powered large printer, choose Field suit. It takes eight carbon, two steel, two glass and two wire. Leave two pack slots free to take it. Select it in your pack and choose Put on. Board Swift and let the tank fill. The quest compares both suits at your breathing rank and shows how long you have in orbit before the tether reels you in.",
    },
    {
      heading: "Let go of thrust",
      picture: {
        src: "/0547-orbit.webp",
        alt: "Vesper’s blue horizon curves across Swift’s windscreen. Flight reads ORBIT and the quest says “Switch off the engines.”",
      },
      body: "Pin this trip after making the Hand lamp. Close the door and climb above Vesper’s air. If Flight calls for brakes, brake and hold to lose your upward speed. Point along the horizon and fly forward. Flight shows which way to turn and how much sideways speed to add. At ORBIT, let go of thrust. Press I or hold D-pad left to switch off the engines. The tick comes when the engines stop.",
    },
    {
      // QuestText.cs (NosePlan), JourneyQuests.cs (sawSwift), LineDisplay.cs and Hands.cs (Reel).
      heading: "Over the nose",
      picture: {
        src: "/0339-latch.webp",
        alt: "A gloved hand grips one case. The tether leads back to Swift, where another case hangs in orange straps.",
      },
      body: "In daylight above Vesper, leave the helm of your own Swift. Put on a suit from your pack or Swift’s hold and let it fill. Shut the helm and cabin doors. Open the side door and step out on the tether. Drift up past Swift’s nose and look back at the ship. Hold F or L2 to haul yourself back to the door. Step inside and close it. The tick appears when your suit starts refilling or is already full.",
    },
    {
      // StarMap.cs (SetWaypoint), HelmPointer.cs (Command), LumenQuests.cs.
      heading: "A second horizon",
      picture: {
        src: "/0392-lumen.webp",
        alt: "Golden cloud banks stretch across Lumen beneath a thin blue rim of atmosphere.",
      },
      body: "After the Hand lamp, pin this trip in Quests. From orbit, choose Lumen on the map, set the waypoint and choose Align + warp. If Swift is already aligned, choose Warp. If the path is blocked, watch Navigation for a wait or a world to visit first. Brake on arrival. Follow Low ground or land anywhere dry with breathable air.",
    },
    {
      heading: "Breath on Lumen",
      picture: {
        src: "/start-door.webp",
        alt: "Two orange-edged steps lead up to Swift’s open side door. A lamp lights the sill.",
      },
      body: "Put on a suit and check the air and temperature at the side door. Step onto dry ground in breathable air. Come back inside and seal the ship. Leave Ventilation on until your suit is full. Each pilot takes their own walk.",
    },
  ],
};
