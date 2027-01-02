import { altKey } from "../../lib/platforms.mjs";
// Runtime/JourneyStart.cs and OreDisplay.cs (OpenOreScanner), HelmLook.cs.
import { shipFacts } from "../../lib/ships";
import { flightCues, terrainRadar } from "../../lib/start";
// Runtime/ShipType.cs (dimensions, OreRange), JourneyStart.cs (load), ShipAir.cs (VanPlan).
// OreEye.Reach and AvionicsOre.cs (passive sensor), OreSweep.Start and OreDisplay.cs (pulse radius and clearance).
// lib/ships.ts reads the figures. LoadSlings.cs, LandingStruts.cs, Expedition.cs (steadySeconds, 45 to 60 s).
// Runtime/ProximityFlight.cs, Expedition.cs (ToggleDepthHold), LandingGear.cs, Spacewalk.cs.
export default {
  name: "Swift",
  keywords: ["starter ship", "first ship", "beginner"],
  order: 5,
  since: "0116",
  // Runtime/DoorHabits.cs, Hands.cs and HandsTools.cs (tap or hold Use).
  changed: "0552",
  related: [
    "vesper",
    "ochre",
    "lumen",
    "rime",
    "power-post",
    "furnace",
    "liquids",
    "freight",
    "kestrel",
    "sealing-foam",
    "vesper-plants",
    "soil-hose",
  ],
  summary:
    "Swift is the small runabout you start with on Vesper. Look for the raised frame around the round cockpit glass.",
  action: "Fly low to spot ore, then carry cargo in the slings beneath the hull.",
  ship: {
    work: "First journeys",
    profile:
      "M0 13L7 11Q9 1 28 1L68 0Q88 0 96 10L100 16Q99 23 88 24L84 23 91 29H94V30H84V29H87L78 23H24L20 29H23V30H13V29H16L19 23 5 20Z M63 2H73Q89 3 94 14H72Z M34 5H45V19H34Z",
  },
  facts: [
    ...shipFacts("Swift"),
    ["Passive nose sensor when parked", "350", "m"],
    ["Passive nose sensor at full reach", "10", "km"],
    ["Maximum clearance for a pulse", "1.5", "km"],
  ],
  hero: {
    src: "/swift-frame.webp",
    alt: "Low sunlight catches the raised frame around Swift’s curved windscreen.",
  },
  sections: [
    {
      // Runtime/CabinSystems.cs (IsOn), SwiftPaint.jpg.
      heading: "Find Swift from the ground",
      body: "Look for a white hull with a rescue orange belly. The side door is between the two rotating titanium pods. On a new journey the cabin starts in night mode. Tap the room switch once for full light.",
      picture: {
        src: "/0552-door.webp",
        alt: "Swift’s side door slides back above the steps. An orange stripe runs beneath the window.",
      },
    },
    {
      // Runtime/Expedition.cs (HandReach, ReachFor, waitForRollRelease), Crafting.cs, Instruments.cs (HandLabel, WalkingAction, AimLine).
      // Runtime/SwiftModel.cs (AimChair), Expedition.cs, Items.cs, Substance.cs (Print.Table).
      heading: "Find the door controls",
      keywords: ["no prompt", "arm’s reach", "auto-close"],
      body: "Look for the black rubber seal around the side door. Walk within 2 m of the door and aim at it. On the ground, tap E or Square to open it. Tap again to close it. The cabin goes quieter and the idle hum fades. Guests can open a locked side door from inside once Swift has landed. Outside at “Locked at helm”, ask the pilot to unlock it. To have the door close behind you, hold the same button for options, point at “Auto-close on” and release. The printer and helm seat also show their controls within 2 m. At the printer, look for “Handheld life detector” to scan on foot or “Oil pump” to collect oil at a seep. Aim at the cushion, the backrest or just beside either one. Tap E or Square to sit down. If you hold E as you sit down, Swift ignores that key until you release it. Press E again to roll right.",
      picture: {
        src: "/0463-door.webp",
        alt: "Swift’s door wheel shows “Open” above “Release” and “Auto-close on” highlighted below.",
      },
    },
    {
      // Footing.cs and GravityMotor.cs (AlongSwift), Expedition.cs, SwiftModel.cs.
      heading: "Leave Swift and climb back aboard",
      keywords: ["side hatch", "boarding", "stuck on steps", "walking in place"],
      body: "After landing, press F or Triangle to stand. If the inner doorway is clear, you face the side door. If the helm door is shut, aim anywhere on it and tap E or Square. A red light on the switch means you need a suit on the other side. Walk to the side door and press E or Square if it’s closed. Wait for the steps to unfold, then walk down. Look under the landing feet for prints in soft soil. Bare rock stays unmarked. To reach the stern, turn along the hull. You can run past the rear engine and keep the path in sight.\nAt night, look for the porch light on the sill and the warm line along the edge of each step. One switch works both. You can approach the open door at an angle. Keep walking towards the middle of the bottom step. Your boots line up with it even if Swift leans on a slope.",
      picture: {
        src: "/0515-porch.webp",
        alt: "A lamp above Swift’s open door lights the sill and both orange-edged steps at night.",
      },
    },
    {
      // BoardingSteps.cs, SillLamp.cs, TreadLamps.cs, CapsizeClimb.cs (BoardSwift).
      // Runtime/WreckExit.cs (AimWreck, BelowSill).
      heading: "When the steps are blocked",
      keywords: ["amber sill", "no steps", "climb aboard"],
      body: "If you’ve dug under the steps, stand below the open door. Look up at the sill. At “Climb aboard”, tap E or Square. This works on a friend’s Swift too.\nThree amber strips light up across the open doorway when the steps have no room to unfold. Walk straight into the low sill and keep moving to climb aboard.\nIf Swift has toppled and you’re outside, stand beneath the open doorway. Look up at the sill and press Space to pull yourself aboard.",
      picture: {
        src: "/0507-blocked.webp",
        alt: "Three amber strips glow across Swift’s sill just above the ground. The steps are tucked away.",
      },
    },
    {
      heading: "Read the ground",
      body: "The nose sensor spots exposed ore automatically. The ring on the right screen shows how far it can see, from 350 m when parked to 10 km as you climb. A new journey starts with Ore selected there. Choose PULSE to mark ore and liquids within 1.5 km. If you see DESCEND TO SCAN, fly lower and send another pulse. Look for SCANNING. Broad lines sweep across your flight path. Follow the bright outline of a vein to see where the ore runs.",
      picture: {
        src: "/helm.webp",
        alt: "The pilot’s seat and instruments under Swift’s curved windscreen.",
      },
    },
    {
      // Runtime/PulseOverlay.cs (selectedOre), FreightPin.cs (ClearSwiftPost).
      heading: "Keep a deposit in sight",
      // Runtime/FreightPin.cs (cockpit turn cue).
      body: "Select an ore or liquid deposit. As you turn, its name and distance shift to either side of Swift’s centre pillar. If the deposit or Home is behind you, the arrow in the cockpit points left or right. Turn that way until the mark comes into view.",
      picture: {
        src: "/0457-pillar.webp",
        alt: "Light oil 45 m sits just right of Swift’s window pillar, above a blue arrow.",
      },
    },
    ...flightCues,
    ...terrainRadar,
    {
      // Runtime/Expedition.cs (HelmAction), KeyMap.cs, HullSweep.cs (FindCrest).
      // Runtime/Journey.cs (Save, Capture), Shore/Resources/Changes.txt 0291.
      // Runtime/FlightControls.cs (GearCall), Avionics.cs (gearRisk).
      // Runtime/Expedition.cs (NoteDescent, StillUp), Hands.cs (Leave).
      heading: "Land for loading",
      keywords: ["lower landing gear", "deploy legs"],
      // Runtime/Expedition.cs (LandingHoldAvailable, SoftSink), ProximityFlight.cs (Thrust).
      body: "As you bank, the horizon tilts behind the speed and height readings. Brake with H to keep your pitch and bank. Press R to level out. Press L or D-pad up to lower or raise the landing gear at any speed. If you hear two chirps or see LEGS OUT, SLOW DOWN, brake or raise the legs before the airflow tears them off. The legs move without rolling Swift upright. On a slope, let Swift level out before you land.\nOver flat, dry ground, release thrust and tap X or Circle once unless Swift is already braking or holding position. Wait for Swift to stop low over the landing spot. Hold only C or L2. With the gear up, Swift slows above the ground. Lower the legs with L or D-pad up and keep holding descent. Even on broken legs, Swift descends at up to 12 m/s at full input and slows to about 1.8 m/s near the ground. Release before touchdown with the gear down to hover.\nIf you try to leave the helm within 10 seconds of descending to a hover 1 to 30 m above land, Swift shows your height. To stand in flight, press F again or hold Triangle again.\nA ridge between the legs can strike the keel before the feet touch down. Look for a low sheet of dust at touchdown. Swift saves automatically on dry land. After a long surface trip, the pause at touchdown is shorter. Use the plate outside the side door to load the slings. Swift leans towards a heavy case as it lifts. If the winch stops at “Low ship power” or “No power”, restore ship power. The slings hold the load while you wait. Your pack, blocks and stores count towards the lower journey limit.",
      picture: {
        src: "/start-door.webp",
        alt: "Two orange-edged steps lead up to Swift’s open side door. A lamp lights the sill.",
      },
    },
    {
      // Runtime/FoamFiller.cs (Aim, UseHolder, Tick), ShipType.cs (Foam).
      heading: "Grab the foam gun",
      keywords: ["foam holder", "foam socket", "hull breach", "air leak"],
      body: "On the porch, look above the crates on the wall facing the helm. Step up to the blue tube. Aim at the gun or the lit socket and press E or Square at “Take foam gun”. Aim at the empty holder and press again to hang it back. It refills in the holder while the ship’s supply lasts.",
      picture: {
        src: "/0384-gun-swift.webp",
        alt: "The cream foam gun hangs on Swift’s tan porch wall beside a glass tube of blue foam.",
      },
    },
    {
      // Runtime/HullWound.cs (Crazing), HullPlating.cs (Strike), Kestrel.cs (Survey), DamageSurvey.cs.
      heading: "Cracks in the windscreen",
      keywords: ["hull damage", "structural survey", "cracked glass"],
      body: "A light blow can leave a star of cracks and still keep the air in. Hold O to see through the hull without leaving your current view. With the side door and skylight shut, look for “Sealed” at the top left. A hole count means air can escape, even if the panel says “No flow”.",
      picture: {
        src: "/0378-cracks.webp",
        alt: "Fine cracks spread across Swift’s windscreen against the blue sky. The glass is still in place.",
      },
    },
    {
      // Runtime/HullPuncture.cs, OpenHold.cs (DoorLoad), DamageSurvey.cs.
      heading: "Is the side door sealed?",
      keywords: ["dent", "Seal lost", "Door torn"],
      body: `Close the side door and skylight. At the helm, hold ${altKey} and click AIR + H2O on the left screen. The right screen shows each room’s pressure in kPa. Pressing Esc leaves AIR + H2O on that screen. A red ring at the side door marks a leak.\nFor DOOR BENT / SEAL LOST, spray foam along the closed door’s seal. For DOOR TORN / SEAL LOST, spray into the tear. Check AIR + H2O again. A blue ring marks the foam seal.`,
      picture: {
        src: "/0534-tear.webp",
        alt: "Grass is visible through a jagged tear below the window in Swift’s closed side door.",
      },
    },
    {
      // Runtime/Burial.cs (Touched), HullPuncture.cs (HullGash), HullSeals.cs, DamageSurvey.cs.
      heading: "Find a leak after a crash",
      keywords: ["broken window", "hull breach", "windscreen"],
      body: "A hard crash can tear Swift’s side door or break the window in it. A slide stretches the tear along the scrape. Hold O and read the location of each hole relative to the side door. Check the glass as well as the metal. Spray sealing foam into the gap and watch the hole count drop. Hull plates only fit torn metal.",
      picture: {
        src: "/0376-glass.webp",
        alt: "Cracks radiate from a jagged hole in Swift’s windscreen in front of the two orange seats.",
      },
    },
    {
      // Runtime/FloraShy.cs (InsideSwift, Mouths, Opening), HandheldScanner.cs, DoorEarth.cs.
      // Expedition.cs (BelowFloor, OfferGroundPickup).
      heading: "When Swift is half buried",
      keywords: ["plant lids", "buried hatch", "Brook Lantern Mat"],
      body: "Open the side door and loose earth can tumble into the cabin. If the sill is below ground, select Dig on the multi-tool and cut a path up the bank. You can stand in the cut without being pulled back aboard.\nBrook Lantern Mat lids stay outside on Vesper. To find a hidden plant, aim the life detector at a lid in the grass beyond the door.",
      picture: {
        src: "/0381-hatch.webp",
        alt: "As Swift’s door slides open, soil blocks the lower half of the doorway. Grass is visible above it.",
      },
    },
    {
      // Runtime/LoadSlings.cs (SlingLatch, Latch), CraneFreight.cs (CraneHands), LineDisplay.cs,
      // Hands.cs and CourierManifest.cs (Unlatch).
      heading: "Unlatch one case in orbit",
      keywords: ["spacewalk", "tether", "cargo sling", "unload"],
      body: "Step off the last tread in orbit and you float beside Swift. Jumping gives you a push. On your own ship, drift beneath the slings on your tether. Free your hands, let go of the hull and stop hauling in. Look up at a case from less than 1.1 m away. When Unlatch names the load, press L or click the left stick (L3). The case goes straight into your hands. The others stay strapped in.",
      picture: {
        src: "/0339-latch.webp",
        alt: "A gloved hand grips one case. The tether leads back to Swift, where another case hangs in orange straps.",
      },
    },
    {
      // Runtime/DroppedItems.cs (ShelfAhead, AimShelf, AimPile), SwiftPlan.json (shelf).
      heading: "The shelf by the bunk",
      keywords: ["storage", "alcove", "put down", "small things"],
      body: "Look for the lit oak shelf in the wall at the head of the bunk. With the multi-tool, hand lamp or another loose thing in your hand, aim at the shelf and press E or Square to put it down. The shelf has room for four different things, and they stay in sight. Aim at one and press E or Square to take it back. The cabin light switch also turns the shelf light on and off.",
      picture: {
        src: "/swift-shelf.webp",
        alt: "An oil canister, a hand lamp, the multi-tool and a life detector stand on two lit oak levels in Swift’s cabin wall.",
      },
    },
    {
      // Runtime/RoofWindow.cs (AimRoof, Tick, Duration, ByHand), DoorHabits.cs (DoorUse, Linger).
      heading: "Open the roof window",
      keywords: ["skylight", "stuck hatch", "guest"],
      body: "Once Swift has landed, look up beside the bunk. Aim at the glass or the small plate on the frame and press E to open the roof window. Guests can do this too. Aim at the rim or plate and press E to close it.\nAim through the centre and press E to take hold. Hold W to climb out. From the roof, take hold the same way and hold S to climb down. On a controller, push the left stick up to climb out or pull it down to climb in. Stop moving to pause, reverse to go back or press E to let go.\nAt the plate, hold E and release over “Auto-close on”. The window closes once everyone is clear. Repeat to turn it off. When Swift’s power pack is empty, the plate goes dark and the window won’t close by itself. Press E to move it by hand at half speed.",
      picture: {
        src: "/swift-roof.webp",
        alt: "Blue sky through the cabin roof window. A small dark plate sits beside the frame.",
      },
    },
    {
      // Tools/Blender/swift/ship.py (inside), cabinwork.py (bulkhead).
      // Expedition.cs (SoftSink, SinkWaits), ProximityFlight.cs.
      heading: "Landing on water and diving",
      keywords: ["ship float", "water landing"],
      body: "Over open water, stop moving sideways and forward or back. Leave the legs up. Hold C or L2 alone until Swift touches the water, then release C or L2. Swift stays afloat. Flying solo, close the side door and skylight before diving. Hold C or L2 again to sink, even with the engines off. Release it to rise, or tap H while diving and release C or L2 to stay at depth. Watch the seabed below and the waves overhead. Tap H again to float up. At HULL OPEN, surface and check for leaks.",
      picture: {
        src: "/cabin.webp",
        alt: "Swift’s bunk beside the window, with the wooden cabin door shut.",
      },
    },
    {
      // Shaders/Glass.shader and Runtime/ShipAcoustics.cs (Cloud).
      heading: "Flying through rain",
      body: "Listen for a rush of air as you fly into cloud. In dense cloud, the drops on Swift’s windscreen catch the light. Inside Swift, the wind dies down and rain taps against the glass. Farther aft you hear it hit the hull.",
      picture: {
        src: "/cloud-pass.webp",
        alt: "Rain streaks across Swift’s windscreen as the ship flies between clouds.",
      },
    },
    {
      // Shore/EngineWash.cs (SeatMainLight). Tools/Blender/swift/ship.py (stern_bell), hullwork.py (stern_pocket, stern_cowl).
      heading: "The main engine",
      body: "Walk around to Swift’s stern. The main engine sits deep inside an oval frame. Four ribs hold the engine bell in place. Look between them for the curved pipes that feed coolant into a ring around the bell. Under power, the inside of the bell glows. Cut the engines and it goes dark.",
      picture: {
        src: "/0503-coast.webp",
        alt: "Four metal ribs support Swift’s dark engine bell between two orange lights.",
      },
    },
    {
      // Runtime/Expedition.cs (SetCruise call), FlightControls.cs (HoverSpeed, CruiseInput), Avionics.cs.
      heading: "Cruise in any direction",
      keywords: ["reverse", "fly backwards", "cruise control", "boost"],
      body: "In flight, press Z and release the controls. Swift keeps your speed and direction relative to her nose as you turn. If you were boosting, boost stays on while power lasts. Below 4 m/s, Swift accelerates straight ahead instead.\nTo reverse, hold S until you’re moving backwards, then release it. Look for CRUISE BACK on the flight panel. Press Z again to coast or X to brake.",
      picture: {
        src: "/drawing-0468-cruise.webp",
        alt: "Z engages cruise. S sends Swift backwards without turning her nose. X brakes.",
      },
    },
    {
      // Runtime/ProximityFlight.cs (Drag, Thrust), ShipMass.cs (DragScale).
      heading: "Coasting in air",
      keywords: ["drag", "cut thrust", "losing speed"],
      body: "Release thrust with cruise off and watch the speed fall. The faster Swift moves through the air, the harder the air pushes back. At high speed, flying tail first causes more drag than flying nose first. Cut the engines in a climb and you can still gain height as you slow down. A heavier load lets her coast farther. In vacuum there’s no air drag.",
      picture: {
        src: "/0358-sleeve.webp",
        alt: "Swift’s cream and green engine sleeve ends in a scorched silver rim beside an orange light.",
      },
    },
    {
      heading: "Speed and engine sound",
      // Runtime/ProximityFlight.cs (Goal, PlanetCruise, Traverse), FlightControls.cs (LimitAt).
      keywords: ["fly fast", "flight speed", "cruise speed"],
      body: "Hold W with the limiter at MAX to aim for cruise speed low over Vesper. All five ships share that target and can fly faster in level flight high in the atmosphere. At steady power the cabin quiets after 45 seconds. By a minute, engine sound can fall to a quarter. Change power or boost to hear it return.",
      picture: {
        src: "/swift-fans.webp",
        alt: "A plated arm curves around Swift’s green fan pod. Two silver clamp rings frame a small hinged door.",
      },
    },
  ],
  drawing: {
    src: "/deck.svg",
    alt: "From stern to bow, the cabin and utility room lead to the porch, then the helm. The side door opens to your right as you face the helm.",
    caption:
      "The porch doubles as an airlock. Shut the doors to the helm and cabin before opening the side door to space. Walk through the door to start a spacewalk.",
  },
};
