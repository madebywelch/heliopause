import { facts } from "../../lib/source";
// Facts: lib/source.ts names the file of the game behind each. Cold: Elements.cs, 218 seconds from well
// to fainting at -62 °C, and Outfit.cs, field suit to -10 and deep cold suit to -130 °C.
// Lakes: LifeLake.cs, lid of 15 to 20 m, 300 to 1,000 m long. Sea ice: PackIce.cs. Sky: 2 asin(2,600/16,000).
export default {
  name: "Rime",
  kind: "World",
  since: "0008",
  changed: "0166",
  related: ["system", "lumen", "vesper", "ochre", "swift"],
  summary: "Rime is the frozen moon of Lumen, the smallest world with air.",
  action: "Put on the deep cold suit, then follow the frosted cracks in the snow to a buried lake.",
  facts: facts("rime"),
  hero: {
    src: "/rime-dusk.webp",
    alt: "Lumen hangs huge above the blue snow of Rime at dusk, between orange clouds.",
  },
  sections: [
    {
      heading: "The cold wins slowly",
      body: "At night a field suit lasts under four minutes at the equator before you pass out. The deep cold suit is made for −130 °C and holds everywhere on Rime. It is heavy, but gravity is so low that you still jump high.",
      picture: {
        src: "/rime-day.webp",
        alt: "Smooth snowfields on Rime by day, with Lumen above the hills.",
      },
    },
    {
      heading: "Ice over water",
      body: "The sea is covered in pack ice. It does not carry you, and a landing ship breaks through. Inland, lakes up to 1 km long lie under 15 to 20 m of ice. Openings at both ends give them away.",
      picture: {
        src: "/rime-lake.webp",
        alt: "A dark crack runs through the snow of Rime to an opening ringed with frost.",
      },
    },
  ],
};
