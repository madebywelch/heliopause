import { animalFacts } from "../../lib/fauna";
// lib/fauna.ts names the file of the game behind each number. Shoulder: lib/shapes.ts, in the middle of the adult sizes.
// Habitat: LifeNiche.cs. Border, calf, freezing and flight: FaunaShy.cs, FaunaBuildFerndiver.cs. Food: Forage.cs.
export default {
  name: "Ferndiver",
  keywords: ["white tail", "forest animal"],
  since: "0061",
  changed: "0548",
  related: ["vesper", "vesper-plants", "riftstalker", "ledgehorn"],
  summary: "The Ferndiver is a small, shy browser that lives in pairs in the woods of Vesper.",
  action: "Walk slowly through thick Tidewillow, and stop when something brown stops too.",
  facts: animalFacts("ferndiver", "0.5"),
  hero: {
    src: "/ferndiver.webp",
    alt: "An adult Ferndiver in tall grass with its brown tail lowered.",
  },
  sections: [
    {
      heading: "A patch of its own",
      body: "A pair keeps one piece of wood, up to about 110 m from its middle to its border. Look along the tree line near Swift’s landing spot. A pair may patrol the edge of the clearing. The two walk that border one behind the other and mark the same places in the same order. At a patch of Lantern Mats or Ribbon Sedge the adults take turns looking up. Watch for a lowered head to spot one feeding. A new calf lies hidden, and both parents come to it.",
      picture: {
        src: "/ferndiver-cover.webp",
        alt: "A brown Ferndiver with short horns, half hidden behind hanging Tidewillow fronds.",
      },
    },
    {
      heading: "Still, then gone",
      body: "A Ferndiver freezes when you dig or a tree falls nearby. If Swift starts up or lands nearby, the pair dives for cover. Approach on foot and a Ferndiver stops with its head up and one forefoot raised. Watch the tail. Brown at rest, it flashes white underneath as it rises. Every few seconds it stamps and flicks its tail. Stand still for 45 seconds. If you’re still close, it lowers its foot and backs away, facing you. Rush towards it or get too close and it bolts in a zigzag. Look for cover within 50 m of where it started, even if it ran farther to get there. At a distance, follow the flash of white above the grass. When it turns to look back, listen for a single bark. Nearby crewmates can hear it too.",
      picture: {
        src: "/ferndiver-tail.webp",
        alt: "The same Ferndiver raises its tail, exposing the white underside.",
      },
    },
  ],
};
