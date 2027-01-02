// Runtime/HomeCraft.cs (HomeRecipe.Choices, Destination), HomeBuild.cs.
// Runtime/WayIn.cs (PrepareToolRing), HandsTools.cs, Hands.cs, Inventory.cs (LoadBelt, GripOffer), HomeWheel.cs.
import { photos } from "../../lib/home";

export default {
  name: "Multi-tool",
  keywords: [
    "multitool",
    "tool ring",
    "dig",
    "Upgrade multi-tool",
    "Hand lamp",
    "Soil hose",
    "cutter",
    "Builder",
    "life detector",
    "scanner",
    "field monocular",
    "spade",
    "weld",
    "oil",
  ],
  since: "0279",
  // Runtime/Hands.cs (CanResume), GroundHand.cs (lastChip), HomeBoard.cs (HoldBar).
  // Runtime/HandsTools.cs (Function), Items.cs.
  changed: "0553",
  related: ["soil-hose", "home", "furnace", "first-flight", "sealing-foam", "liquids"],
  summary: "The multi-tool digs, scans and magnifies. The Builder sits beside it on your belt.",
  action:
    "On foot, hold the backtick key (`) just left of 1 on a US keyboard and point with the mouse, or hold D-pad down and point with the right stick. Release when the centre reads Dig, Scan or Look. Release on Cancel to keep your last mode.",
  hero: {
    src: "/tool-lens.webp",
    alt: "A blue light glows inside the fixed lens at the front of the multi-tool.",
  },
  facts: [
    ["Up", "Dig", "Soil hose"],
    ["Right", "Scan", "Handheld life detector"],
    ["Left", "Look", "Field monocular"],
  ],
  sections: [
    {
      // Runtime/ClawRig.cs (ReadClaw, Draw), ShellCasting.cs (SidePlate), HandheldScanner.cs (Range), LifeDetector.cs.
      heading: "Three modes, one grip",
      body: "The fixed lens glows as you cut. The round screen shows soil volume or cutting progress in Dig. Scan shows nearby targets as dots or identifies ore. At “No match”, aim at a plant, animal or ore within 64 m. The separate life detector calls this range “SWEEP”. Look shows distance and zoom. For sealing foam, draw the separate foam gun from your belt.",
      picture: {
        src: "/mode-menu.webp",
        alt: "A shovel marks Dig above Cancel, an eye marks Look on the left and three arcs mark Scan on the right.",
      },
    },
    {
      // Runtime/QuestText.cs (SelectDig), QuestWindow.cs (ToolRing).
      heading: "Switch to Dig",
      body: "When the quest says “Choose Dig”, hold the backtick key (`) just left of 1 on a US keyboard, move up and release. Aim at the same rock. At “Hold”, hold the left mouse button or R2.",
      picture: {
        src: "/choose-dig.webp",
        alt: "Dig is highlighted at the top of the tool ring. The Find graphite quest still says “Choose Dig”.",
      },
    },
    {
      // Runtime/GroundOre.cs, GroundTool.cs, OrePull.cs, OreAudio.cs.
      // Runtime/GroundJudge.cs, HomeLedger.cs (Undercuts), HandheldScanner.cs (SurfaceOre).
      heading: "Find and cut iron",
      keywords: ["earth canister full", "loose ore"],
      // Runtime/Latch.cs (ScanPress).
      body: "Use Look for a closer view or Scan to read the ore name and grade. Hold the right mouse button or L2 for either. In Scan you can also hold the left mouse button or R2 on bare rock. Read the distance from the spot you’re aiming at. “Down” means the ore lies below it. “In” means dig into the face. Switch to Dig and hold the left mouse button or R2 on the same spot. Scan again after a cut to check how much ground is left. At “Too close. Step back to dig”, back away until the beam catches the rock. At “Something stands here”, aim farther from the floor or machine. Look for an orange spot where the beam hits. Read the ore’s symbol on the round screen, such as Fe for iron or Cu for copper. In Scan, GRADE tells you how rich the ore is. In Dig, the percentage under the symbol tracks one lump. It starts over when the ring closes. After the first tenth of a second, you can release for up to a quarter of a second and resume on the same spot. Keep holding as the forked beam jumps to nearby pieces. The hum continues while the beam and loose ore bend around rock edges. Let go before switching modes. A full earth canister still lets you take loose ore. Any extra earth you dig is lost.",
      picture: {
        src: "/iron-beam.webp",
        alt: "A blue beam splits into strands where it hits the red iron ore.",
      },
    },
    {
      // Runtime/ClawRig.cs (ReadClaw), GroundHand.cs.
      heading: "What does the ring measure?",
      body: "The ring and percentage around an ore symbol or “Tree” track the cut. Keep holding until the ring closes and the lump breaks free or the tree falls. When you dig soil, the ring shows how full the canister is. Read the volume in m³ at the centre.",
      picture: {
        src: "/soil-stream.webp",
        alt: "Clumps of soil stream out of a shallow pit from the centre of the aiming circle.",
      },
    },
    {
      // Runtime/Items.cs (ItemStack.Of), GroundOre.cs (Beat), GroundHand.cs (CutSpeed, Heat, CutLimit, CoolTime).
      heading: "Basic multi-tool",
      body: "In a new journey, hold Dig on exposed ore and the ring closes in 0.57 seconds per lump. In soft soil the tool cuts at up to 2.60 m/s.\nKeep holding Dig if the tool glows and pauses. After 8.5 seconds of continuous ground cutting it cools for two seconds, then starts again.\nA tool saved before build 0531 already cuts ore in 0.40 seconds. You can still upgrade it to dig faster.",
      picture: {
        src: "/cut-iron.webp",
        alt: "A blue ring wraps partway around Fe on the multi-tool’s round screen.",
      },
    },
    {
      // Runtime/Crafting.cs (Knows, UpgradeSlot, Hand), Substance.cs (Print.Table), MakerDisplay.cs, Inventory.cs (UpgradedTool), OreAudio.cs.
      heading: "Upgrade multi-tool",
      body: "Finish “A light to carry”. Bring your multi-tool and one steel bar to Swift’s printer. Select “Upgrade multi-tool” and press Print. When the print finishes, press “Upgrade multi-tool”. The tool stays in its slot. You can upgrade it once. Look for a + on your belt and “Upgraded multi-tool” in your pack.\nLook for amber fins beside the screen. In Dig, the hum drops in pitch. The ring closes in 0.40 seconds per lump. The multi-tool cuts through ground 25% faster, up to 3.25 m/s in soft soil. It runs for 12.75 seconds before cooling.",
      picture: {
        src: "/cut-tree.webp",
        alt: "Amber fins sit beside the round screen. A blue ring closes around “Tree”.",
      },
    },
    {
      // Runtime/CrewReplica.cs (Hose), CrewHose.cs (Receive, Show), CrewSuit.cs (Mine).
      heading: "Watch a friend mine",
      keywords: ["mining beam", "crew", "multiplayer"],
      body: "Near a wall, a crewmate tucks the multi-tool against their suit. Stand within 80 m of a crewmate cutting ore. Follow the blue beam from the rock to their multi-tool. As each piece breaks free, you can see it travel back along the beam.",
      picture: {
        src: "/ore-in-flight.webp",
        alt: "A lump of ore travels along a curved blue beam above the grass.",
      },
    },
    {
      heading: "Draw the Builder",
      body: "At “STEP OUTSIDE TO BUILD”, leave Swift through the side door. Press 2 in New journey or 8 in Creative. On a controller, cycle to the Builder with R1. In an older flight, look for it in a free belt slot or in your pack. To replace one, take 6 steel and 2 circuits to the ship printer.",
      picture: {
        src: "/tool-builder.webp",
        alt: "The Builder shows the cost of the wall ahead.",
      },
    },
    {
      heading: "From shelter to furnace",
      body: "Unfold the building crate on flat ground. Connect the shelter cable to Swift. Press Tab or D-pad up, open Craft and make a Furnace. Equip it from your belt. Aim at the shelter floor and left-click or press R2. In a journey, the furnace uses 110 blocks from nearby supplies. In Creative the parts are free. To collect oil, take a canister.",
      picture: photos.furnace,
    },
    {
      heading: "Combine loose tools",
      body: "Loose tools still work separately. To combine all three, open your pack away from storage, select the soil hose and choose “Combine three tools”. The new grip takes the hose’s place. Put it on your belt to choose modes on foot.",
      picture: {
        src: "/dig-hero.webp",
        alt: "The separate soil hose has two grips and a clear canister.",
      },
    },
  ],
};
