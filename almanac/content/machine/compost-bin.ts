// Runtime/HomeWheel.cs, HomeShape.cs (Kg, HomeCost.Of), HomeBoard.cs, Items.cs.
// Runtime/HomeCompost.cs (Step, Warm), HomeYard.cs, HomeField.cs (Working), Substance.cs.
import { weight } from "../../lib/stock";

export default {
  name: "Compost bin",
  keywords: ["grazer dung", "dry sedge", "cuttings", "damp mix", "steaming"],
  since: "0244",
  changed: "0257",
  summary: "A compost bin turns grazer dung and dry Ribbon Sedge into dark crumbs on Vesper.",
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
      heading: "Gather a matching pair",
      body: "Look for dark fresh dung or pale dry heaps where grazers rest. With empty hands, press E. Listen for a soft pulling sound as your glove lifts the dung. Replant a tuft of Ribbon Sedge and let it take root. Aim at it with empty hands. When Cut dry sedge appears, press F for 5 g. The roots stay in the ground.",
      picture: {
        src: "/pasture-rest-2.webp",
        alt: "Strands of chewed sedge stick out of a dark heap of fresh dung.",
      },
    },
    {
      heading: "From damp mix to dark crumbs",
      body: "Press E at the bin. Put in equal weights of dung and dry sedge. Leave room for the compost. Watch for steam and a rising percentage. If the mix stalls, check the outside temperature and make space in the bin. Take the cured compost with E. Extra ingredients wait for the next batch.",
      picture: {
        src: "/compost-cured.webp",
        alt: "The steam has cleared and the dark compost sits low between the slats.",
      },
    },
  ],
  drawing: {
    src: "/compost.svg",
    alt: "Five grams of dung and five grams of dry sedge yield six grams of cured compost.",
    caption:
      "With compost in your pack and empty hands, aim at a rooted tuft after cutting. Press F at Spread 6 g of compost. Look for Composted. Any new shoots keep growing.",
  },
  related: ["vesper", "vesper-plants", "home", "reedhart"],
};
