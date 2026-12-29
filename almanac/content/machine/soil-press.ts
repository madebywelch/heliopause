// Runtime/HomeShape.cs, HomePower.cs, HomeSources.cs, HomeLedger.cs.
import { flow, photos } from "../../lib/home";
import { fitting } from "../../lib/stock";
export default {
  name: "Soil press",
  keywords: ["dirt", "building blocks"],
  since: "0047",
  changed: "0179",
  hero: photos.press,
  summary: "A soil press turns the ground beneath it into building stock.",
  action: "Choose Machines 7 and set it on dry earth within cable reach of the deck.",
  facts: [
    fitting("Press", "Stock"),
    ["Maximum output", "300", "kg/h"],
    ["Full draw", "1.5", "kW"],
    ["Stock limit", "5,000", "kg"],
  ],
  sections: [
    {
      heading: "If the press is idle",
      body: "Check the sources page. The press needs surplus solar or wind power. Batteries must be at least a quarter full. A ship connection alone cannot run it.",
      picture: photos.solar,
    },
    {
      heading: "Use the pile",
      body: "The press keeps working while you are away until the yard fills. Spend the blocks on more rooms or connect the ship and press F on the panel’s third page to repair it.",
      picture: photos.board,
    },
  ],
  drawing: flow,
  related: ["home", "solar-panel", "wind-turbine", "home-panel", "room"],
};
