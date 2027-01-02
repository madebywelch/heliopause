// Runtime/Substance.cs (Print.Table), Crafting.cs (Begin, Take), HomeCraft.cs (Destination).
// Runtime/HomeShape.cs, HomeBoard.cs, HomeLedger.cs, HomePower.cs, HomeForecast.cs.
import { flow, photos } from "../../lib/home";
import { fitting } from "../../lib/stock";
export default {
  name: "Home panel",
  keywords: ["status display", "power meter", "last the night without ship"],
  since: "0047",
  changed: "0550",
  hero: photos.panel,
  summary: "The home panel shows air, power and the ship connection.",
  action:
    "Print a Home panel aboard Swift. Choose Take, equip it from your belt and fit it to a finished wall. Aim at a tab or Next. When it lights up, press E or Square.",
  facts: [fitting("Panel", "Materials"), ["Draw", "20", "W"], ["Limit", "1", "per home"]],
  sections: [
    {
      heading: "Power and Furnace",
      body: "Look for the lit tab and watch the power bars change as machines start. Every tab shows the charge percentage with a battery or cell connected. With only a shelter reserve, read the energy left in kWh. On Power, compare “Total demand” for the whole home with “Furnace supplied” and “Other loads supplied”. Guests see these readings too. If a batch is slow, open Furnace. Check the batch, its share of full power and how much goes to other machines, air, heat and lights.",
      picture: photos.furnace,
    },
    {
      heading: "Sources and Forecast",
      body: "On Sources, check solar and wind output. If there’s room below the generators, the Press row shows power draw and either production in kg/h or why the press stopped. Before unplugging the ship, check Forecast. It estimates the lowest battery charge over one local day and night without the ship, with the workshop idle. “Short in” tells you when trouble starts and what runs out first.",
      picture: photos.solar,
    },
    {
      heading: "Ship and repairs",
      body: "Connect your ship at the power post. Open Ship to check the cable, battery, reactor and hull. If the hull is damaged, aim at Mend the ship. Press E or Square to spend the number of blocks shown.",
      picture: photos.post,
    },
    {
      heading: "Name your home",
      body: "Aim at Name and press E or Square. Type a name and press Enter to save it. Pick that name on the map to return.",
      picture: photos.house,
    },
  ],
  drawing: flow,
  related: ["home", "air-unit", "battery", "power-post", "furnace", "soil-press", "room"],
};
