import { animalFacts } from "../../lib/fauna";
// lib/fauna.ts names the file of the game behind each number. Shoulder: lib/shapes.ts, in the middle of the adult sizes.
// Habitat: LifeNiche.cs, LifeSurvey.cs. Salt: LifeScript.cs, Place. Flight: FaunaClimb.cs. Food: Forage.cs.
export default {
  name: "Ledgehorn",
  keywords: ["mountain goat", "climber"],
  since: "0061",
  changed: "0110",
  related: ["vesper", "vesper-plants", "riftstalker", "frostback"],
  summary:
    "The Ledgehorn is a climbing grazer with long, ringed horns that lives on the steep mountainsides of Vesper.",
  action: "Land below a cliff, stay low, and search the slope for white rumps.",
  facts: animalFacts("ledgehorn", "0.9"),
  hero: {
    src: "/ledgehorn.webp",
    alt: "A Ledgehorn with ringed horns that sweep back, a pale stripe through its face and a white rump.",
  },
  sections: [
    {
      heading: "Too steep for you",
      body: "A herd lives on slopes of 25 to 55 degrees, close to a real cliff. It feeds on Lantern Mats and Ribbon Sedge, lies down on a ledge and keeps watch from above. Every other round it stops to lick salt from bare rock.",
      picture: {
        src: "/ledgehorn-slope.webp",
        alt: "Ledgehorns stand along a bare slope that rises steeply into a blue sky.",
      },
    },
    {
      heading: "Always up",
      body: "A frightened Ledgehorn makes for the cliff and climbs, leaping from hold to hold. At the top it turns round and looks down at you. When one of them sees danger, the rest hear of it.",
      picture: {
        src: "/ledgehorn-hold.webp",
        alt: "A Ledgehorn steps down a dark slope high above green hills.",
      },
    },
  ],
};
