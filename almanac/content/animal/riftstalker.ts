import { animalFacts } from "../../lib/fauna";
// lib/fauna.ts names the file of the game behind each number. Shoulder: lib/shapes.ts, in the middle of the adult sizes.
// Den: LifeSurvey.cs, Prowl. Hunt, hunger and young: FaunaHunt.cs, SeekForager for Thimblebacks. She only ever picks animals as prey.
// FaunaThimbleback.cs: Spots (stationary and running limits), Prowled (SurveyRange from the nest).
export default {
  name: "Riftstalker",
  keywords: ["predator", "red stripes", "hunts animals", "prey"],
  since: "0021",
  changed: "0187",
  related: ["vesper", "reedhart", "frostback", "ledgehorn", "ferndiver", "thimbleback"],
  summary:
    "The Riftstalker hunts animals on Vesper. Look for a long, low body with rust-red lines in the dark coat.",
  action:
    "Search the rocks above a herd. She doesn’t hunt people, so watch from a distance and see where she lies down.",
  facts: animalFacts("riftstalker", "1.2"),
  hero: {
    src: "/riftstalker.webp",
    alt: "A Riftstalker walks past boulders, long tail out behind it, two spotted young in the background.",
  },
  drawing: {
    src: "/riftstalker-alarm.svg",
    alt: "A Thimbleback can spot a still hunter up to 7 m away or a running one up to 12 m away. After the alarm, a prowling hunter less than 14 m from the nest keeps the pair underground.",
    caption:
      "Watch the burrow after a warning call. Even beyond the pair’s sight, a Riftstalker prowling less than 14 m from the nest keeps them below. Once she lies down to rest, they can venture out on their next trip.",
  },
  sections: [
    {
      heading: "Metres and breath",
      body: "She lies in wait downwind of the place where a herd drinks or feeds, or creeps up from the side it can’t see. When a head comes up, she freezes. She runs only the last 10 m or so and leaps from about 3. The old, the young and the lame are in most danger. On her way she also snaps up a Thimbleback, a single mouthful, unless its mate calls in time.",
      picture: {
        src: "/riftstalker-face.webp",
        alt: "A Riftstalker’s head from the side, with a small yellow eye, a ridged muzzle and one long fang.",
      },
    },
    {
      heading: "Mostly asleep",
      body: "Her den is on rocky ground, 200 to 900 m from where the grazers sleep. One kill keeps her fed for about ten minutes, and she rests there until she is hungry. Her young follow her, and lie flat when she hunts.",
      picture: {
        src: "/riftstalker-cub.webp",
        alt: "A young Riftstalker with pale spots looks up from between grass and boulders.",
      },
    },
  ],
};
