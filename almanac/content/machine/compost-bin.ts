// Runtime/HomeCraft.cs (HomeRecipe.Choices, Destination), HomeBuild.cs.
// Runtime/HomeShape.cs (Kg, HomeCost.Of), HomeBoard.cs, Items.cs.
// Runtime/HomeCompost.cs (Step, Warm), HomeYard.cs, HomeField.cs (Working), Substance.cs.
import { blocks } from "../../lib/stock";

export default {
  name: "Compost bin",
  keywords: ["grazer dung", "dry sedge", "dry cuttings", "damp mix", "steaming"],
  since: "0244",
  changed: "0482",
  summary:
    "A compost bin turns dung and either dry cuttings or Cellarbread into compost on Vesper.",
  action:
    "Open Craft in your pack and make a Compost bin. Equip it from your belt and click a clear patch of deck.",
  facts: [
    blocks("Compost"),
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
      body: "Where grazers rest, look for dark fresh dung or pale dry heaps. Pellets from a kept pair of Thimblebacks count as dung too. Press E with empty hands and listen for a soft pull. If new heaps stop appearing, collect old ones to make room and watch for grazers resting on dry ground. If the bin says “Cut rooted Ribbon Sedge”, replant a tuft and wait for Rooted. With empty hands, tap E at Cut dry sedge for 5 g of dry cuttings. The roots stay in place.",
      picture: {
        src: "/pasture-rest-2.webp",
        alt: "Strands of chewed sedge stick out of a dark heap of fresh dung.",
      },
    },
    {
      // Runtime/KeeperWake.cs (AttendPair), KeeperSleep.cs (Feed), FaunaDung.cs (TakePat), HomeCompost.cs (Available).
      heading: "Use Thimbleback pellets as dung",
      body: "Keep a pair awake on a good bank. For every 2 hours you spend outside within 16 m as their keeper, they leave one pile. With empty hands, press E over fresh or dry pellets in front of the pair. One pile supplies 5 g of dung, enough to mix with 5 g of dry cuttings or five portions of Cellarbread.",
      picture: {
        src: "/0369-pellets.webp",
        alt: "Thimblebacks among the sedge. The diagram shows a 5 g pile of pellets 45 cm ahead of the pair.",
      },
    },
    {
      // Runtime/FloraRunners.cs (Ready, GatherReed), FloraPasture.cs (AimSedge, Bundle).
      heading: "Cut dry Pipereed in Hard",
      body: "The bin asks for Ribbon Sedge, but dry Pipereed works too. In the Hard season, look for straw-coloured stalks at the stream mouth. With empty hands, aim at their base and tap E at Cut dry stalks for compost. Each clump gives 5 g once a year.",
      picture: {
        src: "/pipereed-hard-close.webp",
        alt: "Pale seed heads bend over the jointed stalks of dry Pipereed in shallow water.",
      },
    },
    {
      // Runtime/HomeCompost.cs (Portions, Litter, Status), KeeperTransport.cs (Tend).
      heading: "Use Cellarbread when cuttings run short",
      body: "Collect one portion per hour from fed Cellarers at home. Put the portions in the bin as you go. With fewer than five and no cuttings, the bin tells you how many more it needs.",
      picture: {
        src: "/0356-bread.webp",
        alt: "A pale portion of Cellarbread rests on the sand beside a red-legged Cellarer.",
      },
    },
    {
      heading: "From damp mix to dark crumbs",
      body: "Press E at the bin. For every 5 g of dung, add 5 g of dry cuttings or five portions of Cellarbread. The bin uses cuttings first. Leave room for the compost. Watch for steam and a rising percentage. If the mix stalls, check the outside temperature and make space in the bin. Take the cured compost with E. Extra ingredients wait for the next batch.",
      picture: {
        src: "/compost-cured.webp",
        alt: "The steam has cleared and the dark compost sits low between the slats.",
      },
    },
  ],
  drawing: {
    src: "/compost.svg",
    alt: "Five grams of dung plus either five grams of dry cuttings or five portions of Cellarbread yield six grams of cured compost.",
    caption:
      "With compost in your pack and empty hands, aim at a rooted tuft after cutting. Tap E at Spread 6 g of compost. Look for Composted. Any new shoots keep growing.",
  },
  related: ["cellarer", "vesper", "vesper-plants", "home", "reedhart", "thimbleback"],
};
