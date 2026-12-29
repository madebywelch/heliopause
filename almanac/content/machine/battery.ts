// Runtime/HomeShape.cs, HomePower.cs.
import { flow, photos } from "../../lib/home";
import { kg } from "../../lib/stock";
export default {
  name: "Battery",
  since: "0047",
  changed: "0173",
  hero: photos.battery,
  summary: "A battery stores spare power for calm weather, storms and darkness.",
  action: "Set Machines 2 on a finished deck and check for charging at the home panel.",
  facts: [
    ["Total stock", String(kg("Battery")), "kg"],
    ["Steel included", "4", "kg"],
    ["Wire included", "4", "kg"],
    ["Cells included", "12", "kg"],
    ["Capacity", "12", "kWh"],
    ["Charge efficiency", "96", "%"],
    ["Maximum discharge", "60", "kW"],
  ],
  sections: [
    {
      heading: "Budget the night",
      body: "Divide stored kWh by the shortfall in kW. A full battery covering a steady 0.6 kW shortfall lasts 20 hours. Refilling suits and running machinery shorten that time.",
      picture: photos.board,
    },
    {
      heading: "What stops first",
      body: "The furnace and ship cannot draw the bank below a quarter. Air and lamps can. When the bank runs out, docked cells take over before the shelter reserve.",
      picture: photos.dock,
    },
  ],
  drawing: flow,
  related: ["home", "cell-dock", "solar-panel", "wind-turbine", "air-unit", "furnace", "charger"],
};
