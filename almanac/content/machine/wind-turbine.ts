// Runtime/Substance.cs (Print.Table), Crafting.cs (Begin, Take), HomeCraft.cs (Destination).
// Runtime/HomeShape.cs, HomeSources.cs, HomeShape.cs.
import { flow, photos } from "../../lib/home";
import { fitting } from "../../lib/stock";
export default {
  name: "Wind turbine",
  keywords: ["windmill", "wind power"],
  since: "0047",
  // Runtime/HomeBuild.cs (Forecast), HomeSources.cs (DayOf).
  changed: "0536",
  hero: photos.wind,
  summary: "A wind turbine can power your home through the night.",
  action:
    "Print a Wind turbine aboard Swift. Choose Take and equip it from your belt. Pick open ground with room between towers.",
  facts: [
    fitting("Turbine", "Materials"),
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
      body: "Move the preview and compare the kW average over one local day. Thin air gives less power at the same wind speed. Nearby rotors take wind from each other.",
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
