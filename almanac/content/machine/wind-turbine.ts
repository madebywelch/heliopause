// Runtime/HomeShape.cs, HomeSources.cs, HomeShape.cs.
import { flow, photos } from "../../lib/home";
import { kg } from "../../lib/stock";
export default {
  name: "Wind turbine",
  since: "0047",
  changed: "0173",
  hero: photos.wind,
  summary: "A wind turbine can power your home through the night.",
  action: "Choose Machines 4 on open ground and leave room between towers.",
  facts: [
    ["Total stock", String(kg("Turbine")), "kg"],
    ["Steel included", "12", "kg"],
    ["Wire included", "4", "kg"],
    ["Starts at", "3", "m/s"],
    ["Maximum", "1.5", "kW"],
    ["Spacing", "15", "m"],
    ["Ground cable", "40", "m"],
  ],
  sections: [
    {
      heading: "Compare sites",
      body: "Watch the 12-hour average as you move the preview. Thin air gives less power at the same wind speed. Nearby rotors take wind from each other.",
      picture: photos.house,
    },
    {
      heading: "When the blades stop",
      body: "Above 25 m/s the brake locks. It releases below 20 m/s. A stopped rotor in a gale will restart by itself. Use stored charge or the ship until then.",
      picture: photos.board,
    },
  ],
  drawing: flow,
  related: ["home", "solar-panel", "battery", "power-post"],
};
