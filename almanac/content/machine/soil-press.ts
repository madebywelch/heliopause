// Runtime/Substance.cs (Print.Table), Crafting.cs (Begin, Take), HomeCraft.cs (Destination).
// Runtime/HomeShape.cs, HomePower.cs, HomeSources.cs, HomeLedger.cs.
import { flow, photos } from "../../lib/home";
import { fitting } from "../../lib/stock";
// Runtime/FreightBoard.cs (Review purchase).
export default {
  name: "Soil press",
  keywords: ["dirt", "building blocks", "stock", "soil compressor", "SITE"],
  since: "0047",
  changed: "0471",
  hero: photos.press,
  summary: "A soil press uses spare solar or wind power to turn soil into building blocks.",
  action:
    "Print a Soil press aboard Swift. Choose Take, equip it from your belt and place it on dry earth within cable reach of the deck.",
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
      heading: "Read the power cost",
      body: "The press uses up to 1.5 kW of spare solar or wind power. With less to spare, it makes blocks more slowly.",
      picture: photos.wind,
    },
    {
      heading: "If the press is idle",
      body: "Check the sources page on the home panel. If you have batteries, the bank must be at least a quarter full. Neither stored charge nor ship power can run the press.",
      picture: photos.solar,
    },
    {
      heading: "Use the pile",
      body: "The press keeps working while you are away until the yard fills. Spend the blocks on more rooms or connect the ship and press E on Mend the ship on the panel’s Ship page to repair it.",
      picture: photos.board,
    },
  ],
  drawing: flow,
  related: ["home", "solar-panel", "wind-turbine", "home-panel", "room"],
};
