import { fitting } from "../../lib/stock";

// Runtime/HomeShape.cs (OilLimit, HomeCost.Of), Pools.cs (Density), HeldTools.cs (TankReach).
export default {
  name: "Oil tank",
  keywords: ["store oil", "refill canister", "pour oil", "draw oil"],
  since: "0256",
  changed: "0482",
  summary: "An oil tank stores 50 L of light oil at home.",
  action: "Carry oil in from a seep or pump and refill your canister before heading out.",
  facts: [
    fitting("OilTank", "Building materials"),
    ["Oil when full", "41,500", "g"],
    ["Oil per litre", "830", "g"],
    ["Reach from inlet", "1.6", "m"],
  ],
  hero: {
    src: "/oil-tank.webp",
    alt: "Oil pours into the red inlet on top of a tank. The canister still holds 10 L.",
  },
  sections: [
    {
      // Runtime/HomeCraft.cs, HomeBoard.cs (OilPrompt), HomeLedger.cs (Oil), JourneyQuests.cs (Workshop).
      heading: "Fill the tank",
      body: "Carry the steel in your pack. Press Tab or D-pad up, open Craft and make an Oil tank. Equip it from your belt and click a clear patch of floor. Hold an oil canister and aim at the red inlet. Press E to pour. The tank shows grams and the canister shows litres.\nThe first pour completes “Oil at home” for your crew, even before you make the Hand lamp. Drawing the oil back out keeps the quest complete.",
      picture: {
        src: "/drawing-0471-blocks.webp",
        alt: "Park within 60 m of home to use blocks aboard Swift or within 150 m of SITE to buy more.",
      },
    },
    {
      // Runtime/HomeBoard.cs (TransferOil, ShowOil), CanSound.cs (Draw), HomeLedger.cs, Items.cs (OilCapacity).
      heading: "Refill the canister",
      body: "Aim at the red inlet with room in your canister. Tap E when Draw appears. If Pour appears, hold E and release on Draw. Listen for a quiet gulp and check the amber gauge. The canister holds up to 20 L. Empty the tank before taking it apart.",
      picture: {
        src: "/oil-canister.webp",
        alt: "Above the white steel canister, the gauge shows 8.5 L above an amber bar.",
      },
    },
  ],
  drawing: {
    src: "/oil-transfer.svg",
    alt: "Pour moves oil from the 20 L canister into the 50 L tank. Draw brings oil back into the canister.",
    caption:
      "Two full canisters put 40 L in an empty tank. Pour a third and 10 L stay in the canister.",
  },
  related: ["getting-started", "home", "liquids", "tripod-drill", "sealing-foam"],
};
