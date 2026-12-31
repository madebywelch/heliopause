// Runtime/HomeShape.cs, HomePower.cs, HomeSources.cs, HomeLedger.cs.
import { flow, photos } from "../../lib/home";
import { fitting } from "../../lib/stock";
// Runtime/FreightBoard.cs (Review purchase).
export default {
  name: "Soil press",
  keywords: ["dirt", "building blocks", "stock", "soil compressor", "SITE"],
  since: "0047",
  changed: "0382",
  hero: photos.press,
  summary: "A soil press turns the ground beneath it into building blocks.",
  action:
    "With the Builder in hand, hold Q and choose Soil press on the Machines page. Set it on dry earth within cable reach of the deck.",
  facts: [
    fitting("Press", "Materials"),
    ["Maximum output", "300", "blocks/h"],
    ["Full draw", "1.5", "kW"],
    ["Storage limit", "5,000", "blocks"],
  ],
  sections: [
    {
      heading: "Get the first blocks",
      body: "Buy building crates at SITE, your first landing spot. If you’ve moved, land on dry ground within 150 m of SITE. At the helm, press M, choose Ship, then Review purchase. Check the blocks and credits under After purchase, then choose Confirm purchase. You get 300 blocks for 360 credits. Set aside 100 blocks for the press and 24 for a solar panel. You’ll also need 15 steel, 9 wire, 6 glass and 6 aluminium for the pair.",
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
