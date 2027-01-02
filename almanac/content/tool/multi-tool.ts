// Runtime/HomeCraft.cs (HomeRecipe.Choices, Destination), HomeBuild.cs.
// Runtime/WayIn.cs (PrepareToolRing), HandsTools.cs, Hands.cs, Inventory.cs (LoadBelt, GripOffer), HomeWheel.cs.
import { photos } from "../../lib/home";

export default {
  name: "Multi-tool",
  keywords: [
    "multitool",
    "tool ring",
    "claw",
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
  changed: "0547",
  related: ["soil-hose", "home", "furnace", "first-flight", "sealing-foam", "liquids"],
  summary: "The claw digs, scans and magnifies. The Builder sits beside it on your belt.",
  action:
    "On foot, hold the backtick key (`) just left of 1 on a US keyboard and point with the mouse, or hold D-pad down and point with the right stick. Release when the centre reads Dig, Scan or Look. Release on Cancel to keep your last mode.",
  hero: {
    src: "/claw-mate-scan.webp",
    alt: "A pilot holds the multi-tool in Scan mode. The claw opens around a turquoise ring.",
  },
  facts: [
    ["Up", "Dig", "Soil hose"],
    ["Right", "Scan", "Handheld life detector"],
    ["Left", "Look", "Field monocular"],
  ],
  sections: [
    {
      // Runtime/ClawCasting.cs, ClawRig.cs (ReadClaw). ClawViews.cs shows ClawMode order.
      heading: "Three modes, one grip",
      body: "The claw opens to scoop soil in Dig, spreads around a turquoise light in Scan and frames an orange lens in Look. For sealing foam, draw the separate foam gun from your belt.",
      picture: {
        src: "/claw-mate-scan.webp",
        alt: "The claw spreads around a turquoise light in Scan mode.",
      },
    },
    {
      // Runtime/JourneyNext.cs (Ponder, FacingOre), JourneyRecord.cs (clues).
      heading: "First ore and first shelter",
      body: "In a solo New journey with hints on, face exposed ore before collecting any. If you need to switch to Dig, hold the backtick key (`) just left of 1 on a US keyboard, move up and release. The hint clears when you switch. At an ore mark with Dig ready, the hint tells you to dig down.",
      picture: {
        src: "/tool-ring.webp",
        alt: "The ring shows Dig above Cancel, Look on the left and Scan on the right.",
      },
    },
    {
      // Runtime/GroundOre.cs, GroundTool.cs, OrePull.cs, OreAudio.cs.
      // Runtime/GroundJudge.cs, HomeLedger.cs (Undercuts), HandheldScanner.cs (SurfaceOre).
      heading: "Find and cut iron",
      keywords: ["earth canister full", "loose ore"],
      // Runtime/Latch.cs (ScanPress).
      body: "Use Look for a closer view or Scan to read the ore name and grade. Hold the right mouse button or L2 for either. In Scan you can also hold the left mouse button or R2 on bare rock. Read the distance from the spot you’re aiming at. “Down” means the ore lies below it. “In” means dig into the face. Switch to Dig and hold the left mouse button or R2 on the same spot. Scan again after a cut to check how much ground is left. At “Too close. Step back to dig”, back away until the beam catches the rock. At “Something stands here”, aim farther from the floor or machine. Read the ore name on the claw. The gold bar fills for each lump. After the first tenth of a second, you can release for up to a quarter of a second and resume on the same spot. Keep holding as the forked beam jumps to nearby pieces. The hum continues while the beam and loose ore bend around rock edges. Let go before switching modes. A full earth canister still lets you take loose ore. Any extra earth you dig is lost.",
      picture: {
        src: "/0533-iron.webp",
        alt: "A blue beam catches a red rock. The claw reads Iron above a partly filled gold bar.",
      },
    },
    {
      // Runtime/ClawRig.cs (ReadClaw), GroundHand.cs.
      heading: "What does the bar measure?",
      body: "An ore name or “Tree” means the gold bar tracks the cut. Keep holding until the lump breaks free or the tree falls. When the screen reads SOIL, the bar shows how full the canister is. Read the volume in cubic metres above it.",
      picture: {
        src: "/claw-hand-dig.webp",
        alt: "Soil streams into the claw. Its screen reads SOIL and 2.9 m³ above a short blue bar.",
      },
    },
    {
      // Runtime/Items.cs (ItemStack.Of), GroundOre.cs (Beat), GroundHand.cs (CutSpeed, Opening).
      heading: "Basic multi-tool",
      body: "In a new journey, look for six dark blades close together. Hold Dig on exposed ore and the gold bar fills in 0.57 seconds per lump. Keep digging into soft soil and the claw cuts at up to 2.60 m/s.\nA tool saved before build 0531 already cuts ore in 0.40 seconds. You can still upgrade it to dig faster.",
      picture: {
        src: "/0533-basic.webp",
        alt: "Soil streams between the closely spaced dark blades of the basic multi-tool.",
      },
    },
    {
      // Runtime/Crafting.cs (Knows, UpgradeSlot, Hand), Substance.cs (Print.Table), MakerDisplay.cs, Inventory.cs (UpgradedTool), OreAudio.cs.
      heading: "Upgrade multi-tool",
      body: "Finish “A light to carry”. Bring your multi-tool and one steel bar to Swift’s printer. Select “Upgrade multi-tool” and press Print. When the print finishes, press “Upgrade multi-tool” to fit the new blades. The tool stays in its slot. You can upgrade it once. Look for a + on your belt and “Upgraded multi-tool” in your pack.\nIn Dig, the amber blades spread wider and the hum drops in pitch. The gold bar fills in 0.40 seconds per lump. The claw cuts through ground 25% faster, up to 3.25 m/s in soft soil.",
      picture: {
        src: "/0533-upgrade.webp",
        alt: "Amber blades spread wide around a stream of soil. A bright ring circles the upgraded claw.",
      },
    },
    {
      // Runtime/CrewReplica.cs (Hose), CrewHose.cs (Receive, Show), CrewSuit.cs (Mine).
      heading: "Watch a friend mine",
      keywords: ["mining beam", "crew", "multiplayer"],
      body: "Near a wall, a crewmate tucks the claw against their suit. Stand within 80 m of a crewmate cutting ore. Follow the blue beam from the rock to their claw. As each piece breaks free, you can see it travel back along the beam.",
      picture: {
        src: "/0390-mining.webp",
        alt: "A reddish lump of ore hangs midway along the blue beam between a bright cut in the grass and a pilot’s claw.",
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
        alt: "The loose soil hose provides the digging head for the claw.",
      },
    },
  ],
};
