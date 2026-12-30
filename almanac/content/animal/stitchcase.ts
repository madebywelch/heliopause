// Runtime/FaunaStitchcase.cs (StitchcaseBed, Crawl, DrawStitchcases), FloraPipereed.cs.
// Runtime/StitchcaseEmergence.cs (ClearTime, Pace, Fills, Dries).
export default {
  name: "Stitchcase",
  since: "0271",
  changed: "0271",
  related: ["vesper", "vesper-plants"],
  keywords: ["Pipereed", "split cases", "stream mouth", "larva"],
  summary:
    "The Stitchcase is a Vesper insect that carries a pointed case of stitched reed underwater.",
  action: "At sunset, watch the stems of Pipereed for a blue adult climbing out of a split case.",
  facts: [
    // Runtime/FaunaBuildStitchcase.cs (larva and case).
    ["Length with case", "about 7", "cm"],
    ["Last adults clear their cases", "within 60", "s of sunset"],
    ["Climbing speed", "1", "cm/s"],
    ["Wings fill", "50", "s"],
    ["Wings dry", "110", "s"],
  ],
  hero: {
    src: "/stitchcase.webp",
    alt: "A blue Stitchcase with long feelers grips a green stem just above its torn case.",
  },
  sections: [
    {
      heading: "A case that grows",
      body: "Look among the submerged roots at the mouth of the stream. Larvae feed on broken Pipereed and stitch strips of reed to the wide end of the case. If one pulls inside, step back to see it crawl again.",
      picture: {
        src: "/stitchcase-larva.webp",
        alt: "A larva reaches out of the wide end of a tapered case stitched together with pale threads.",
      },
    },
    {
      heading: "Above the waterline",
      body: "Follow the stem up from the empty case. The adult rests above the water while its wings fill and dry. It drops backwards off the stem, then turns and flies up. The split cases stay on the stems until the next hatch.",
      picture: {
        src: "/stitchcase-wings.webp",
        alt: "Long, brown-banded wings cover the adult’s back above the surface of the stream.",
      },
    },
  ],
  drawing: {
    src: "/stitchcase-climb.svg",
    alt: "The larva feeds at the roots. At dusk the adult leaves its case underwater and climbs into the air.",
    caption: "Look below the waterline for the split case and above it for drying wings.",
  },
};
