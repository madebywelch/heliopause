// Runtime/FaunaWickFlight.cs (Last, Calm, Fly, Trip, Load.Tube), FloraFlowers.cs (Patch),
// FaunaWickwing.cs (Nest). MeadowPair.cs enables flights from 0254.
export default {
  name: "Wickwing",
  since: "0254",
  changed: "0396",
  related: ["creative", "vesper", "vesper-plants"],
  keywords: ["Knotbloom", "pollinator", "nest"],
  summary: "The Wickwing is a dusk pollinator with gold, fan-shaped wings and a striped tail.",
  action:
    "Watch the pink Knotbloom flowers in Vesper’s meadows, then follow a Wickwing down to the base of a stem.",
  facts: [
    ["Round trip", "12", "seconds"],
    ["Minimum air temperature", "7", "°C"],
    ["Maximum wind speed", "6", "m/s"],
    ["Visits per Knotbloom", "1", "per day"],
    ["Nectar for a full haul", "100", "mg"],
    ["Pollen for a full haul", "20", "mg"],
  ],
  hero: {
    src: "/wickwing.webp",
    alt: "A Wickwing spreads gold wings with dark ribs above a cluster of pink Knotbloom flowers.",
  },
  // Creative placement in Runtime/FaunaWickFlight.cs (WickSite).
  sections: [
    {
      heading: "Two flowers on one trip",
      body: "In Creative, aim at a patch of Knotbloom to place a Wickwing. Wait for a warm, calm dusk. Stand still beside two neighbouring plants. A Wickwing needs two untouched Knotblooms. Each visit takes all the nectar from one plant until dawn. Pollen from the first plant lets the second set seed.",
      picture: {
        src: "/wick-feeding.webp",
        alt: "A Wickwing leans into the petals of the second flower with its striped tail raised.",
      },
    },
    {
      heading: "A sealed cell after sunset",
      body: "Look for two short tubes on the side of a cut stem. With a full haul at sunset, the Wickwing keeps half the nectar for the night and seals one egg in a cell with food. Look for the pale round plug.",
      picture: {
        src: "/wick-nest.webp",
        alt: "A yellow plug closes the upper tube under a green leaf. The lower tube stays open.",
      },
    },
  ],
  drawing: {
    src: "/wick-haul.svg",
    alt: "Two Knotblooms each give 50 mg of nectar and 10 mg of pollen for one full haul.",
    caption:
      "Watch for a three-second pause on each flower. The Wickwing brings both loads back to the same tube.",
  },
};
