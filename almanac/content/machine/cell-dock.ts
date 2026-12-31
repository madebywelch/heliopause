// Runtime/HomeShape.cs, HomePower.cs, HomeLedger.cs, FuelCell.cs.
import { flow, photos } from "../../lib/home";
import { fitting } from "../../lib/stock";
export default {
  name: "Cell dock",
  keywords: ["fuel cell socket"],
  since: "0047",
  changed: "0179",
  hero: photos.dock,
  summary: "A cell dock lets removable fuel cells share power with a home.",
  action:
    "With the Builder in hand, hold Q and choose Cell dock on the Machines page. Place it on a deck and press E to fit or release a cell.",
  facts: [
    fitting("Dock", "Materials"),
    ["Steel included", "4", "kg"],
    ["Wire included", "2", "kg"],
    ["Sockets", "2", "cells"],
    ["Each full cell", "4.8", "kWh"],
  ],
  sections: [
    {
      heading: "Keep a spare",
      body: "Fit charged trike cells before nightfall. The home draws from its batteries first. Surplus power flows back into the cells after the bank has charged.",
      picture: photos.battery,
    },
    {
      heading: "Move the dock",
      body: "Remove both cells with E before dismantling the dock. For a single spare in a folding shelter, use the socket in its door.",
      picture: photos.shelter,
    },
  ],
  drawing: flow,
  related: ["home", "battery", "shelter", "power-post"],
};
