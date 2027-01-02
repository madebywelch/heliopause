// Runtime/JourneyStart.cs and OreDisplay.cs (OpenOreScanner), HelmLook.cs.
import { omitted, text } from "../../lib/game";
import {
  allRecipes,
  boxLumps,
  lumpKg,
  materials,
  oreRate,
  ores,
  prints,
  pulse,
  scannerReach,
} from "../../lib/ores";

const rockRange = text("LifeDisplay").includes("game.ScanRocks()")
  ? text("RockFinds").match(/Reach=(\d+)/)
  : null;
// Facts: lib/ores.ts names the file of the game behind each. Finding: OreSweep.cs, OreEye.cs,
// HandheldScanner.cs, Strata.cs. Digging: Crafting.cs, OreBox.cs, Burden.cs. Furnace: Maker.cs.
// Runtime/GroundOre.cs (Route), OrePull.cs and OreAudio.cs.
export default {
  name: "Ores",
  since: "0070",
  // Runtime/Items.cs (Field monocular), Substance.cs (Print.Name).
  changed: "0550",
  related: [
    "cellarer",
    "soil-hose",
    "dray",
    "freight",
    "liquids",
    "swift",
    "vesper",
    "ochre",
    "lumen",
    "rime",
  ],
  summary: "Ores are the rocks you dig up and melt into steel, glass, wire and more.",
  action:
    "Find a deposit from the air, name the rock with the scanner, break it out with the soil hose and carry the lumps to a furnace.",
  keywords: [
    ...ores.flatMap((o) => [o.name, o.mineral, ...(o.mark ? [o.mark] : [])]),
    ...Object.values(materials),
    ...prints.map((p) => p.name),
  ],
  facts: [
    ores.length ? ["Kinds of ore", String(ores.length), "on three planets and Rime"] : omitted,
    ores.length && allRecipes
      ? ["Useful in the furnace", String(ores.filter((o) => o.makes.length).length), "of them"]
      : omitted,
    pulse ? ["Pulse from a ship", `${pulse.least} to ${pulse.most}`, "km"] : omitted,
    // Runtime/CellarerAudio.cs (TickGrit).
    ["Fresh ore audible within", "8", "m"],
    ["Cellarer chimney scan range", "12", "m"],
    ["Depth sampled by Cellarers", "2 to 4", "m"],
    scannerReach ? ["Reach of the hand scanner", String(scannerReach), "m"] : omitted,
    oreRate ? ["Continuous digging in ore", `about ${oreRate}`, "kg/min"] : omitted,
    lumpKg ? ["One lump", String(lumpKg), "kg"] : omitted,
    boxLumps && lumpKg ? ["A full ore box", String(boxLumps * lumpKg), "kg of ore"] : omitted,
  ],
  hero: {
    src: "/ores-field.webp",
    alt: "A split brown copper outcrop has a band of green crust and loose blue stones at its foot.",
  },
  sections: [
    {
      // Runtime/OreSweep.cs (QuestReturn, Tick), PulseOverlay.cs (ScanMarks, LabelDeposits).
      // From orbit: RockFinds.cs (Reach).
      heading: "From the air",
      body: `A new journey starts with the helm scanner set to Ore. If it reads Wildlife, press N to switch. Choose PULSE or press Tab. On a controller, open More with D-pad down and choose Scan pulse.\nIf your pinned quest needs ore, the first pulse follows the nearest matching deposit in range. On Vesper, if no match is in range, the scanner can still point to the nearest surveyed deposit of graphite, quartz or copper matching your quest.\nOn Swift’s right screen, match the sign beside the deposit’s name to your visor. Look for three stripes beside IRON. When a deposit lights up, a line points from its name and distance to the glowing outline. While a quest is on screen, other ores can appear as symbols alone. Aim at a symbol to see the name and distance. If several veins of the same ore share a label, it gives the distance to the nearest one.${rockRange ? `\nIn orbit the same pulse looks for rocks. Within ${Number(rockRange[1]) / 1000} km of a rubble belt or great rock, it marks the find with its name and distance.` : ""}`,
      picture: {
        src: "/0522-helm.webp",
        alt: "The Ore screen shows GRAPHITE beside two stacked layers and a turn of 36° to the left.",
      },
    },
    {
      // Runtime/PulseOverlay.cs (LabelDeposits), PulseMask.cs (Windows), PlaceMarks.cs (SoughtOre), QuestText.cs (SelectDig).
      // Runtime/Ore.cs (Name, FullName), Substance.cs (Items).
      heading: "Read the signs",
      keywords: ["cockpit pillars", "ore names", "ore signs"],
      body: "As you turn, the label on a glowing rock can move to the next window to clear a pillar.\nOn foot, First iron and Find graphite keep the ore marked while you switch tools. Three diagonal stripes mean Iron. Two stacked layers mean Graphite.\nThe scanner, quests, pack and furnace use the same short names. Select an ore in your pack to see its full name.\nIron (Banded iron)\nGraphite (Graphite schist)\nQuartz (Quartz reef)\nCopper (Copper ore)",
      picture: {
        src: "/ores-pulse.webp",
        alt: "Three diagonal stripes sit below “Iron 1.0 km”. A six-sided crystal marks quartz to the left and a blue drop marks oil to the right.",
      },
    },
    {
      // Runtime/OreSweep.cs (GlowSeconds), PlaceMarks.cs (DrawFollowed), FreightPin.cs (DrawPin, ClearSwiftPost).
      // Runtime/JourneyStart.cs (bay, Start.Matches, Finds, Showings), Journey.cs (BaySchist).
      heading: "Follow a marker",
      body: "On new journeys from build 0466, the first graphite deposit is about 600 to 700 m from Swift’s starting site. On older Swift journeys, choose Continue to use the original survey marks for graphite, quartz and copper again. Pin Find graphite before you pulse. The ore your quest needs stands out. Look straight at a fainter mark to bring it into view.\nThe glow fades after ten seconds. On the right screen, squares mark ore and rings mark liquids. Select a square or choose NEXT. Match the sign beside the name to your visor. Follow STEER until it reads AHEAD. In Swift, the selected label slides clear of the centre pillar as you turn.\nIf your pinned quest covers the deposit, steer towards the arrow beside the quest until the ore marker comes back into view. Direct gives the straight-line distance to the deposit.",
      picture: {
        src: "/drawing-0466-survey.webp",
        alt: "At the main landing site, quartz lies north of Swift, graphite farther north and copper southeast.",
      },
    },
    {
      // Runtime/OreSweep.cs, QuestWindow.cs, FreightPin.cs (OreLead).
      // Runtime/OreDisplay.cs, OreSweep.cs (FollowingSelection).
      heading: "Which deposit is mine?",
      body: "For the Hand lamp, follow an existing Quartz or Copper mark without scanning again. After you gather quartz, Swift’s Ore screen follows the quest to copper unless you’ve selected another deposit yourself. Match the name and distance under your quest to the marker. Here the arrow points left to Copper, 1.3 km away. The closer red outlines mark iron. Another pulse keeps your target even if it’s now beyond scan range. Once you mine it out, a new pulse can pick another find.",
      picture: {
        src: "/0499-pulse.webp",
        alt: "Both A light to carry and the left arrow show Copper at 1.3 km. Iron lies 160 m ahead.",
      },
    },
    {
      // Runtime/QuestText.cs (GraphiteFlight, LandingStep), PlaceMarks.cs, PulseOverlay.cs.
      // Journey.cs (Start), Strata.cs (StandingSchist), ReliefMap.cs (DefaultTerrain).
      // QuestText.cs (Mine, SelectDig, Equip), GroundTool.cs (Range), GroundOre.cs (OrePin, QuestEdge).
      heading: "Fly to the graphite",
      body: "With Find graphite pinned, watch the top left of the windscreen. Start the engines with I and hold Space to lift off. Steer towards the arrow and press W to fly. Release thrust at “Get ready to brake”. If “Coast” shows a countdown, wait. When asked to tap the brake, press X or Circle once. Wait for Swift to slow down. Follow the descent cues over flat ground. Press L or D-pad up only when asked to lower the landing gear. At “Hold”, hold only C or L2 until touchdown.\nOlder journeys can put graphite farther away. On foot, walk towards the marker and watch the distance shrink. On solo journeys started in Vesper’s western bay from build 0500, look for dark, shiny ridges sticking out of the soil. Within 6 m of the Graphite mark, Find graphite prompts you to equip the multi-tool or switch to Dig. The mark can shift to exposed rock within reach of the multi-tool. Aim there. In older saves the graphite can lie underfoot. Dig at the marker if it shows a depth.",
      picture: {
        src: "/0500-graphite.webp",
        alt: "Silver streaks catch the light on two dark ridges of graphite above the soil on Vesper.",
      },
    },
    {
      // Runtime/PulseOverlay.cs (DepositTag), FreightPin.cs (SwiftBrow, DrawPin).
      heading: "When the deposit is below Swift",
      body: "If the selected deposit drops behind an instrument screen, look just above the screen for its name and arrow. The arrow points towards the deposit. The same guide works for liquids.",
      picture: {
        src: "/0455-arrow.webp",
        alt: "An arrow under “LIGHT OIL 22 m” points down just above Swift’s scanner.",
      },
    },
    {
      // Runtime/QuestText.cs (Mine), GroundHand.cs (CanDigAt, BeyondReach).
      heading: "Aim at buried ore",
      keywords: ["Step closer", "Aim down", "Switch from Level to Dig"],
      body: "If you see “Switch from Level to Dig”, press R or click the right stick. For iron, aim at the red bands under the mark. For graphite, quartz or copper, follow the mark left or right as the quest directs.\n“Step closer” means the ground at the mark is out of reach. Walk towards it. At “Aim down”, move the digging circle over the mark. When the quest says “Hold”, hold the left mouse button or R2. Keep the circle on the mark as the hole deepens.",
      picture: {
        src: "/drawing-0514-aim.webp",
        alt: "The graphite mark starts to the right of the digging circle. Aim down and right until the circle covers the spot beneath the mark.",
      },
    },
    {
      // Shore/Outcrop.hlsl, Shards.cs, Strata.hlsl.
      heading: "Iron or copper?",
      body: "Follow rust uphill to Banded iron. Its red and grey layers wrap around chipped edges. Freshly cut Graphite has broad silver folds. Copper ore has a bright green and blue crust that stands out from a distance.",
      picture: {
        src: "/0522-iron.webp",
        alt: "Red and grey bands wrap around the chipped edges of an iron outcrop above the sea.",
      },
    },
    {
      // Shore/Shards.cs and Outcrop.hlsl.
      heading: "Loose copper",
      body: "Look for crossing green and blue seams on loose Copper. Follow the pieces uphill to the outcrop.",
      picture: {
        src: "/0544-copper.webp",
        alt: "A loose copper stone with bright green and blue patches on its broken faces.",
      },
    },
    {
      // Runtime/Reefs.cs, Groundwork.cs and Shore/Shards.cs.
      heading: "Loose quartz",
      body: "Look for broken white stones below a Quartz reef. Follow them uphill to the white blades of the outcrop.",
      picture: {
        src: "/0542-quartz.webp",
        alt: "Loose white quartz with chipped edges lies on dark soil below the reef.",
      },
    },
    {
      // Runtime/Latch.cs (ScanPress), GroundJudge.cs, GroundOre.cs.
      // Runtime/ColonyCellarer.cs (Spoil, Chimney) and HandheldScanner.cs (ReadOre).
      // Runtime/Strata.cs (Lens, Regional), HandheldScanner.cs (SurfaceOre).
      heading: "On foot",
      body: "Look for a line of stained rock where few plants grow. Loose stones of the same colour lie downhill from it, so walk up the trail. With the multi-tool, hold the backtick key (`) just left of 1 on a US keyboard or D-pad down, point right to Scan and release. Hold the left mouse button or R2 over bare rock to read the ore and its grade. You can also use the right mouse button or L2. ALTERED means ore may lie below. “0.6 m down” or “0.6 m in” means the ore is still covered by that much ground. Dig there until it shows. Scan again after each cut. The scan skips ground you’ve already dug away.\nIn Vesper’s terrain preview, “Nearby” can pick up exposed iron, graphite, quartz or copper within 2 m of your aim on undisturbed ground. Sweep across the rock until the distance from your aim shrinks and “Nearby” disappears with the ore name still showing. Switch to Dig and aim at that spot.",
      picture: {
        src: "/ores-line.webp",
        alt: "A line of rust-stained rocks sticks out of the snow, the top of a gold vein.",
      },
    },
    {
      // Runtime/Inventory.cs (RememberOre), QuestText.cs (Scan, Mine), QuestWindow.cs (ToolRing).
      heading: "Switch from Scan to Dig",
      body: "When Scan finds the ore your quest asks for, release the scan button and stay by the rock. “Choose Dig” stays on your visor while you open the tool ring. Hold the backtick key (`) just left of 1 on a US keyboard or D-pad down, point up to Dig and release. Aim at the same spot. At “Hold”, hold the left mouse button or R2.",
      picture: {
        src: "/choose-dig.webp",
        alt: "Dig is highlighted at the top of the tool ring. The Find graphite quest still says “Choose Dig”.",
      },
    },
    {
      // Runtime/ColonyCellarer.cs (Spoil, Chimney), CellarerAudio.cs (TickGrit), HandheldScanner.cs (ReadOre).
      heading: "Read a Cellarer chimney on Ochre",
      keywords: ["ticking", "grit"],
      body: "Watch for coloured grit rolling down the mound. Close up, you can hear it tick against the rim. Within 12 m, choose Scan on the multi-tool and hold the right mouse button over the grains. The colour matches the richest ore the Cellarers found 2 to 4 m below. The scanner gives its name and grade.",
      picture: {
        src: "/cellarer-grit.webp",
        alt: "Dark blue-grey grains of titanium ore lie on the rim and slopes of a Cellarer chimney.",
      },
    },
    // Runtime/GroundStream.cs (Iron, Jasper, Hematite), FreightBoard.cs (IronOrder).
    {
      // GroundOre.cs (TargetEdge, FollowOre), GroundHand.cs (heldDig, Heat, CoolTime), Groundwork.cs (LooseOre).
      heading: "Out of the rock",
      body: "In Dig, hold the left mouse button or R2 on exposed ore. If the scanner reads “Copper” through soil, keep digging at the same spot. Keep holding if the tool glows and pauses. It resumes after two seconds. The beam tries the rock you aim at first. At Swift’s quest marks it can then catch exposed ore along the rim. If you dig under a loose stone, it falls to the floor of the pit. Aim at the stone to collect it. At the edge of a scanned graphite deposit, aim at the exposed dark rock. If the tool says “Too close”, step back. The forked beam lights the rock and moves to the next exposed piece within reach. Watch the ore curve around the edge towards your multi-tool. Listen for a knock as each lump lands. Keep banded iron raw if you want to trade it for building crates on Lumen aboard Dray.",
      picture: {
        src: "/hose-iron.webp",
        alt: "Red and grey chips fly from the bands of an iron deposit into the soil hose.",
      },
    },
    {
      // Runtime/OreBox.cs (Land, Knock), Messages.cs (Collected, Notify), Instruments.cs (Present).
      heading: "How much ore did you pick up?",
      // Runtime/Instruments.cs positions pickup messages above walking actions and the belt.
      // Runtime/CrewSession.cs (Visiting), OreBox.cs (Near, Tick, NoRoom, Settle), CrewGear.cs (RestoreOre, Stow).
      keywords: ["ore pickups", "box full", "belt", "Ore lost", "guest"],
      body: "Look near the bottom centre for the ore name and weight, even when the belt folds away. The kilograms add up while you keep sending the same ore to the same place. The message clears after three seconds. Carrying over 60 kg slows you down.\nVisiting a friend’s Swift? Ore goes into your own pack, even beside an ore box. A full pack can still take a lump that fits a stack you’ve started. At “Already mined. Try another rock”, a crewmate got there first. “Ore lost. Free a slot in your pack.” means that lump is gone.\nFlying your own ship? Even as a guest, set your own ore box within 10 m of the rock. Watch “→ Pack” change to “→ ore box”. At “Box full”, set down another box or make room in your pack.\nOre still flying to your pack counts when you quit. If you lose the connection as a guest, check your pack when you rejoin. Spare ore goes to your ship stores. If those are full, clear space there for the rest.",
      picture: {
        src: "/tool-box-ground.webp",
        alt: "Two open ore boxes stand in the grass. Green and brown lumps fill the one on the left.",
      },
    },
  ],
};
