// Runtime/HomeShape.cs, HomeSources.cs, HomeLedger.cs.
import { flow, photos } from "../../lib/home";
import { fitting } from "../../lib/stock";
export default {
  name: "Solar panel",
  keywords: ["solar power", "sunlight", "photovoltaic", "folding solar array"],
  since: "0047",
  changed: "0266",
  hero: photos.solar,
  summary: "A solar panel tracks the sun and turns daylight into power.",
  action: "Select Machines 3 and compare the next 12 hours at several spots before clicking.",
  facts: [
    fitting("Solar", "Single panel"),
    ["Glass included", "6", "kg"],
    ["Aluminium included", "6", "kg"],
    ["Wire included", "4", "kg"],
    ["Collector", "4.5", "m²"],
    ["Ground cable", "40", "m"],
    ["Folds flat above", "30", "m/s"],
    fitting("SolarArray", "Folding array"),
  ],
  sections: [
    {
      heading: "Keep it clear",
      body: "Use open ground near a deck or a roof in direct sun. A shadow cuts the beam on the covered part. Clouds and a low sun also reduce output.",
      picture: photos.house,
    },
    {
      // Runtime/HomeWheel.cs, HomeBoard.cs and HomeSources.cs (Leaves).
      heading: "Twenty panels on one cable",
      body: "Choose Solar array under Yard 7 and place it on open ground. It opens to supply as much power as twenty single panels in the same sunlight. Stow the Builder and press E at the array to fold it. Press E again to unfold it.",
      picture: {
        src: "/home-array-yard.webp",
        alt: "A pilot stands beside a single panel and an open array on the snow of Rime.",
      },
    },
    {
      heading: "Prepare for night",
      keywords: ["after sunset", "nighttime power"],
      body: "After sunset the panel produces nothing. Nights can last for days. Read the forecast before relying on a battery alone. Add wind or connect a ship for a longer stay.",
      picture: photos.battery,
    },
  ],
  drawing: flow,
  related: ["home", "wind-turbine", "battery", "power-post", "soil-press"],
};
