// Runtime/HomeShape.cs, HomePower.cs, HomeSources.cs, HomeLedger.cs.
import { flow, photos } from "../../lib/home";
import { fitting } from "../../lib/stock";
export default {
  name: "Soil press",
  keywords: ["dirt", "building blocks", "stock", "soil compressor", "SITE"],
  since: "0047",
  changed: "0179",
  hero: photos.press,
  summary: "A soil press turns the ground beneath it into building stock.",
  action:
    "Short of blocks? Buy building crates at SITE first. Then choose Machines 7 and set the press on dry earth within cable reach of the deck.",
  facts: [
    fitting("Press", "Stock"),
    ["Maximum output", "300", "kg/h"],
    ["Full draw", "1.5", "kW"],
    ["Stock limit", "5,000", "kg"],
  ],
  sections: [
    {
      heading: "Get the first blocks",
      body: "Stock is building blocks, 1 kg each. Your ship starts at SITE. If you’ve moved, land on dry ground within 150 m of SITE. At the helm, press M, choose Ship, select +10 crates and confirm. You get 300 kg for 360 credits. Set aside 100 blocks for the press and 24 for a solar panel. You’ll also need 15 steel, 9 wire, 6 glass and 6 aluminium for the pair.",
      picture: photos.yard,
    },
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
