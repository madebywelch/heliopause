// Runtime/Substance.cs (Print.Table), Crafting.cs (Begin, Take), HomeCraft.cs (Destination).
// Runtime/HomeShape.cs, HomePower.cs, HomeBoard.cs (ReadCharge), CrewHomes.cs, HomePower.cs (EncodeCharge).
import { flow, photos } from "../../lib/home";
import { fitting } from "../../lib/stock";
export default {
  name: "Battery",
  keywords: ["energy storage", "backup power"],
  since: "0047",
  changed: "0525",
  hero: photos.battery,
  summary: "A battery stores spare power for calm weather, storms and darkness.",
  action:
    "Print a Battery aboard Swift. Choose Take, equip it from your belt and place it on a finished deck. Read the percentage and stored kWh on the front of each battery.",
  facts: [
    fitting("Battery", "Materials"),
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
      body: "Add up the kWh on all the batteries. In a crew, guests can read each battery’s charge just as the host can. A blank display means the battery is empty and the home has no power. Divide the total by the shortfall in kW. A full battery covering a steady 0.6 kW shortfall lasts 20 hours. Refilling suits and running machinery shorten that time.",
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
