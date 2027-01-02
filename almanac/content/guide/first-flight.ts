// Runtime/Expedition.cs (StillUp), Hands.cs (Leave), CrewSession.cs (JoiningQuest), CrewDoor.cs.
// Limits, suits and keys: lib/start.ts. Steps: FlightHint in Instruments.cs, SessionDisplay.cs,
// JourneyStart.cs, docs/flight-guide.md. Waking up: Dressing.cs. Friends: CrewMenu.cs. Controller: HandsDisplay.cs,
// Rumble.cs, HandsFeel.cs, TrikeAudio.cs and SettingsTable.cs (Comfort). Pictures: Snapshots.cs, HandsPad.cs, ShotReview.cs.
import { omitted, text } from "../../lib/game";
import { photos } from "../../lib/home";
import { altKey, windowsAndLinux } from "../../lib/platforms.mjs";
import { system } from "../../lib/source";
import { deeds, flightCues, limits, suits, terrainRadar } from "../../lib/start";

const nameRanges = text("CrewDisplay").match(/NamesWithin=(\d+), NamesLooked=(\d+)/);
const cabin = suits.find((s) => s.name === "Cabin suit");
// Keep these answers in the game export and search while the website shows them on Launch help.
export const startupHelp = [
  {
    // Tools/Windows/GraphicsCheck.cs (Warn, Check). Tools/Updater/src/store.rs (windows_ended),
    // view.rs and trouble.rs supply the launcher's message and report button.
    heading: "If the game closes at startup on Windows",
    keywords: ["Intel driver warning", "crash on launch", "won’t start", "launcher"],
    body: "On Vulkan, Heliopause asks “Try anyway?” if it detects an Intel graphics driver at version 30.0.101.1191 or earlier. Yes starts the game despite the risk of a crash. Choose No to quit, install the latest graphics driver from Intel, then restart your PC.",
    picture: {
      src: "/0370-driver.webp",
      alt: "At the Intel warning, choose No, update the driver, restart the PC and press Play.",
    },
  },
  {
    // Tools/Updater/src/store.rs (windows_ended), platform/windows.rs (active_cards).
    heading: "The game closed three times",
    body: "The Windows launcher shows this message after three crashes in a row on the same build, each less than two minutes after launch. It suggests a driver problem even on other brands of graphics card. Update the driver for the card it names, restart your PC and press Play. If the game still closes, choose Report a problem. If you have an earlier build, wait for any update to finish, choose Back to build and press Play.",
    picture: {
      src: "/0370-retry.webp",
      alt: "Three consecutive crashes before the two-minute mark lead to driver advice and Report a problem.",
    },
  },
];

export default {
  name: "First flight",
  keywords: [
    "Almanac F1 touchpad scanner jump uphill",
    windowsAndLinux
      ? "Mac macOS Windows Linux requirements take off lift off launch"
      : "Mac macOS Windows requirements take off lift off launch",
    "automatic resolution picture size blurry graphics vsync Match the screen",
    windowsAndLinux ? "fullscreen windowed Alt+Enter" : "fullscreen windowed Alt+Enter Ctrl+Cmd+F",
    "coast drift hover sinking slow down stop landing gear Join mega server",
    "parked ships reconnect fuel cells",
    "download install controls keys keyboard controller swap buttons multiplayer friends host join land",
    "rumble vibration vibrate gamepad playstation PS5 DualSense red light bar xbox screenshot picture photo shot note review",
    "breathe oxygen air cold heat shiver gasp thin air vacuum blackout quit Cross die death crash lost",
    ...deeds.map((d) => d.title),
    ...suits.map((s) => s.name),
  ],
  since: "0008",
  // Runtime/Expedition.cs (ReachFor, Use.Parked), CrewParked.cs (AtParkedDoor), OutsideAir.cs.
  changed: "0553",
  related: [
    "swift",
    "soil-press",
    "vesper",
    "sealing-foam",
    "shelter",
    "robot",
    "furnace",
    "power-post",
    "home-panel",
    "freight",
    "liquids",
    "vesper-plants",
    "cellarer",
    "thimbleback",
    "foldray",
    "home",
    "room",
  ],
  summary: "Your first flight starts in Swift on Vesper.",
  action:
    "At the helm, press I or D-pad left to start the engines. Hold Space or the right trigger (R2 on PlayStation, RT on Xbox) to rise above the trees. Release to coast. Press X or H to brake and hold, or Circle on a controller.",
  facts: [
    ["Needs", windowsAndLinux ? "Windows 10 or 11 or Linux" : "Windows 10 or 11", "(64-bit)"],
    // Runtime/FlightOptions.cs, KeyMap.cs and SettingsMenu.cs (ToggleScreen).
    ["Toggle full screen", "Alt+Enter", "on Windows"],
    cabin ? ["Air in the cabin suit", String(cabin.minutes), "minutes"] : omitted,
    limits ? ["Safe touchdown on land", `under ${limits.touch}`, "m/s"] : omitted,
  ],
  hero: {
    src: "/start-hover.webp",
    alt: "Swift hovers just above the grass with its landing legs folded away.",
  },
  // Runtime/HandsFeel.cs (Feel, Calm), Expedition.cs (AirWarning, RefillingSuit).
  drawing: {
    src: "/suit-air.svg",
    alt: "PS5 DualSense light bars on either side of the touchpad",
    caption:
      "When your suit runs low on air, the PS5 controller lights turn red even with rumble off. Return to the ship and shut the door. Watch the air time rise on the lower left of your screen. The lights turn blue when the warning clears or you pause.",
  },
  sections: [
    ...startupHelp,
    {
      // Runtime/Instruments.cs (FlightHint), SettingsMenu.cs and SettingsTable.cs.
      // Runtime/SettingsMenu.cs (pause during graphics checks).
      heading: "Find a flight hint",
      keywords: ["paused", "settings", "missing hints"],
      body: "Press Esc during a flight. Look under Paused, to the left of Quests and Almanac. The tip changes as you move from the helm to the cabin or step outside. If it’s missing, check Hints under On screen. You can open Controls even while the game checks your graphics.",
      picture: {
        src: "/0417-pause.webp",
        alt: "The pause menu shows Square to board at the side door and Triangle to open Quests.",
      },
    },
    {
      // Runtime/Avionics.cs, SessionDisplay.cs (LaunchHint), Expedition.cs (LearningLaunch), Hands.cs, KeyMap.cs.
      // Runtime/FlightControls.cs (idleBoost).
      heading: "Start and lift off",
      keywords: [
        "missing launch prompt",
        "engine off",
        "ignition",
        "take off",
        "controller",
        "visor",
        "Hints",
        "dash",
      ],
      body: "When Swift reads ENGINE OFF, press I or D-pad left. Watch for ENGINE RUNNING, then hold Space or the right trigger until you see LIFTING. With Hints on, “Start engines” and “Hold Space to lift off” appear low on your visor for your first three takeoffs. After that, check Settings. In 0380 (pictured), the visor skipped prompts already on the dash.",
      picture: {
        src: "/0380-launch.webp",
        alt: "In 0380, Swift’s flight screen showed I START ENGINE in gold below ENGINE OFF.",
      },
    },
    {
      // Runtime/KeyMap.cs (all.outside), Expedition.cs (Act.View), GroundKeep.cs (near).
      // Tools/Blender/swift/ship.py (engines, yoke), paints.py (yoke web), hullwork.py (pod_shell).
      heading: "Watch lift-off from outside",
      keywords: ["outside view", "third person", "camera"],
      body: "At the helm, press V to see the ship from outside. Look for two satin titanium pods on each side of Swift. Up close, look for the plates screwed to the arms around each pod. Two silver rings clamp the pod above and below two small hinged doors. The ground moves more smoothly during lift-off and approach when you’re within 60 m of the ground and flying at 30 m/s or less. After a crash, the camera glides back to the ship. Press V again to return to the cockpit.",
      picture: {
        src: "/swift-fans.webp",
        alt: "A hinged door sits between two silver clamp rings on Swift’s green fan pod.",
      },
    },
    {
      // Runtime/Avionics.cs (TerrainSwitch, EmergencyLamps), SessionDisplay.cs (HelmGaugePosition).
      // Runtime/Avionics.cs (Flight), ShipType.cs (Swift.Displays), OreDisplay.cs.
      heading: "Read the ship’s panels",
      keywords: ["terrain alerts", "gear up", "dark cockpit", "low pressure", "low air"],
      body: `On Swift’s left screen, SPD shows your speed. Below 200 m in flight, AGL shows your height above the ground. Look right for the selected ore. As you look down at the switches, the suit gauge can move from the top left to the bottom left or across the top. GEAR UP means the legs are tucked away. GEAR 4/4 means all four are down and intact. In thin air, AIR GOES OUT tells you to shut the open door. If DOOR BENDS AT appears beside LEGS OUT, SLOW DOWN, brake and close the door. DOOR BENT / SEAL LOST means it already leaks. Even with the screens dark, watch for POWER DEPLETED, LOW PRESSURE or LOW AIR. To turn off terrain alerts as the pilot, hold ${altKey} and click TERRAIN ALERTS ON in NAV. Click again to restore them.`,
      picture: {
        src: "/0522-helm.webp",
        alt: "Swift hovers at 0.0 m/s, 96.2 m above the ground. The right screen reads GRAPHITE and STEER 36° LEFT.",
      },
    },
    {
      // Runtime/Avionics.cs (Flight, Environment), HelmPointer.cs, AirPlan.cs (Rooms, RoomState, AirFault).
      heading: "Check the air in each room",
      keywords: ["air page", "cabin pressure", "oxygen", "not pumped"],
      body: `At the helm, hold ${altKey} and click AIR + H2O on the flight panel in Swift or Heron. On ships with a Habitat screen, look there instead. Match each room on the plan to its pressure in kPa, oxygen level and temperature. Gold marks open doors, blue marks closed ones. For OPEN, shut the door or window named below the plan. For NOT PUMPED, check power and Ventilation. As a sealed room refills, FILLING changes to OK.`,
      picture: {
        src: "/0469-air.webp",
        alt: "Swift’s air panel shows the room plan beside pressure, oxygen and temperature readings.",
      },
    },
    {
      // Burial.cs (Loosen, Slump), Avionics.cs, BoardingSteps.cs (FlightState), Expedition.cs (RejectFlight).
      heading: "When the ship won’t lift",
      keywords: ["thrust", "buried", "steps blocked", "too heavy"],
      body: "Read Flight before trying again. TOO HEAVY TO LIFT or “Unload cargo before lift-off” means you need to leave some cargo behind. RECOVER DRILL means the rig is still down. On the ground, watch for STEPS DOWN or STEPS BLOCKED as the boarding steps unfold. BURIED shows how much of the ship is underground. With the engines running, hold Space or the right trigger. Watch the BREAKING FREE percentage rise as soil settles beneath the ship.",
      picture: {
        src: "/drawing-0468-recovery.webp",
        alt: "Hold Space with the engines running. As BURIED changes to BREAKING FREE, soil settles beneath the rising hull.",
      },
    },
    {
      // Runtime/FlightOptions.cs, Avionics.cs (TerrainSwitch), HelmPointer.cs (ToggleSafe).
      // Expedition.cs (ProtectFlight, SoftSink), TerrainWarning.cs (Predict), ProximityFlight.cs (Thrust, Drag).
      // TerrainWarning.cs (Clear, SafeBraking).
      heading: "When safe autopilot brakes",
      keywords: ["ship stops", "automatic braking", "autopilot engaged", "crash"],
      body: `Safe autopilot is on by default. If a crash is imminent during powered flight near the surface, the ship cancels cruise, levels out and brakes. It also brakes on cruise after you leave the helm. Look for AUTOPILOT ENGAGED on the flight panel. If it replaces PULL UP, you’ll still hear the rest of the warning.\nTo fly on after the stop, release the controls and steer clear. To land instead, keep holding only C or L2 through the stop. With the gear down, the ship slows to about 1.8 m/s near the ground at full input, even on broken legs.\nTo switch it off, hold ${altKey} at the helm and click SAFE AUTOPILOT ON at the bottom of NAV. Click again to restore it. The shortcut is Alt + Left Shift + Backspace. Muting terrain alerts alone keeps automatic braking on.`,
      picture: {
        src: "/0460-autopilot.webp",
        alt: "The flight panel shows AUTOPILOT ENGAGED above the speed readout and BRAKING below it.",
      },
    },
    ...flightCues,
    ...terrainRadar,
    {
      // Runtime/Expedition.cs (Flight, GearWarnings), ProximityFlight.cs, VesselAudio.cs.
      // Expedition.cs (HatchAnswerInPrompt), Instruments.cs (Dangers), BoardingSteps.cs (HatchHint).
      // Runtime/DebrisField.cs (Touch).
      // Runtime/FlightControls.cs (GearCall, GearTone), HullDamage.cs (AirLoad), Avionics.cs.
      // QuestText.cs (BrakeStep, LandingStep), Expedition.cs (LandingHoldAvailable).
      heading: "Coast, brake and land",
      // Runtime/Expedition.cs (LandingHoldAvailable, SoftSink), ProximityFlight.cs (Thrust).
      body: "Hold W to fly forward. Add Shift to boost. With hints on, holding Shift alone reminds you to press W. Release both keys to coast. In air, Swift loses speed fastest just after a boost. To stop and hover, tap X or Circle once. To brake without changing your pitch or bank, press H. Press R to level out. L or D-pad up raises or lowers the landing gear at any speed. Slow down before lowering it. A soft clunk means the legs have locked. Two short falling chirps mean fast airflow could tear them off. If you see LEGS OUT, SLOW DOWN, brake or raise the legs.\nOn the way to ore or home, watch the quest at the top left. At “Get ready to brake”, release W or centre the left stick. Coast through the countdown. At “Tap”, release any thrust and tap X or Circle once. A low approach can skip the countdown.\nOver flat, dry ground, follow the descent cues. Hold C or L2 to descend and release to coast. At the brake cue, release thrust and tap X or Circle once. Wait for Swift to slow down. At “Lower the landing gear”, press L or D-pad up. Brake again only if prompted. At “Tap”, tap C or L2 to descend. At “Hold”, hold only C or L2 until touchdown. With the gear down and C held or L2 fully pressed, Swift descends at up to 12 m/s and slows to about 1.8 m/s near the ground, even on broken legs. During this controlled descent, release before touchdown to hover. With the legs up, releasing C or L2 can leave you coasting down. Brake on cue.\nOn a moon rock, TOO STEEP means the ship is tilted more than 22° from the local surface. Adjust pitch and bank to match the rock and touch down below 2 m/s.",
      picture: {
        src: "/0457-legs.webp",
        alt: "LEGS OUT, SLOW DOWN appears in amber below the flight instruments.",
      },
    },
    {
      // Runtime/HullDamage.cs (BreakLeg), VesselAudio.cs, FlightControls.cs, Avionics.cs.
      // DamageSurvey.cs, CourierManifest.cs (Docked), FreightEconomy.cs, FreightBoard.cs, HomeBoard.cs.
      // Runtime/Burial.cs (ImpactLoad).
      heading: "Repair a broken landing leg",
      keywords: ["hull survey", "landing gear", "no landing legs left", "crash"],
      body: "After a crash, check the end of the ship that hit first. It takes the worst damage. A loud crash and LANDING LEG BROKEN mean a leg has torn off. With the gear down, GEAR 3/4 means three legs remain. At GEAR 0/4 the gear controls stop working. Hold O to see the broken mount and repair instructions in the hull survey.\nLand on dry ground. At the helm, press M, open Ship and choose Repair ship. Check the price and select Confirm. Each missing leg adds 110 credits to the bill.\nShort of credits? Plug the ship into your home’s power post. On the home panel, open Ship and choose Mend the ship to spend the number of blocks shown. In a crew, the captain handles repairs.",
      picture: photos.port,
    },
    {
      heading: "After a hard landing",
      keywords: ["buried", "stuck after a crash"],
      body: "Hold O to check for holes. Close the door and seal any leaks with foam. If buried, start the engines and hold Space or the right trigger to pull free.",
      picture: {
        src: "/0377-hatch.webp",
        alt: "Soil fills Swift’s door with the ship upright and upside down.",
      },
    },
    {
      // Runtime/Expedition.cs (RiseFromSwiftHelm), KeeperSleep.cs (AimPair).
      heading: "Take a walk",
      body: "After landing, press F or Triangle to stand. If you see “Still” and a height, Swift is hovering. Finish landing first. To stand up in the air, press F again or hold Triangle again. If you face a closed inner door, press E or Square to open it. If you’re facing a window, turn back into the cabin. Follow the Door mark to Swift’s side door. If it’s closed, face it and tap or hold E or Square. At “Step closer”, walk up to the door and try again. Wait for the steps to unfold. You can breathe on Vesper’s low ground. If you’re wearing a suit, the visor slides up by itself. Look for Thimblebacks on marsh banks or a Foldray family under a flat stone in a meadow. You can claim either at its nest.",
      picture: {
        src: "/start-door.webp",
        alt: "Two orange-edged steps lead up to Swift’s open side door. A lamp lights the sill.",
      },
    },
    {
      // Runtime/Inventory.cs (BeltSize, DrawPackPanel, DrawItem, DrawPackFooter).
      // Runtime/Instruments.cs (WindowMessages, Present), Messages.cs (Danger).
      heading: "Check your pack and belt",
      // Runtime/Burden.cs (PaceAt, Slowdown), Inventory.cs (DrawPackPanel).
      keywords: [
        "low air warning",
        "inventory",
        "stack weight",
        "quick access",
        "walking pace",
        "encumbrance",
        "walking slowly",
      ],
      body: "Press Tab on foot to open your pack. At full speed, Total load shows only the weight. As you carry more, you gradually slow down. Encumbered shows how much slower you walk as a percentage. Over-encumbered means you’re at minimum speed. There’s no weight cap.\nTo regain full speed, check the top right of the pack for what to set down, place or store. Click a stack to see its weight below the belt. Under Attributes, hover over Strength to compare how much you can carry at full speed now and after spending a point.\nDrag a tool to the belt or select it and choose Move to belt. Close the pack with Tab or Esc, then press the matching number key to equip it. Low air and other warnings still appear at the top of the screen with the pack, printer, map or Almanac open.",
      picture: {
        src: "/pack-weight.webp",
        alt: "At 135.5 kg, the pack reads “Encumbered · 15% slower”. Store 75.5 kg to get back to full speed at 60 kg.",
      },
    },
    {
      // Runtime/HandsTools.cs (BeltButton), Inventory.cs (Neighbour), QuestText.cs (Equip).
      heading: "Choose a tool on DualSense",
      keywords: ["belt button", "D-pad up", "L1", "R1"],
      body: "On foot, check the button beside the tool in Quests. Close Quests and press the same button on your visor. With the default controls, L1 or R1 selects the previous or next item on your belt. If you see D-pad up, open your pack and select the tool there. With the Builder out, the shoulder buttons have other jobs.",
      picture: {
        src: "/drawing-0473-belt.webp",
        alt: "L1 moves back along the belt, R1 moves forward and D-pad up opens the pack.",
      },
    },
    {
      // Runtime/Inventory.cs (DrawHotbar), Instruments.cs (WalkingAim, WalkingAction, AimLine), HomeBoard.cs.
      heading: "Where did the belt go?",
      keywords: [
        "belt disappeared",
        "hotbar",
        "aim prompts",
        "aimed actions",
        "snow",
        "door prompts",
      ],
      body: "Switch tools or change multi-tool modes to see the belt for three seconds. When it folds away, your tool and mode stay at the lower right.\nLook just below your aim for the key or button to use. Each action has a dark background so you can read it against snow or a bright window. Look for the clock beside “Tap” when you have more choices. At a door, tap E to open it. Hold E, point at an action and release to choose it. Release in the centre or press Esc to cancel.",
      picture: {
        src: "/0459-snow.webp",
        alt: "Against the snow, a dark strip below the aiming dot reads “Hold R2 Dig”.",
      },
    },
    {
      // Runtime/ShotReview.cs (Dismiss), ShotDelivery.cs (Send, PollDelivery), SettingsMenu.cs.
      heading: "Report a problem",
      keywords: ["privacy", "delete", "screenshot", "bug report"],
      body: "Pause and choose Report a problem. Check the picture and choose Read everything to see what you’ll send. The picture and your note can identify you or someone else.\nChoose Send and look for “Arrived”. The team stores your report privately and deletes it when they no longer need it. You won’t get a personal reply.",
      picture: {
        src: "/0504-report.webp",
        alt: "“It arrived. Thank you.” appears above the notice about private storage and deletion.",
      },
    },
    {
      heading: "Reopen a saved report",
      keywords: ["Send again", "screenshot", "no reply", "saved on this device"],
      body: "To finish later, add a note and choose Close. The game keeps one draft on this device. Pause and choose Review saved report to edit it before sending.\nAfter you choose Send, delayed reports go out in order while the game is open, even if you quit and come back. If you choose Stop, choose Send again to retry. Even if delivery fails, your note stays beside the screenshot as a text file with the same number. To remove a draft, choose Discard report and confirm. The picture stays in Shots.",
      picture: {
        src: "/0379-report.webp",
        alt: "The gold Send again button is to the right of Read everything.",
      },
    },
    {
      // Runtime/Inventory.cs (AtShipStock, OpenStock, OpenShip).
      heading: "Open Swift’s hold",
      keywords: ["ship storage", "Tab"],
      body: "On foot inside Swift, press Tab or D-pad up. Your pack opens on the left and Swift’s hold on the right. This also works just outside your own ship’s door after landing.",
      picture: {
        src: "/0545-hold.webp",
        alt: "The pack on the left holds 7 iron. Under Storage on the right, Swift holds 20 iron. Press T to send the selected stack to the pack.",
      },
    },
    {
      // Runtime/Inventory.cs (Send stack), Expedition.cs (HandReach), HomeBoard.cs (HomeReach), ShipCargo.cs (Aim).
      heading: "Move a stack between pack and locker",
      body: "No prompt at a machine or cargo case? Step within 2 m and aim at it.\nOpen the locker or furnace. Point at a stack and Shift-click or press T or Triangle to send it across. These shortcuts also work at a friend’s locker.\nSend one with Ctrl+T or L1. Shift+T or R1 sends half, rounded down. G or L2 sends every stack of that kind. Shift+G or R2 sends everything.",
      picture: {
        src: "/0478-locker.webp",
        alt: "The locker shows nine steel bars. Shift+T sends four of them.",
      },
    },
    {
      // Inventory.cs (ReadPad, DropAmount), DroppedItems.cs (CanUsePiles, TryDrop, TakePile), CrewPiles.cs (Finish), KeyMap.cs.
      heading: "Drop a stack for a friend",
      keywords: ["drop items", "drop half", "share items", "pick up a stack"],
      body: "Stand on clear ground and open your pack. Point at a stack and press Q to drop it. Shift+Q drops half and Ctrl+Q drops one. You can also drag the stack outside the pack. Turn the wheel to change the amount before you let go.\nOn a controller, press R3 for the stack. For part of it, lift with Square. Choose one with L2 or half with R2, or adjust with L1 and R1. Press R3 to drop it or Square to place it in another slot.\nWith your pack closed, Q drops what you’re holding. With the Builder out, Q opens parts instead. If there’s no clear floor, the item stays in your pack.\nYou or a nearby crewmate can aim at the pile and tap E or Square at “Take”. Look for “Picked up” and the amount. At “Pack full”, make room and try again. In solo play the pile stays where you left it when you save.",
      picture: {
        src: "/0543-drop.webp",
        alt: "The prompt over a dropped tool on Swift’s floor reads “E Take Multi-tool ×1”.",
      },
    },
    {
      // Runtime/Inventory.cs (DrawCard), Items.cs (Detail), MakerDisplay.cs (CardAt).
      heading: "Read an item card",
      keywords: ["inventory", "weight", "stack", "ore grade", "gamepad"],
      body: "Point at an item in your pack or a locker with the mouse, or select it with the D-pad. The card explains its use. The bottom line shows the stack count and total weight. Select an ore to see its grade and full name. For example, the card for Iron says “Banded iron”. At a printer, point at an ingredient to see how much one print takes.",
      picture: {
        src: "/steel-card.webp",
        alt: "The locker card for steel shows 12 bars weighing 12 kg in total.",
      },
    },
    {
      // Runtime/JourneyNext.cs (StockOffer), FreightEconomy.cs, Items.cs (KitKg), HomeLedger.cs.
      // FreightBoard.cs (Review purchase), CrewHomes.cs (Remember), JourneyRecord.cs (VisitorBalance).
      heading: "Buy building blocks",
      keywords: ["building crates", "SITE", "soil press"],
      body: "SITE marks your first landing spot. In New journey you start with 180 blocks aboard, each weighing 1 kg. In “Your first building”, placing the Building crate leaves all 180 blocks aboard. Crafting a furnace costs 110 blocks and leaves 70. The shelter comes with a power cable. A separate power post costs 60 blocks. If you run out of blocks while closing frames, check the Builder’s message for the number missing. If it points to SITE, it also gives the distance and price. In a crew, the host buys the crates. If you’re a guest, you keep your leftover blocks when the host reloads, even if you have less than one crate (30 kg). At the helm, press M, choose Ship, then Review purchase. Check the blocks and credits under After purchase, then choose Confirm purchase. You get 300 blocks for 360 credits. If you’ve flown away, land on dry ground within 150 m of SITE first. Park within 60 m of your home to build from the ship.",
      picture: photos.shelter,
    },
    {
      // Shaders/Horizon.shader (Metal). Shore/BasaltFrag.hlsl starts at age zero. Shore/Resources/GroundKeep.shader
      // rejects age three and prevents older samples from blending in.
      // Shore/BasaltFrag.hlsl and Shaders/AerialPerspective.hlsl (AIR_SAMPLE_LOOP on Metal).
      heading: "Watch the ground",
      keywords: [
        "terrain",
        "ground refresh",
        "footsteps",
        ...(windowsAndLinux ? [] : ["Mac ground shader pause"]),
      ],
      body: "Look for red rock near the ship to spot iron. The game may pause briefly the first time it loads the sky and ground. As you walk or turn, ground details refresh within four frames. Hold Shift to sprint alongside walls, up steps or uphill. Press Space to jump without losing speed or changing direction. Listen for the change from a soft thud on soil to a hard tap on exposed bedrock. Repeated steps soften until you pause or change surfaces.",
      picture: {
        src: "/reef.webp",
        alt: "A rusty stripe in the grass leads to red rocks between the trees on Vesper.",
      },
    },
    {
      // Runtime/Inventory.cs (LoadBelt), JourneyStart.cs (Equip), HandsTools.cs.
      heading: "Find your multi-tool",
      keywords: ["tool wheel", "ring", "cancel"],
      body: "New journey puts the multi-tool on 1, the Builder on 2, the building crate on 3 and spare air on 4. Creative puts the multi-tool on 7 and the Builder on 8. Step outside Swift to build. With the Builder in hand, hold Q or L1 for parts. On foot, hold the backtick key (`) just left of 1 on a US keyboard and move the mouse up for Dig, right for Scan or left for Look. Release to switch or press Esc to cancel. If the ring won’t open, check “Hold to choose a multi-tool mode” in Controls.",
      picture: {
        src: "/mode-menu.webp",
        alt: "A shovel marks Dig above Cancel, an eye marks Look on the left and three arcs mark Scan on the right.",
      },
    },
    {
      // Runtime/Inventory.cs (Use), JourneyRecord.cs, GroundTool.cs.
      heading: "Keep a mode handy",
      body: "Press the multi-tool’s number to stow it. Press again to draw it in the same mode. To use it from the pilot’s chair, choose Look or Scan before sitting down. Your flight saves the mode and the Level setting for Dig.",
      picture: {
        src: "/cut-iron.webp",
        alt: "A blue ring wraps partway around Fe on the multi-tool’s round screen.",
      },
    },
    {
      // Runtime/Inventory.cs (Use, View), Items.cs and FieldCasting.cs.
      heading: "Look through the monocular",
      body: "On foot, choose Look on the left of the multi-tool. Hold the right mouse button or L2 for a 6× view.",
      picture: {
        src: "/tool-monocular.webp",
        alt: "The field monocular has a blue eyepiece and a sight on top.",
      },
    },
    {
      // Runtime/Inventory.cs, Items.cs, HeldTools.cs, JourneyNext.cs (ScanAdvice), QuestText.cs (Mine) and SettingsTable.cs.
      heading: "Identify a plant or animal",
      body: "Choose Scan on the right of the multi-tool. Hold the right mouse button or L2 to aim, or press once if Closer look is set to “Click once”. Keep the dot on a plant or animal to read its name. Aim at exposed ore to check its grade. With hints on, the first time your hand scanner names something with an Almanac entry, you’ll see the shortcut for opening it. This hint appears once per journey.",
      picture: {
        src: "/tool-scanner.webp",
        alt: "The hand detector’s wide screen reads LIFE SCAN above a green sweep.",
      },
    },
    {
      // Runtime/SessionDisplay.cs, SettingsMenu.cs, Expedition.cs (OpenBook, UnderSight),
      // JourneyTimes.cs (FirstHour), AlmanacBrowse.cs (Catalogue), Almanac.cs (Item, Scan, Follow, Input, Rank), Hands.cs.
      heading: "Open the Almanac",
      keywords: ["main menu", "pause", "building crate", "item cards", "look up what you see"],
      body: "Point at a ship, shelter or machine and press F1 or hold the touchpad to open its entry. A live scan takes priority. With nothing in sight, the shortcut opens your last matching scan. In your pack, try it on a building crate to read Building crate. Use the shortcut again to return to your pack. To browse, choose Almanac on the title screen or beside Quests in the pause menu. In your first hour, if you haven’t read an entry yet, browsing starts with Getting started. Matching titles come first, then other names for the same thing, then mentions in the text.",
      picture: {
        src: "/0418-touchpad.webp",
        alt: "The pause menu shows Triangle for Quests and Hold Touchpad for the Almanac.",
      },
    },
    {
      // Runtime/AlmanacArticle.cs (Choose, Destination), AlmanacLinks.cs, Almanac.cs (Input), StarMap.cs (CanShow).
      heading: "Compare planets and Rime and open the map",
      keywords: ["jump", "zoom", "enlarge", "Show on map"],
      body: "In Solar system, choose “The three planets and Rime compared” under “On this page” to jump to the table. Read across a row to compare gravity or day length. Select a name to open its entry. Choose Enlarge on a photo and press Esc to return. During play, with your pack closed and the game running, choose “Show on map” from a planet, Rime or the Solar system.",
      // The screenshot shows 1.80 m/s² for Vesper.
      picture:
        system?.world("vesper").gravity.toFixed(2) === "1.80"
          ? {
              src: "/0392-compare.webp",
              alt: "The table lists Ochre, Vesper, Lumen and Rime across the top, with gravity and day length in rows below.",
            }
          : {
              src: "/0417-map.webp",
              alt: "The map shows Swift above the sunlit side of Vesper.",
            },
    },
    {
      // Runtime/Almanac.cs (Input, Back) and AlmanacAsk.cs (Ask, PollAnswer).
      heading: "Ask the Almanac",
      keywords: ["question answer sources citations offline search"],
      body: "If the guide is from another build, its number appears under the title. On the search screen, type a name or press R1 for the on-screen keyboard. To ask a question, try “How do I take off?” Click Ask or press Right then Enter. Only Ask sends your question online. Unanswered questions are kept without your name to help fill gaps in the guide. Ask a follow-up in the same search box. If two suggestions appear, click one or use Up and Down, then Enter. Choose a source on the left and press Enter to read it. Press Esc to return to the answer. Offline, search by name instead.",
      picture: {
        src: "/almanac-answer.webp",
        alt: "The Almanac lists Dray beside an answer about what its crane can lift.",
      },
    },
    {
      // Journey.cs (Summary), SessionDisplay.cs, LoadingView.cs, LoadingLight.cs and WhatsNew.cs (Shown).
      // Journey.cs (OnHerSide), FlightRecord.cs (Rest.Wreck).
      heading: "Return to a saved flight",
      keywords: [
        "Continue",
        "main menu",
        "What is new",
        ...(windowsAndLinux ? [] : ["Mac loading light"]),
      ],
      body: `Check the mode, ship and location beside Continue. If you see “Could not copy your saved flight” when starting a crew journey, check disk space and write permissions before trying again. If Swift tips onto her side in solo play, your flight still saves. Choose Continue and she’ll be lying where you left her. If you placed ships in Creative, “Placed ships” takes the place of your credit balance.\n${windowsAndLinux ? "" : "On an Apple silicon Mac, choose Continue and look for a light circling beside “Continuing your flight”. It keeps moving even if the loading bars pause. The same light appears beside “New journey” when you start a new flight.\n"}Choose What is new at the bottom of the menu to browse the last three builds. In flight, press Y to see the changes.`,
      picture: {
        src: "/0413-continue.webp",
        alt: "Continue shows a Creative flight in Swift on Vesper with 1,200 credits.",
      },
    },
    {
      // KeyMap.cs, Hands.cs, QuestWindow.cs (QuestInput, PinPreview, QuestDetails), JourneyQuests.cs (AdvanceQuestPin), Instruments.cs (DrawQuestPin) and Messages.cs (Collected, ReadRow).
      // QuestText.cs (MeltCost, WorkshopShort, Heat), JourneyNext.cs (Workshop).
      heading: "Pin a quest to your visor",
      keywords: ["Quests", "F5", "quest costs", "hide from visor", "pickup messages"],
      body: "From First iron through A light to carry, your visor moves to the next unfinished quest in the list. At Swift’s helm the card hides while you point. Press Circle to bring it back. “Oil canister”, “Oil at home” and “Table and chair” are optional. Taking the Hand lamp reveals “Copper by air” and “How high can I land?”. Both are optional.\nOpen Quests from Pause even during a graphics check. You can also press F5 or choose More > Quests on a controller. Under “What it takes”, a tick marks each finished step. Your visor shows the first unchecked step.\nSelect First steel and compare its cost with the numbers under Have. While you’re away on the same planet, Have includes ore in your furnace at home. If you’ve already built the furnace, the quest points you back to the workshop. Press Tab or R1 to open “Power the furnace”.\nSelect a quest marked Later or Optional, then choose Pin to visor. The row changes to Current. Close Quests to see one step at a time on your visor, from crafting the furnace to placing it on the floor. Choose Hide from visor to pause automatic tracking. Your journey remembers which quest you pinned and whether to show it.\nSelect a quest marked Done to review the steps under “What it takes”. You can still see the costs and Have counts, but there’s no shortage warning for materials you’ve used.\nFriends can join and move ore while you read Quests or the Almanac. If you pick up ore while Quests or Attributes is open, close the window to see how much went into your pack or a box.",
      picture: {
        src: "/0456-quests.webp",
        alt: "Five quests have ticks. A gold diamond marks First steel as the current quest.",
      },
    },
    {
      // Inventory.cs (DrawPackTabs), AttributeWindow.cs (DrawAttributes), PilotAttributes.cs (Spend, Value).
      heading: "Spend a pilot point or keep it",
      // PilotExperience.cs (Rewards, Earn, Award).
      keywords: [
        "XP",
        "level up",
        "Attributes",
        "Strength",
        "Running",
        "Fortitude",
        "Breathing",
        "Reach",
      ],
      body: "Open your pack with Tab or D-pad up. Choose Attributes to see your level and XP towards the next one. A short click marks a new level. Each level earns one point. Quests pay once. Mining, smelting, building, crafting and landing somewhere new also earn XP. A plus on your belt means you have a point to spend. Each point in Strength lets you carry another 15 kg at full pace.\nRunning speeds up outdoor sprints. Fortitude delays slowing down in heat or cold. Breathing stretches your suit air. Reach lets you handle fuel cells from farther away.\nYou can spend up to four points on each attribute. Spending is permanent. Click +1 beside the attribute or select it with Cross. Close your pack to save the point for later.",
      picture: {
        src: "/pack-attributes.webp",
        alt: "One free point in the pack. The +1 beside Strength raises the full walking pace limit from 60 to 75 kg.",
      },
    },
    {
      // JourneyQuests.cs (QuestBits, CheckPack, AnnounceQuests, CheckWorkshop), PilotExperience.cs (PilotProgress.Earn).
      // CrewGear.cs (FirstIron, FirstGraphite), CrewSession.cs (JoiningQuest), CrewDoor.cs (StartingQuest).
      heading: "Which quests count for the crew?",
      keywords: ["quest progress", "shared workshop", "pilot points"],
      body: "New to a friend’s Swift journey? If the host is following an unfinished quest from “Your first building” through “Oil at home”, you join that step. Returning pilots keep their own pin.\nIf you’re on “First iron” when another Swift pilot finds their first Iron, your visor moves to “Your first building”. On “Find graphite”, their first Graphite moves you to “Power the furnace”. To finish either quest yourself, select it in Quests and choose “Pin to visor”.\nCollect Iron, Graphite and the Hand lamp yourself. “Oil canister” counts when your own printer finishes or you get a canister in your pack.\nThe crew shares “Your first building”, “A furnace at home”, “Power the furnace” and “First steel”. Tip copper from an Ore box into the furnace to complete “Copper by air” for everyone. One pilot can also complete “Oil at home” for everyone by pouring oil into the tank. For “Table and chair”, place both in the same building.",
      picture: photos.hearth,
    },
    {
      // Runtime/CrewMenu.cs, CrewSession.cs (OpenMega) and CrewAccount.cs (CrewMacRefreshStore, CrewWindowsRefreshStore, CrewMemoryRefreshStore, Exchange, SignOut).
      // Runtime/CrewPlants.cs and CrewTread.cs (Snapshot), CrewDoor.cs (CrewWelcome.Walk, Protocol, CrewRefusal), CrewSession.cs (CrewTransport.Declined).
      // CrewAccount.cs and Tools/Accounts/auth.js.
      // Runtime/LoadingView.cs and WayIn.cs (Departure.Crew).
      // CrewDoor.cs (Full), CrewSession.cs, CrewGear.cs (RestoreOre, Stow).
      heading: "Join friends or sign in to the mega server",
      keywords: [
        "private network tool",
        "two homes",
        "host address",
        "session full",
        "lost connection",
        "missing ore",
        "terrain formats",
        "different build",
        "multiplayer",
        "log out",
        "logout",
        "switch account",
        "sign out",
      ],
      body: `Use the same game download. Playing with friends needs no game sign-in. Only play with people you trust.\nSame home network? Go straight to Multiplayer.\nTwo homes? You both need a private network tool. Install the same tool on both computers. One of you creates a private network and invites the other. Accept the invitation, check that both computers appear online together and leave the tool running.\n1. In Multiplayer, choose Host a session or Join a session and check your Pilot name.\n2. Host, check Your address. On the same home network, use your computer’s Wi-Fi or Ethernet IPv4 address. In two homes, use the number the tool shows for your computer. Read this number to your friend. 127.0.0.1 only works on your own computer.\n3. Choose Start hosting. If you have a saved crew flight, choose Continue to resume it or New session to start over. Press F2 in flight to see the number again.\n4. Friend, type the host’s number in Host address with all three dots. Leave out the port. Choose Join flight. “Waiting for the host to answer…” changes to “Joining your crew…” when the host replies. Give the flight time to load.\nAt “Wrong number”, check the digits and dots. At “Wrong number for this computer”, the host needs to enter their own address on the shared network.\n“No answer from the host” or “The connection closed before the host answered” means you couldn’t reach the flight. Check the number and network, then ask if the host is in flight before trying again.\n“Different builds” means the pilot with the lower number needs to update. At “Different game versions” or “the networking differs”, install the same download on both computers. Different terrain formats can block a join even when the build numbers match.\n“That session is full” means there’s no free seat. Try again later or host a session yourself.\n“Connection lost. Trying again.” means the game is reconnecting. Wait for “Connected again.” If you see “Host disconnected”, the retries failed. Check the network and ask if the host is still in flight. If you see “The host ended the session”, wait for them to host again. Choose Join a session and check the saved host address before you retry.\nIf the host stopped waiting, choose Join flight again. If the host did not accept your pilot name, try another name with 1 to 20 letters, digits, spaces or hyphens. “This pilot joined again from another window” means the other window took your seat.\nWith no solo save, the homes you build stay with the crew flight. If you host from a solo journey, the crew shares your homes. The ships land near home if all four fit. Check for “Homes are kept with this session” or “Homes are kept in your solo flight”.\nFriends can rejoin after you reload a flight saved during a tripod pour.\nAs a guest, you keep ore mined just before a disconnect. When you rejoin with a full pack, check your ship stores. If those are full too, make room there for the rest.\nJoin a flight already in progress and you’ll see trees the crew felled and ground they trampled before you arrived. The crew remembers animal deaths even when the host is on another planet or moon.\nJoin mega server can use your launcher sign-in. On Windows the game reads it directly from the launcher. If asked, sign in through your browser. Check your account page for the connected Discord handle. On Windows${windowsAndLinux ? "" : " and Mac"}, a valid sign-in survives restarts and game updates. To switch accounts, choose Join mega server, then Sign out under Signed in.${windowsAndLinux ? "" : " On Mac, if the game can’t clear your saved sign-in, check Keychain before switching accounts."} Choose Sign in to open the browser again.`,
      picture: {
        src: "/0500-join.webp",
        alt: "Join a session shows where to type the host’s address and when both pilots need a private network tool.",
      },
    },
    {
      // Hands.cs (Chat), ChatPanel.cs, CrewChat.cs (CrewHelp).
      // CrewDisplay.cs (NamesWithin, NamesLooked), CrewCabin.cs (WaveHello), ChatComposer.cs.
      heading: "Wave or ask for help in Nearby chat",
      keywords: ["Help with mining", "multiplayer", "/wave", "pilot names"],
      body: "Look for your friends’ colours. Names appear within 10 m. Look directly at a pilot to see their name up to 60 m away. To wave, stand on solid ground or deck with empty hands. Press Enter, type /wave and press Enter again.\nFor mining help, select Dig, then press Enter and use Tab to switch to Nearby. Leave the message empty. With another pilot listening within 100 m, click “Help with mining”. The job appears beside your name for 20 seconds. Switch tools before opening chat to ask for help with scanning, building, sealing leaks or pumping oil.",
      picture: {
        src: "/0390-mining.webp",
        alt: "A crewmate draws ore from a bright spot in the grass with a blue beam.",
      },
    },
    {
      // Runtime/CrewAccount.cs (Resume, Restore, Exchange, SignOut), CrewSession.cs (Name), CrewMenu.cs (PilotField, MegaSetup),
      // SessionDisplay.cs (Multiplayer detail), CrewDisplay.cs (NearbyNames).
      // Tools/Updater/src/account/mod.rs and draw.rs.
      heading: "Use your reserved pilot name",
      keywords: ["account", "username", "nickname", "name above helmet", "change pilot name"],
      body: `In the Windows launcher, choose Sign in below the logo and finish in your browser. Look for your pilot name beside Sign out. “This session only” means the launcher couldn’t save your sign-in. If you see “Choose a name”, select it to reserve one. To play as a guest again, choose Sign out, then Play.\nTo sign in from the game, open Multiplayer, choose Join mega server, then Sign in. Back on the title screen, your reserved name appears beside Multiplayer.\nFriends see that name when you host or join.${nameRanges ? ` Names float above friends within ${nameRanges[1]} m. Look straight at a friend to read theirs from up to ${nameRanges[2]} m away.` : ""} Sign out to go back to the name you typed before.`,
      picture: {
        src: "/0496-name.webp",
        alt: "In Multiplayer, the pilot name Juniper is marked “Reserved name, signed in”.",
      },
    },
    {
      // Runtime/CrewHomes.cs (ServerWorld, Socket), CrewServer.cs (Awake, Listen), CrewMenu.cs.
      // CrewServer.cs (OpenServer, RunServer), GroundJournal.cs.
      heading: "Start a local crew server",
      keywords: ["Join a session"],
      body: "Start the game with -batchmode -nographics -crew-server for a fresh session. To keep dug pits, homes and locker withdrawals between restarts, add -crew-ground followed by a writable file path. Use the same path each time. Open a second copy on the same computer, choose Join a session and enter 127.0.0.1. Keep building outlines clear of tree trunks and nearby homes. At a finished home door, hold E and release over “Auto-close on”. On this server, builder robots can finish home frames. They cannot lay pads, build greenhouses or take ship orders.",
      picture: photos.weld,
    },
    {
      // Runtime/CrewCells.cs (Joined, Left, Allowed), FuelCells.cs (Aim). Tools/Tests/Crew/TwoPilots.cs checks both guests’ docks.
      heading: "Swap and dock fuel cells on a local crew server",
      keywords: ["vehicle bay", "ship dock", "lost connection", "reconnect"],
      body: "In Dray’s hold, press E to release a charged cell from the wall dock. Aim at a parked vehicle’s cell and check its charge on the “Swap for fuel cell” prompt. Press E to swap. If you reconnect while the server still holds your seat, the same cell stays in your hands. Aim at an empty wall slot and press E when you see “Dock fuel cell”.",
      picture: {
        src: "/dray-vehicles.webp",
        alt: "The fuel cell dock hangs on the wall between a strapped-down Drover and a cargo trike in Dray’s hold.",
      },
    },
    {
      // Runtime/CrewHomes.cs, CrewWells.cs, CrewFoam.cs, CrewPlants.cs, CrewDung.cs and CrewTrays.cs.
      heading: "Share supplies on a local crew server",
      keywords: ["starter seep", "earlier foam", "sedge", "dung", "Cellarer trays"],
      body: "Fit a charged cell in the shelter door for air and light. To print a suit, give the home a charged battery or a power source. Drill a well or fill a canister at the first seep. Even if you join late, you see how much oil remains. Join or rejoin and you can see foam the crew left on ships and the ground. On Vesper you can plant and harvest Ribbon Sedge and collect dung. On Ochre you can set out Cellarer trays and add skins. To tend a Cellarer pair, use Start hosting.",
      picture: {
        src: "/oil-seep.webp",
        alt: "Oil reaches the surface at a seep on Vesper.",
      },
    },
    {
      // Runtime/KeeperSleep.cs (AtLip, HoldPair, Joined), KeeperWake.cs (AimKept).
      heading: "Move Thimblebacks on a local crew server",
      body: "On Vesper, crouch behind both adults with empty hands. Aim between them. When both settle, hold E to claim them. They stay awake and still belong to you when you rejoin. To carry them, release E, aim at the nest and hold E again at “Rewrap both”. Find a wet fern near Ribbon Sedge on a marsh bank. Aim at the ground and hold E at “Good bank” to wake both.",
      picture: {
        src: "/0338-sleepers.webp",
        alt: "Two sleeping Thimblebacks face opposite ways behind the case window in sunlight.",
      },
    },
    {
      // Runtime/CrewStay.cs, CrewParty.cs (Invite, Accept, Board) and CrewMenu.cs (CrewRow).
      heading: "Form a party with another guest",
      keywords: ["guest pilots", "F2", "crew invitation", "boarding"],
      body: "A private flight needs a host, but guests can form a party without the host’s ship. Press F2. After you, invitations and party members, the nearest pilots appear first. Reopen the list to refresh distances. Choose Invite beside a solo pilot. When they choose Accept, the Flight crew list shows you as Party leader. To ride together, land within 250 m of each other. Leave your ship empty of passengers and choose Board beside the other pilot.",
      picture: {
        src: "/kestrel-salon.webp",
        alt: "A long cream sofa wraps around a low table in Kestrel’s passenger lounge.",
      },
    },
    {
      // Runtime/WayIn.cs (BoardParked, PrepareShaders), ShipPlacement.cs (PlacedPair),
      // HomeLedger.cs (Hose), CrewParked.cs (AtParkedDoor), Expedition.cs and CrewSession.cs.
      heading: "Switch between parked ships",
      keywords: ["switch ships", "guest aboard", "rejoining crew", "change ships at home"],
      body: "Park both ships on dry ground within 60 m of the same home. If you placed either ship through Creative, you can switch away from home too.\nStop the engines, unplug your ship from home and put down anything you’re carrying. Aim at the other ship’s door from within 2 m. Press E when you see “Board” and the ship’s name. The new cabin loads faster now.\nIn a crew, only the host can switch ships. Wait for guests to leave your ship first. They’ll see “The host is changing ships. Rejoining crew.” and rejoin automatically in their own ships.",
      picture: {
        src: "/swift.webp",
        alt: "Swift’s side door sits above two folding steps just behind the cockpit.",
      },
    },
    {
      // Runtime/PlaceMap.cs (SurfaceGuide, ReturnMark, Travel), Overboard.cs (Depart, Tick).
      // Expedition.cs (Focus, Astray, OfferReturn, OfferGroundPickup), OpenDoor.cs (CallHold, Call, Rescue).
      heading: "Call the ship to pick you up",
      keywords: ["stranded", "rescue", "call Swift", "climb aboard", "lost Swift", "stuck on foot"],
      body: "Walking farther from parked Swift won’t trigger pickup. Your visor normally points to Home if you have one here, otherwise to Swift. To switch targets, press M, select Swift’s arrow and choose Follow landing spot. Close the map with Escape or Circle and walk to the marker.\nStuck outside with Swift landed? Empty your hands and look away from anything you can use. Under the hull or in a deep pit, stand still and hold E or Square for one second, even without a prompt. Elsewhere, push against the obstacle for two seconds without moving, then hold E or Square while still pushing. You can’t call from inside a home.\nIf Swift leaves you behind in space, you fall from hovering Swift or you’re in the water more than 20 m from floating Swift, look for “Call the ship”. Hold E or Square for one second. Only empty hands show the percentage. Release at “The ship is coming for you” or when the screen fades. If you let go early, start again.\nYou’re back aboard when you see “Ship picked you up.” Boarding drops any power plug you’re carrying. If you’re already at the door and see “Climb aboard”, just tap E or Square.",
      picture: {
        src: "/drawing-0514-call.webp",
        alt: "Hold E or Square for one second, release when the ship is coming and wait for “The ship picked you up.”",
      },
    },
    {
      // Runtime/DoorHabits.cs (Linger, CloseBehind), VesselAudio.cs.
      // Expedition.cs (HatchAnswerInPrompt), Instruments.cs (Dangers), BoardingSteps.cs (HatchHint).
      heading: "Close door behind me",
      keywords: ["blocked hatch", "stand clear of ramp"],
      body: "Even a damaged side door says Open or Close. Tap E or Square to open or close it. On a landed Swift you can also hold to open an intact door. To have it close behind you, hold the same button for options and release over “Auto-close on”. The door shuts 1.6 seconds after the last person clears it. Choose “Auto-close off” to turn that off. In orbit, a clear side door or ramp closes automatically if a passenger runs low on air. Listen for the door as you turn. Closing a bulkhead muffles the hiss of a cabin leak.",
      picture: {
        src: "/heron-lock.webp",
        alt: "Heron’s green inner door stands open beside the closed outer door.",
      },
    },
    {
      // Runtime/TouchPlate.cs (ShowAir), ShipAir.cs (RoomNeedsSuit).
      heading: "Check the air beyond an inner door",
      body: "A red light on the switch means you need a suit in the next room. Leave the door shut until you have one on. The light stays off for breathable air. Check again on the way back.",
      picture: {
        src: "/0470-door.webp",
        alt: "A red light above the door symbol warns of unsafe air beyond Swift’s helm door.",
      },
    },
    {
      // Runtime/ShipAir.cs (Step, Condition), CabinSystems.cs (Thermostat).
      // Dressing.cs (Swoon, Rouse), HomeField.cs (Refuge), OpenDoor.cs (ColdRecovery).
      heading: "A cold cabin",
      body: "If you pass out outside, you can wake at home if a room is safe for your outfit. If you wake aboard a friend’s airless Swift, you put on a suit from your own closet or pack first. Back aboard a cold Swift, follow the message. If it names a suit, aim at it by the bunk and press E or Square. Otherwise shut the open door or window and check Reactor and Heating to the left of the helm.\nHeater keeps closed rooms at 21 °C and cools them on a hot world. Ventilation brings air and pressure. If AIR + H2O says HEATING OFF, switch Heater back on. Even with Ventilation running, a sealed cabin drifts towards the outside temperature without heat. On Rime it can be freezing in a quarter of an hour. An open door or a hole makes it much faster, even when the hiss stops. Shut the doors, hold O to check for holes and seal them with foam.",
      picture: {
        src: "/cabin.webp",
        alt: "The dark cabin suit with orange armbands hangs from Swift’s rail.",
      },
    },
    {
      // Outfit.cs, Expedition.cs (StartingOutfit), SuitVoice.cs, OutsideAir.cs, WorldAtmosphere.cs.
      heading: "Everyday clothes",
      keywords: ["bare hands", "day pack", "canvas jacket"],
      body: "You start aboard Swift in a canvas jacket, boots and a day pack with eight belt slots and 20 pack slots. Your hands are bare. You hear Vesper without the rustle of a suit. On Vesper you breathe easily up to 3 km. If your breaths get short, descend or put on the cabin suit.",
      picture: {
        src: "/0536-pack.webp",
        alt: "Three pilots in brown canvas jackets and boots stand in tall grass on Vesper.",
      },
    },
    {
      // Runtime/SuitVoice.cs (Exposure), Expedition.cs (StartingOutfit), Dressing.cs (AimCloset, TurnOut), Outfit.cs.
      // Runtime/SessionDisplay.cs (LifeDisplay).
      heading: "Your suit",
      keywords: ["refill suit air", "recharge oxygen"],
      body: "For air, aim at the cabin suit beside the bunk and tap E or Square. It has four slots on the belt and four in the pack. Extra gear stays in closed slots. Aim at an empty hanger and tap again to hang up the suit and use those slots again.\nIn cold air your breath hangs behind you. Without a suit you shiver and your teeth chatter. You pant in thin air, cough on Ochre and gasp in a vacuum. If your pulse fades or your vision turns grey at the edges, get back to breathable air. On a dark spacewalk, lights in the neck ring come on as you float. Move close to see the hull at arm’s length. If gear from an older journey is still there, hold E and choose Recover gear. Check the temperature range on the cabin suit card before heading outside. Suit closets on ships and in homes stay open. There’s no hunger or thirst, so you never need to eat or drink.",
      picture: {
        src: "/start-suit.webp",
        alt: "A pilot in a field suit stands in the grass with the clear visor open.",
      },
    },
    {
      // Runtime/SessionDisplay.cs (LifeDisplay, OxygenTint), Expedition.cs (Air), PilotEffects.cs (AirTime).
      heading: "How long will my oxygen last?",
      keywords: ["oxygen reserve", "air use", "suit heating", "refilling suit"],
      body: "At the lower left of your visor, Oxygen shows the percentage left in your suit. The time marked ~ adjusts gradually as air use changes. When air runs low, it switches straight to the current rate. Below 10% on suit air, the whole panel changes colour.\nHeating, cooling, weather and water pressure can all use extra air. The top row names the biggest cause and shows the total increase. Compare Outside with In suit to see what the suit is doing. Return to a breathable cabin and shut the door. Look for “Refilling suit”.",
      picture: {
        src: "/0499-air.webp",
        alt: "With 44% oxygen left, the suit estimates 2 minutes 10 seconds. Suit heating is the biggest cause of the 104% rise in air use.",
      },
    },
    {
      // Runtime/Substance.cs (Lamp), Wares.cs (Beam, Dim), OreBox.cs (BoxLamp).
      heading: "Hand lamp",
      body: "Look for the black handle with an orange ring. A new lamp comes on when you equip it. At night its rear light dims to amber. Aim at a wall and step closer. The beam dims so you can see the surface. Aim away from doors and controls and press E to switch it off or on. Each lamp remembers its setting. Leave it lit on your belt and pick up an ore box. The lamp hangs from the left rail and lights the ground ahead.",
      picture: {
        src: "/hand-lamp.webp",
        alt: "A white lamp casts a pool of light on the grass beside Swift.",
      },
    },
    {
      // Runtime/Items.cs (Bottle), Inventory.cs (Reserve, RefillSuit), Hands.cs (Act.Refill), Expedition.cs (Pack.Draw).
      heading: "Spare air",
      body: "Carry the blue-banded bottle in your pack. A full bottle holds 10 minutes of air. To top up before your suit runs dry, choose More → Refill the suit from a bottle on the controller. The bottle can stay in your pack even with a full belt. At empty, the suit draws from the bottle automatically. Return to the cabin and close the door to refill both.",
      picture: {
        src: "/spare-air.webp",
        alt: "A bottle with a blue band and an oxygen gauge reading 600 seconds.",
      },
    },
  ],
};
