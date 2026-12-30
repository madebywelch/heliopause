// Runtime/HandsTools.cs, Hands.cs, Inventory.cs (LoadBelt, GripOffer), HomeWheel.cs.
import { photos } from "../../lib/home";

export default {
  name: "Multi-tool",
  keywords: [
    "multitool",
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
  changed: "0279",
  related: ["soil-hose", "home", "furnace", "first-flight", "sealing-foam", "liquids"],
  summary: "One belt slot holds the soil hose, Builder, life detector and monocular.",
  action:
    "On foot, hold backquote (`) and point with the mouse, or hold D-pad down and point with the right stick. Release to choose. Release in the centre to keep your last mode.",
  hero: {
    src: "/claw-clicks.webp",
    alt: "The four clicks of the claw in order from Dig to Scan, Build and Look.",
  },
  facts: [
    ["Up", "Dig", "Soil hose"],
    ["Down", "Build", "Builder"],
    ["Right", "Scan", "Life detector"],
    ["Left", "Look", "Field monocular"],
  ],
  sections: [
    {
      heading: "Find and cut iron",
      body: "Use Look for a closer view or Scan to read the grade of exposed rock. Hold the right mouse button or L2 for either. Switch to Dig and hold the left mouse button or R2 to cut the rock. Let go and press again after changing modes.",
      picture: {
        src: "/hose-iron.webp",
        alt: "Red and grey chips fly from the striped rock into the soil hose.",
      },
    },
    {
      heading: "From shelter to furnace",
      body: "Unfold the building crate on flat ground. Choose Build, then hold Q or L1 for parts. Choose Furnace on the Living page and place it on the shelter floor with the left mouse button or R2. Building uses nearby stock. For welding, draw the separate foam gun. To collect oil, take a canister.",
      picture: photos.furnace,
    },
    {
      heading: "Combine loose tools",
      body: "If you have all four tools loose in your pack, select the soil hose or Builder and choose Make multi-tool. The new grip takes the hose’s place. Put it in Quick access to choose modes on foot.",
      picture: {
        src: "/tool-builder.webp",
        alt: "The separate Builder that fits into the multi-tool.",
      },
    },
  ],
};
