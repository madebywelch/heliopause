// HomeWheel.cs, HomeShape.cs (HomeCost), HomeSources.cs, HomePower.cs (PanelKW), Maker.cs (Deliver, Pass, Benches.StartOrders).
// Crafting.cs (PromptAt, Begin, Take), MakerDisplay.cs, HomeLedger.cs (Print), Substance.cs (Print.Table: 3 s a bar).
// Runtime/HomeShape.cs, Maker.cs, MakerFurnace.cs, HomeBoard.cs, HomePower.cs.
import { photos } from "../../lib/home";
import { blocks } from "../../lib/stock";
export default {
  name: "Furnace",
  keywords: ["smelter", "smelting", "large printer", "print suits"],
  since: "0098",
  changed: "0394",
  hero: photos.furnace,
  summary: "A furnace melts ore into bars for printing.",
  action:
    "With the Builder in hand, hold Q and choose Furnace on the Living page. Release Q and click a finished floor clear of the door.",
  facts: [
    blocks("Furnace"),
    ["Maximum draw", "20", "kW"],
    ["Battery reserve", "25", "%"],
    ["Delivery per furnace", "1", "bar every 2 s"],
    ["Printer feed", "20", "W"],
    ["Field suit at full power", "42", "s"],
    ["Deep cold suit at full power", "93", "s"],
  ],
  sections: [
    {
      // Runtime/HomeWheel.cs (WheelAdvice, NeedsPost), HomeShape.cs (HomeCost), HomeFire.cs (Fire), MakerDisplay.cs.
      heading: "From ore to bars",
      body: "Hold Q and point at the furnace. If your shelter needs ship power, read the advice below the ring. Allow another 60 blocks for a power post under Machines. Once built, empty your hands and press E at the round window. The window glows as the ore melts.",
      picture: photos.hearth,
    },
    {
      // Runtime/Inventory.cs and MakerDisplay.cs.
      heading: "Read the furnace beside your pack",
      body: "Put ore in the top slots under “Ore in”. Check the strip between the rows. While a batch runs, it shows the bar, percentage, seconds left and power supplied out of 20 kW. If it asks for graphite schist, add it above. If it needs power, check the cable at the power post. At “Make room for bars below”, take bars from “Bars out”.",
      picture: {
        src: "/0394-batch.webp",
        alt: "The furnace is making glass at 20 of 20 kW. The batch is 19% complete with nine seconds left.",
      },
    },
    {
      heading: "Send bars to a large printer",
      body: "With the Builder, hold Q and choose Large printer on the Yard page. Place it on a finished floor in the same home. It takes 70 blocks, 5 steel, 2 glass and 3 wire. With power on, watch the weight rise beside F. Press F to open its storage.",
      picture: photos.printer,
    },
    {
      heading: "Print a suit",
      keywords: ["field suit", "deep cold suit"],
      body: "Press E at the large printer and choose a field suit or a deep cold suit. Choose Print to use bars from the printer, your pack and a nearby ship. Short of bars? Choose Order from furnace. The printer lists the bars it needs and starts once they’re all inside. Leave two pack slots free and press E at the printer to collect the finished suit.",
      picture: photos.suit,
    },
    {
      // Runtime/MakerDisplay.cs (DrawPrinter, DrawPrint), HandsMenu.cs (On, Offer).
      heading: "From Print to Take",
      keywords: ["controller", "ship printer"],
      body: "At the ship printer or the large printer, select Print on your controller. Leave the selection on the progress bar. When the job ends, Take is already selected. Press again to collect the item. If you moved the selection elsewhere, return to Take first.",
      picture: {
        src: "/0346-print.webp",
        alt: "The highlighted Print button below the cargo strap recipe on the ship printer.",
      },
    },
    {
      // Runtime/CrewHomes.cs (ServerWorld.Run), HomePower.cs (Keep, Heat).
      // Runtime/HomeFire.cs (PowerTip), JourneyNext.cs (Hunger, ClearHunger).
      heading: "If the printer or furnace stalls",
      body: "Even on a local crew server, air and lights take priority. A shelter’s door cell can keep the lamp on while the printer sits idle. The printer and furnace use spare power and leave the last 25% of battery charge alone. Add solar panels in daylight or plug the power post cable into your ship. Set the post to charge your home. If the bar still says “needs power”, check the ship’s power. If power returns or work stops, you won’t get a late “Almost no power” reminder.",
      picture: photos.post,
    },
  ],
  drawing: {
    src: "/furnace-feed.svg",
    alt: "Ore goes into the furnace. With no orders waiting, the 2 kg printer gets the bar before the 8 kg printer.",
    caption:
      "Printers with an order waiting for that bar get priority. Otherwise the bar goes to a printer without a pending order. In either group, the lightest load wins. Printers skip deliveries while printing or when out of room.",
  },
  related: ["shelter", "ores", "home", "power-post", "battery", "room"],
};
