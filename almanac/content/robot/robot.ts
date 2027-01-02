// Builder slots: Runtime/HomeWheel.cs (Pages), HomeShape.cs (Name).
// Runtime/RobotFrame.cs, RobotPlan.cs, RobotCrew.cs, HomeBoard.cs, HomeFrames.cs, HomeShape.cs.
import { photos, work } from "../../lib/home";
import { windowsAndLinux } from "../../lib/platforms.mjs";
import { fitting } from "../../lib/stock";
// Runtime/RobotFrame.cs (Orders), RobotCrew.cs (CanPair).
export default {
  name: "Builder robot",
  keywords: ["construction bot", "builder drone", "red light"],
  since: "0111",
  changed: "0549",
  hero: photos.builder,
  summary:
    "The builder robot with the cream arm and blade hauls steel, closes frames and lays landing pads.",
  action:
    "Draw the room. With the Builder, hold Q and choose Robot on the Yard page. Place it near an outside wall.",
  facts: [
    fitting("Charger", "With charger"),
    ["Per trip", "30", "kg"],
    ["Onboard battery", "1.2", "kWh"],
  ],
  sections: [
    {
      heading: "Send or recall",
      body: `Aim the Builder at a bare frame. Press ${windowsAndLinux ? "Alt + E" : "Option + E on Mac or Alt + E on Windows"}. The order reserves the full cost to finish it. Order more frames the same way. A lone robot takes them in turn. If a route is blocked, it tries the next frame and comes back later. Aim at the waiting frame to read the reason beside Queued, even as a guest. Repeat the command on a queued frame to reclaim its materials. Hold E alone for parts you can reach only from inside.`,
      picture: photos.house,
    },
    {
      // Runtime/CrewHomes.cs (ServerWorld.Step, FrameClear, Builders, CommitRequest).
      // Runtime/RobotCrew.cs (WiredCharger), RobotAway.cs (BankReady).
      heading: "Finish frames on a local crew server",
      keywords: ["On this server robots can only finish home frames"],
      body: "Keep the path back to the charger clear. If the robot stops before welding, have everyone step out of the frame. It tries again on its own. Keep more than 0.3 kWh in the home batteries. A green ring at the dock means the robot is charging. Pads, greenhouses and ship orders are unavailable here.",
      picture: photos.charger,
    },
    {
      heading: "Watch the ring",
      body: "Amber means working, green charging and warm white resting. If charging stops at the dock, check the home batteries or the landed ship’s power. For red, clear the route and check power and building materials. In a lava tube, builders stop short of steep walls. Keep the route along the floor. Robots keep working in storms. If a jet knocks one over, give it room to rise or press E to help.",
      picture: photos.yard,
    },
    {
      // Runtime/HomeShipOrder.cs (Work), HomeBoard.cs, RobotCrew.cs (RobotTask.Keel), RobotPlan.cs (passes), Changes.txt 0286 (elapsed time).
      heading: "Build Dray’s hull",
      body: "Once the Dray order is fully supplied, one free, charged robot takes the job. If the beacon says Clear the builder’s path, move obstacles out of its way. Allow about 19 minutes from keel to outer skin. Watch the ribs rise, then look for floors and tanks. The robot fits the skin in two passes. When the beacon reads “Hull complete”, take the cable by the port side door and wire the aft socket yourself.",
      picture: {
        src: "/dray-skin.webp",
        alt: "Dark plates cover part of Dray’s side. The ribs and cabin are still visible above the landing pad.",
      },
    },
    {
      heading: "Working in pairs",
      body: "After paving ends, press E at the charger to add a second robot and dock. Two robots can close two frames at once, even from separate chargers. With at most one finished pad, order a third frame and look for Queued. The next free robot takes it if the route is clear.",
      picture: photos.press,
    },
  ],
  drawing: work,
  related: ["charger", "pad", "room", "home", "dray"],
};
