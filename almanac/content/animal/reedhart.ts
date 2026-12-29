import { animalFacts } from "../../lib/fauna";
// lib/fauna.ts names the file of the game behind each number. Shoulder: lib/shapes.ts, in the middle of the adult sizes.
// Habitat: LifeNiche.cs, LifeSurvey.cs. Food: Forage.cs. Alarm: FaunaSenses.cs. Swerving: FaunaHunt.cs, Jink.
export default {
  name: "Reedhart",
  keywords: ["six legs", "long neck", "striped deer"],
  since: "0008",
  changed: "0229",
  related: ["vesper", "vesper-plants", "riftstalker", "frostback"],
  summary:
    "The Reedhart is a striped, long-necked grazer on six legs that lives in herds on the wet meadows of Vesper.",
  action: "Look for a line of raised necks near water, crouch, and come up behind them.",
  facts: animalFacts("reedhart", "1.2"),
  hero: {
    src: "/reedhart.webp",
    alt: "A striped Reedhart stands on six thin legs with its neck up, another one grazing behind it.",
  },
  sections: [
    {
      heading: "Meadow and water",
      body: "A herd keeps to gentle, damp ground beside a shore or a wet hollow. It walks down to the water, grazes on Ribbon Sedge, and lies down on a bed close by. The grown males stand apart from the rest until the rut.",
      picture: {
        src: "/reedhart-graze.webp",
        alt: "A Reedhart bends its long neck down to a tuft of grass on a green plain.",
      },
    },
    {
      // Runtime/FaunaPasture.cs (Tempt, Guarded).
      heading: "Watch one feed",
      body: "Plant Ribbon Sedge near the herd by day. Once the tuft takes root, move away and keep your trike back too. A hungry Reedhart may leave the herd to graze there. Standing still beside the plant keeps it away.",
      picture: {
        src: "/pasture-bite-2.webp",
        alt: "A striped Reedhart walks between boulders and low ferns in a green valley.",
      },
    },
    {
      heading: "When the necks go up",
      body: "A Reedhart hears and smells you even when it can’t see you. The first one to run calls, and the others lift their heads. A Riftstalker close behind makes it swerve from side to side.",
      picture: {
        src: "/reedhart-face.webp",
        alt: "The head of a Reedhart from the side, with a red ear and a crest of dark quills down the neck.",
      },
    },
  ],
};
