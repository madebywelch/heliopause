// Runtime/HomeShape.cs, HomeBoard.cs, HomeLedger.cs, HomePower.cs.
import { flow, photos } from "../../lib/home";
import { fitting } from "../../lib/stock";
export default {
  name: "Home panel",
  keywords: ["status display", "power meter", "last the night without ship"],
  since: "0047",
  changed: "0252",
  hero: photos.board,
  summary: "The home panel shows air, power and the ship connection.",
  action: "Fit Machines 8 on a finished wall and press E to turn pages.",
  facts: [fitting("Panel", "Stock"), ["Draw", "20", "W"], ["Limit", "1", "per home"]],
  sections: [
    {
      heading: "Read a dark room",
      body: "Compare Sun, Wind and Ship with Air and Lights. Lamps cut out first when supply and stored charge fall short. If air slows too, close doors and connect the ship. The air readout counts down the seconds until your visor opens. Press E until you reach WITHOUT SHIP. Check the estimated low charge over one local day and night with the workshop idle. If you see Short in, read how long you have and what runs out first.",
      picture: photos.inside,
    },
    {
      heading: "Find your way back",
      body: "Press F on the first page to name your home. Pick its name on the map to return. With a ship connected, the third page offers repairs for building stock.",
      picture: photos.post,
    },
  ],
  drawing: flow,
  related: ["home", "air-unit", "battery", "power-post", "soil-press", "room"],
};
