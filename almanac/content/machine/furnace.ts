// Runtime/HomeShape.cs, Maker.cs, MakerFurnace.cs, HomeBoard.cs, HomePower.cs.
import { flow, photos } from "../../lib/home";
import { kg } from "../../lib/stock";
export default {
  name: "Furnace",
  since: "0098",
  changed: "0098",
  hero: photos.furnace,
  summary: "A furnace melts ore into bars for printing.",
  action: "Choose Living 7 and stand it on a finished floor clear of the door.",
  facts: [
    ["Stock", String(kg("Furnace")), "kg"],
    ["Maximum draw", "20", "kW"],
    ["Battery reserve", "25", "%"],
  ],
  sections: [
    {
      heading: "From ore to bars",
      body: "Empty your hands and press E at the round window. Put ore in the upper rows and collect bars from the lower rows. The window glows as the ore melts. With several ores loaded, the furnace switches between them in batches.",
      picture: photos.hearth,
    },
    {
      heading: "If melting slows",
      body: "Air and lights take priority. The furnace slows with less power and leaves the last quarter of the batteries alone. Connect a ship at the power post for a faster melt.",
      picture: photos.post,
    },
  ],
  drawing: flow,
  related: ["home", "power-post", "battery", "room"],
};
