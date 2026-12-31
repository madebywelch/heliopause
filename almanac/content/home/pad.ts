// Runtime/RobotPlan.cs, Items.cs, HomePad.cs, RobotAway.cs, HomeShape.cs, PadSurvey.cs, IslandStream.cs (gravelPaving).
import { photos, work } from "../../lib/home";
import { weight } from "../../lib/stock";
export default {
  name: "Landing pad",
  keywords: ["landing platform", "parking"],
  since: "0111",
  changed: "0427",
  hero: photos.pad,
  summary: "A landing pad gives ships and vehicles a smooth steel surface.",
  action:
    "Place a robot first, then hold Q with the Builder and choose Pad 6 x 6 m on the Yard page. Drag a square near its charger.",
  facts: [
    ["Standard pad", "6 × 6", "m"],
    ["Per plate", "1", "crate"],
    ["Pad cost", "480", "blocks"],
    weight("With one robot", ["Charger"], 480),
    // Runtime/HomePad.cs (Greenhouse.Footprint, Faces), HomeShape.cs (HomeCost.Of).
    ["Greenhouse footprint", "3 × 6", "m"],
    weight("Greenhouse alone", [
      "Deck",
      "Deck",
      "Roof",
      "Roof",
      "Window",
      "Window",
      "Window",
      "Window",
      "Window",
      "Door",
    ]),
  ],
  sections: [
    {
      // Runtime/RobotPlan.cs, RobotWay.cs, HomeLedger.cs and CrewHomes.cs.
      heading: "Blocked landing pad",
      body: "On a local crew server, robots can only finish home frames. Start a solo flight to lay a pad.\nIf the warning names the charger, another pad, equipment, a deck or a home, move the whole outline clear of it. If you see “Rock in the way”, clear the whole section or move the outline.",
      picture: photos.charger,
    },
    {
      heading: "Follow the plates",
      body: "The robot brings one crate per plate and welds the seams. The plates cover small stones. If it parks short of the last row, bring more crates. Wait for it to drive clear before landing. Hold X with the Builder to recover the crates.",
      picture: photos.weld,
    },
    {
      heading: "On uneven ground",
      body: "You can walk up tilted plates once they’re in place. For a strip two pads long, select Pad and tap T for a larger survey. Click a green section to order it. If you see Grade and pave, Shift-click and leave turning space for the blade. Hold X on the ordered section to cancel grading.",
      picture: photos.strip,
    },
    {
      // Runtime/HomeWheel.cs, HomeLedger.cs (TestFit, Remove), RobotCrew.cs (Shipyard), HomeBoard.cs.
      heading: "Order a greenhouse",
      keywords: ["Habitat", "Greenhouse frame", "Place a builder at this home"],
      body: "Reserve half a finished pad, clear of any Dray berth. With the Builder, hold Q and choose Greenhouse on the Habitat page. Release Q and click the paving. The greenhouse locks the plates beneath it in place. Keep the doorway clear for a charged robot to weld the frame. Once the windows appear, stow the Builder and press E at the door to open or close it. In solo play, Heron can lift the greenhouse and either join it to your home or return it to the same spot.",
      picture: {
        src: "/home-greenhouse.webp",
        alt: "A greenhouse occupies the left half of a steel pad. Its open door faces the short end, with two large windows along the side.",
      },
    },
    {
      // Runtime/HomeShipOrder.cs (DrayBerth), HomePad.cs, HomeBoard.cs and HomeLedger.cs.
      heading: "Make a berth for Dray",
      keywords: ["continuous deck", "one slope", "missing plate"],
      // Runtime/HomeShipOrder.cs (Start, Return), FreightBoard.cs (TurnstoneBars).
      body: "Lay three standard pads across and six end to end for a deck 18 m wide and 36 m long. Centre the Dray outline on it. At the empty beacon, E orders a Dray and F reserves 40 hard alloy bars for a Turnstone plan. You can store materials for Turnstone or cancel to get the bars back. If the beacon asks for a continuous deck, check the outer corners for missing plates and make sure every section follows the same slope.",
      picture: {
        src: "/home-dray-yard.webp",
        alt: "Two green Dray outlines stand on raised steel decks on a hillside.",
      },
    },
  ],
  drawing: work,
  related: ["charger", "robot", "swift", "heron", "home", "dray", "turnstone"],
};
