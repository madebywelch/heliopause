// Runtime/RobotPlan.cs, Items.cs, HomePad.cs, RobotAway.cs, HomeShape.cs, PadSurvey.cs, IslandStream.cs (gravelPaving).
import { photos, work } from "../../lib/home";
import { weight } from "../../lib/stock";
export default {
  name: "Landing pad",
  keywords: ["landing platform", "parking"],
  since: "0111",
  changed: "0243",
  hero: photos.pad,
  summary: "A landing pad gives ships and vehicles a level steel surface.",
  action: "Place a robot first, then choose Robots 1 and drag a square near its charger.",
  facts: [
    ["Standard pad", "6 × 6", "m"],
    ["Per plate", "1", "crate"],
    ["Stock", "480", "kg"],
    weight("With one robot", ["Charger"], 480),
  ],
  sections: [
    {
      heading: "Follow the plates",
      body: "The robot brings one crate per plate and welds the seams. The plates cover small stones, leaving the surface clear. If it parks short of the last row, bring more stock. Wait for it to drive clear before landing. Hold X with the Builder to recover the crates.",
      picture: photos.weld,
    },
    {
      heading: "On uneven ground",
      body: "For a strip two pads long, select Pad and tap T for a larger survey. Click a green section to order it. If you see Grade and pave, Shift-click and leave turning space for the blade. Hold X on the ordered section to cancel grading.",
      picture: photos.strip,
    },
  ],
  drawing: work,
  related: ["charger", "robot", "swift", "home"],
};
