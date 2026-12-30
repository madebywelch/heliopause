// Runtime/FaunaWickFlight.cs (Last, Calm, Trip, Load.Tube), FloraFlowers.cs (Patch),
// FaunaWickwing.cs (Nest). MeadowPair.cs enables flights from 0254.
export default {
  name: "Wickwing",
  since: "0254",
  changed: "0259",
  related: ["vesper", "vesper-plants"],
  keywords: ["Knotbloom", "pollinator", "nest"],
  summary: "The Wickwing is a dusk pollinator with gold, fan-shaped wings and a striped tail.",
  action:
    "Watch the pink Knotbloom flowers in Vesper’s meadows, then follow a Wickwing down to the base of a stem.",
  facts: [
    ["Round trip", "12", "seconds"],
    ["Minimum air temperature", "7", "°C"],
    ["Maximum wind speed", "6", "m/s"],
    ["Nectar for a full haul", "100", "mg"],
    ["Pollen for a full haul", "20", "mg"],
  ],
  hero: {
    src: "/wickwing.webp",
    alt: "A Wickwing spreads gold wings with dark ribs above a cluster of pink Knotbloom flowers.",
  },
  sections: [
    {
      heading: "Two flowers on one trip",
      body: "Stand still beside two neighbouring plants. A Wickwing visits one flower head, then the other. It carries pollen between plants, which lets Knotbloom set seed.",
      picture: {
        src: "/wick-feeding.webp",
        alt: "A Wickwing leans into the petals of the second flower with its striped tail raised.",
      },
    },
    {
      heading: "A sealed cell after sunset",
      body: "Look for two short tubes on the side of a cut stem. If the last trip before sunset brings in a full haul, the Wickwing keeps half the nectar for the night and seals one egg in a cell with food. Look for the pale round plug.",
      picture: {
        src: "/wick-nest.webp",
        alt: "A yellow plug closes the upper tube under a green leaf. The lower tube stays open.",
      },
    },
  ],
};
