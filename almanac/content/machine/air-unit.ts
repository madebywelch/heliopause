// Runtime/Substance.cs (Print.Table), Crafting.cs (Begin, Take), HomeCraft.cs (Destination).
// Runtime/HomeShape.cs, HomeAir.cs, HomePower.cs, Elements.cs, OutsideAir.cs.
import { flow, photos } from "../../lib/home";
import { fitting } from "../../lib/stock";
// Runtime/HomeAir.cs, HomeSources.cs.
export default {
  name: "Air unit",
  keywords: ["oxygen generator", "pressurize", "life support"],
  since: "0047",
  changed: "0201",
  hero: photos.inside,
  summary: "An air unit fills a sealed room and replenishes your suit.",
  action:
    "Print an Air unit aboard Swift. Choose Take, equip it from your belt and place it on a finished floor indoors.",
  facts: [
    fitting("AirUnit", "Materials"),
    ["Filling", "0.8", "kW"],
    ["Target pressure", "101.3", "kPa"],
    ["One empty cell to breathable", "≈19", "s"],
    ["Full power, sealed room", "20", "°C"],
  ],
  sections: [
    {
      heading: "Shut the door",
      body: "Open frames let rain and wind through. Close every panel and shut the outside door. Watch for your visor to lift. A larger room takes longer to fill with one unit.",
      picture: photos.shelter,
    },
    {
      heading: "If the room gets cold",
      body: "Check the home panel. An open outer door lets air escape even if the power is off and you’re away. During a power cut a sealed room keeps its air but slowly cools in the cold. The unit draws extra power to warm it again. If you hear a hiss, check the walls for a tear.",
      picture: photos.board,
    },
  ],
  drawing: flow,
  related: ["home", "room", "home-panel", "battery", "shelter", "sealing-foam"],
};
