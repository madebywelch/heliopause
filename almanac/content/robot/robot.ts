// Runtime/RobotFrame.cs, RobotPlan.cs, RobotCrew.cs, HomeBoard.cs, HomeFrames.cs, HomeShape.cs.
import { photos, work } from "../../lib/home";
import { kg } from "../../lib/stock";
export default {
  name: "Builder robot",
  since: "0111",
  changed: "0169",
  hero: photos.builder,
  summary: "A builder robot hauls steel, closes frames and lays landing pads.",
  action: "Draw the room, then place Robot from slot 2 on the Robots page near an outside wall.",
  facts: [
    ["With charger", String(kg("Charger")), "kg"],
    ["Per trip", "30", "kg"],
    ["Onboard battery", "1.2", "kWh"],
  ],
  sections: [
    {
      heading: "Send or recall",
      body: "Aim the Builder at a bare frame. Press Option + E on Mac or Alt + E on Windows. The order reserves the full cost to finish it. Repeat on that frame to return the steel. Hold E alone for parts you can reach only from inside.",
      picture: photos.house,
    },
    {
      heading: "Watch the ring",
      body: "Amber means working, green charging and warm white resting. For red, clear the route and check power and stock. Robots keep working in storms. If a jet knocks one over, give it room to rise or press E to help.",
      picture: photos.yard,
    },
    {
      heading: "Working in pairs",
      body: "After paving ends, press E at the charger to add a second robot and dock. With one charger and at most one finished pad, order a different frame for each. Order a third and look for Queued. The next free robot takes it.",
      picture: photos.press,
    },
  ],
  drawing: work,
  related: ["charger", "pad", "room", "home"],
};
