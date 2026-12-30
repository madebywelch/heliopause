import { animalFacts } from "../../lib/fauna";
// lib/fauna.ts names the file of the game behind each number. Shoulder: lib/shapes.ts, in the middle of the adult sizes.
// Habitat: LifeNiche.cs, LifeSurvey.cs. Salt: LifeScript.cs, Place. Flight: FaunaClimb.cs. Food: Forage.cs.
export default {
  name: "Ledgehorn",
  keywords: ["mountain goat", "climber"],
  since: "0061",
  changed: "0269",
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
      heading: "Back to the cliff edge",
      body: "One Ledgehorn warns the herd. Watch from below as the startled animals leap from hold to hold. If the slope leads away from the cliff, they turn back to the edge and look down at you.",
      picture: {
        src: "/ledgehorn-hold.webp",
        alt: "A Ledgehorn steps down a dark slope high above green hills.",
      },
    },
  ],
  drawing: {
    src: "/ledgehorn-turn.svg",
    alt: "A Ledgehorn climbs past the cliff edge, then doubles back on the rising slope.",
    caption:
      "The herd can turn back before the ground levels out. If you stay close behind, a Ledgehorn keeps trying to get away from you first.",
  },
};
