// Runtime/HomeWheel.cs, HomeShape.cs (Kg, HomeCost.Of), HomeBoard.cs, Items.cs.
// Runtime/HomeCompost.cs (Step, Warm), HomeYard.cs, HomeField.cs (Working), Substance.cs.
import { weight } from "../../lib/stock";

export default {
  name: "Compost bin",
  keywords: ["grazer dung", "dry sedge", "dry cuttings", "damp mix", "steaming"],
  since: "0244",
  changed: "0358",
  summary: "A compost bin turns grazer dung and dry cuttings into dark crumbs on Vesper.",
  action: "With the Builder, hold Q, choose Yard 5 and place the bin on a clear patch of deck.",
  facts: [
    weight("Building blocks", ["Compost"]),
    ["Outside air", "above 0", "°C"],
    ["Stay within", "400", "m of home"],
    ["Curing time once steaming", "30", "seconds"],
    ["Largest batch", "150", "g of compost"],
  ],
  hero: {
    src: "/compost-steam.webp",
    alt: "Steam rises from an orange-rimmed slatted bin on a deck in a meadow.",
  },
  sections: [
    {
      // Runtime/FaunaDung.cs, VesselAudio.cs, FloraPasture.cs (CanCut, CanSpread, Bundle).
      heading: "Gather dung and dry cuttings",
      body: "Where grazers rest, look for dark fresh dung or pale dry heaps. Press E with empty hands and listen for a soft pull. If new heaps stop appearing, collect old ones to make room and watch for grazers resting on dry ground. If the bin says “Cut rooted Ribbon Sedge with F”, replant a tuft and wait for Rooted. With empty hands, press F at Cut dry sedge for 5 g of dry cuttings. The roots stay in place.",
      picture: {
        src: "/pasture-rest-2.webp",
        alt: "Strands of chewed sedge stick out of a dark heap of fresh dung.",
      },
    },
    {
      // Runtime/FloraRunners.cs (Ready, GatherReed), FloraPasture.cs (AimSedge, Bundle).
      heading: "Cut dry Pipereed in Hard",
      body: "The bin asks for Ribbon Sedge, but dry Pipereed works too. In the Hard season, look for straw-coloured stalks at the stream mouth. With empty hands, aim at their base and press F at Cut dry stalks for compost. Each clump gives 5 g once a year.",
      picture: {
        src: "/pipereed-hard-close.webp",
        alt: "Pale seed heads bend over the jointed stalks of dry Pipereed in shallow water.",
      },
    },
    {
      heading: "From damp mix to dark crumbs",
      body: "Press E at the bin. Put in equal weights of dung and dry cuttings. Leave room for the compost. Watch for steam and a rising percentage. If the mix stalls, check the outside temperature and make space in the bin. Take the cured compost with E. Extra ingredients wait for the next batch.",
      picture: {
        src: "/compost-cured.webp",
        alt: "The steam has cleared and the dark compost sits low between the slats.",
      },
    },
  ],
  drawing: {
    src: "/compost.svg",
    alt: "Five grams of dung and five grams of dry cuttings yield six grams of cured compost.",
    caption:
      "With compost in your pack and empty hands, aim at a rooted tuft after cutting. Press F at Spread 6 g of compost. Look for Composted. Any new shoots keep growing.",
  },
  related: ["vesper", "vesper-plants", "home", "reedhart"],
};
