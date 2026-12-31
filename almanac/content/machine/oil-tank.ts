import { fitting } from "../../lib/stock";

// Runtime/HomeShape.cs (OilLimit, HomeCost.Of), Pools.cs (Density), HeldTools.cs (TankReach).
export default {
  name: "Oil tank",
  keywords: ["store oil", "refill canister", "pour oil", "draw oil"],
  since: "0256",
  changed: "0471",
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
      // Runtime/HomeWheel.cs, HomeBoard.cs (OilPrompt), HomeLedger.cs (Oil), JourneyQuests.cs (Workshop).
      heading: "Fill the tank",
      body: "With the Builder, hold Q and choose Oil tank on the Yard page. Release Q and click a clear patch of floor. Hold an oil canister and aim at the red inlet. Press E to pour. The tank shows grams and the canister shows litres.\nThe first pour completes “Oil at home” for your crew, even before you make the Hand lamp. Drawing the oil back out keeps the quest complete.",
      picture: {
        src: "/tool-builder.webp",
        alt: "The Builder shows how many blocks are left as a pilot lines up a wall.",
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
