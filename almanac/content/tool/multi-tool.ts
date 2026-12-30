// Runtime/WayIn.cs (PrepareToolRing), HandsTools.cs, Hands.cs, Inventory.cs (LoadBelt, GripOffer), HomeWheel.cs.
import { photos } from "../../lib/home";

export default {
  name: "Multi-tool",
  keywords: [
    "multitool",
    "tool ring",
    "claw",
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
  changed: "0314",
  related: ["soil-hose", "home", "furnace", "first-flight", "sealing-foam", "liquids"],
  summary:
    "The multi-tool is a claw with four working ends. You start with all four in one belt slot in New journey and Free flight.",
  action:
    "On foot, hold backquote (`) and point with the mouse, or hold D-pad down and point with the right stick. Release to choose. Release in the centre to keep your last mode.",
  hero: {
    src: "/claw-mate-scan.webp",
    alt: "A pilot holds the multi-tool in Scan mode. The claw opens around a turquoise ring.",
  },
  facts: [
    ["Up", "Dig", "Soil hose"],
    ["Right", "Scan", "Life detector"],
    ["Down", "Build", "Builder"],
    ["Left", "Look", "Field monocular"],
  ],
  sections: [
    {
      // Runtime/ClawCasting.cs, ClawRig.cs (ReadClaw). ClawViews.cs shows ClawMode order.
      heading: "Four ends, one grip",
      body: "From left to right, the claw opens to scoop soil in Dig, spreads around a turquoise light in Scan, closes to a point in Build and frames an orange lens in Look. The screen facing you changes with the tip.",
      picture: {
        src: "/tool-four.webp",
        alt: "Above each tip, the screen shows soil volume for Dig, a sweep for Scan, building stock for Build or distance for Look.",
      },
    },
    {
      // Runtime/JourneyNext.cs (Ponder, FacingOre), JourneyRecord.cs (clues).
      heading: "First ore and first shelter",
      body: "In a solo New journey, face exposed ore before collecting any, or stand over an unfamiliar ore mark. Watch for the Dig hint. Hold backquote (`), move up and release. Near your first shelter, before you fit a furnace, a second hint points down to Build. Each hint appears once.",
      picture: {
        src: "/tool-ring.webp",
        alt: "The tool wheel highlights Dig at the top, opposite Build at the bottom.",
      },
    },
    {
      heading: "Find and cut iron",
      body: "Use Look for a closer view or Scan to read the grade of exposed rock. Hold the right mouse button or L2 for either. Switch to Dig and hold the left mouse button or R2 to cut the rock. Let go before switching modes. The tool ring opens more smoothly after digging. Press again to use the new tip.",
      picture: {
        src: "/claw-hand-dig.webp",
        alt: "Soil flies from a fresh hole into the open claw. The screen reads DIG.",
      },
    },
    {
      // Runtime/WayIn.cs preloads the Build portrait for a belt grip. HeldTools.cs draws the stock readout.
      heading: "Switch to Build",
      body: "Point down on the tool ring and release before opening the parts menu. The claw closes to a point and its screen shows building stock in kilograms. The first switch to Build is now smoother.",
      picture: {
        src: "/claw-hand-build.webp",
        alt: "A white outline marks the room on the ground. The claw reads FITS above the stock gauge.",
      },
    },
    {
      heading: "From shelter to furnace",
      body: "Unfold the building crate on flat ground. In Build, hold Q or L1 for parts. Choose Furnace on the Living page and place it on the shelter floor with the left mouse button or R2. Building uses nearby stock. For welding, draw the separate foam gun. To collect oil, take a canister.",
      picture: photos.furnace,
    },
    {
      heading: "Combine loose tools",
      body: "Loose tools still work separately. To combine all four, open your pack away from storage, select the soil hose or Builder and choose Make multi-tool. The new grip takes the hose’s place. Put it in Quick access to choose modes on foot.",
      picture: {
        src: "/tool-pack.webp",
        alt: "The pack marks three slots Free and the soil hose slot Multi-tool.",
      },
    },
  ],
};
