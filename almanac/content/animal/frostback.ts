import { animalFacts } from "../../lib/fauna";
// lib/fauna.ts names the file of the game behind each number. Shoulder: lib/shapes.ts, in the middle of the adult sizes.
// Habitat: LifeNiche.cs, LifeSurvey.cs. Food: Forage.cs. Ring: FaunaRites.cs, Close. Clash: FaunaTemper.cs, FaunaRules.
export default {
  name: "Frostback",
  keywords: ["woolly", "curved horns"],
  since: "0008",
  changed: "0110",
  related: ["vesper", "vesper-plants", "riftstalker", "reedhart"],
  summary:
    "The Frostback is a heavy, long-haired grazer with curved horns that lives on the coldest meadows of Vesper.",
  action:
    "Fly towards the poles or up into the cold, and look for dark shapes where the last grass sticks out of the snow.",
  facts: animalFacts("frostback", "1.3"),
  hero: {
    src: "/frostback.webp",
    alt: "A Frostback with brown hair down to its feet stands in the snow, more of the herd behind it.",
  },
  sections: [
    {
      heading: "The last grass",
      body: "Frostbacks stay on open, gentle ground just short of where the soil is frozen for good. They look for Lantern Mats first and take Ribbon Sedge where there are none. They drink only if open water happens to be near.",
      picture: {
        src: "/frostback-herd.webp",
        alt: "Eight Frostbacks are spread over a snowfield with a few tufts of grass.",
      },
    },
    {
      heading: "They stand their ground",
      body: "With four adults close together, a herd that is frightened doesn’t run. It closes into a ring, horns out and calves inside, and a Riftstalker gives up on it. Walk right up to the ring and the herd leaves. In the rut, two males run at each other and clash.",
      picture: {
        src: "/frostback-face.webp",
        alt: "A Frostback’s pale muzzle and thick horn, which curves down past the cheek.",
      },
    },
  ],
};
