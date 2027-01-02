import { animalFacts } from "../../lib/fauna";
// lib/fauna.ts names the file of the game behind each number. Shoulder: lib/shapes.ts, in the middle of the adult sizes.
// Habitat: LifeNiche.cs, LifeSurvey.cs. Food: Forage.cs. Alarm: FaunaSenses.cs. Swerving: FaunaHunt.cs, Jink.
export default {
  name: "Reedhart",
  keywords: ["six legs", "long neck", "striped deer"],
  since: "0008",
  changed: "0551",
  related: ["vesper", "vesper-plants", "riftstalker", "frostback"],
  summary:
    "The Reedhart is a striped, long-necked grazer on six legs that lives in herds on the wet meadows of Vesper.",
  action: "Look for a line of raised necks near water, crouch, and come up behind them.",
  facts: animalFacts("reedhart", "1.2"),
  hero: {
    src: "/reedhart.webp",
    alt: "A striped Reedhart stands on six slender legs with its head raised beside the water.",
  },
  sections: [
    {
      heading: "Meadow and water",
      body: "Look for a dark eye mask, a striped saddle and a shaggy tuft on the shoulders. Stand still and a wary wild Reedhart may watch you and back away. Even at a distance, a raised mane tells you the Reedhart is alarmed. The loose skin under the throat is flushed pink. A herd keeps to gentle, damp ground beside a shore or a wet hollow. By a shore it walks down to drink. In a hollow without open water it gets its water from the sedge. It grazes on Ribbon Sedge and lies down on a bed close by. The grown males stand apart from the rest until the rut.",
      picture: {
        src: "/reedhart-graze.webp",
        alt: "A herd of Reedharts stands among ferns and tall rocks along the shore.",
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
      // Runtime/FaunaMind.cs (calm), KeeperPasture.cs (AtHart, HartWait, PastureStep),
      // Expedition.cs (Simulate), Hands.cs and KeeperSleep.cs (HoldPair).
      heading: "Claim a Reedhart",
      keywords: ["trust", "Sedge taking root", "Stays with family", "controller"],
      body: "Spend 3 quiet minutes near a calm herd to earn trust. Choose an adult without young. Plant Ribbon Sedge on suitable ground at least half a metre away and less than 5 m from it. Leave a clear path. With empty hands, creep up behind it until its chest is within 2 m. Keep still and aim at its chest. “Sedge taking root” means you can wait here.",
      picture: {
        src: "/reedhart-face.webp",
        alt: "A shaggy brown mane runs from behind the Reedhart’s pointed ears down to its shoulders.",
      },
    },
    {
      // Runtime/KeeperPasture.cs (PastureHart.Take, PastureStep).
      heading: "One grazer for the crew",
      body: "At “Claim Reedhart here”, hold E or Square for 2 seconds. The Reedhart leaves the herd and settles beside the tuft. Aim at it again to see whether it’s eating or waiting for the sedge to grow. The crew can keep one Reedhart.",
      picture: {
        src: "/sedge-pasture.webp",
        alt: "Grazed blades are yellow on the left and green beside Knotbloom on the right.",
      },
    },
    {
      heading: "When the necks go up",
      body: "A Reedhart hears and smells you even when it can’t see you. Watch the herd lift its heads when you dig or a tree falls nearby. The first one to run calls, and the others lift their heads. A Riftstalker close behind makes it swerve from side to side.",
      picture: {
        src: "/0551-stripes.webp",
        alt: "A six-legged Reedhart faces a low, dark Riftstalker with a rust stripe along its flank.",
      },
    },
  ],
};
