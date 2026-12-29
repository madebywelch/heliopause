// Runtime/LifeNiche.cs and LifeSurvey.cs place the colonies. ColonyField.cs sets
// adult counts, daylight, alarms and scale. FaunaBuildStonepip.cs gives head
// height plus radius (.39 + .09) at four times life size. Tools/Blender/fauna/stonepip.py describes roots and eyes.
// Runtime/BubbleHelmet.cs sets the pilot’s crown at 1.538 + .2135 m.
export default {
  name: "Stonepip",
  keywords: ["burrowing animal"],
  since: "0061",
  changed: "0124",
  related: ["vesper", "galekite"],
  summary: "The Stonepip is a small plant eater that digs burrows on Vesper’s open slopes.",
  action:
    "If the colony disappears, back away at least 46 m from every hole and watch for the first nose to poke out.",
  facts: [
    ["Colony", "15 to 48", "adults"],
    ["On all fours", "about 12", "cm tall"],
    ["Ground alarm", "40", "m from a hole"],
    ["Dash for cover", "15", "m from an adult"],
  ],
  hero: {
    src: "/stonepip.webp",
    alt: "A round brown Stonepip stands upright with its front claws tucked in.",
  },
  sections: [
    {
      heading: "Around the burrow",
      body: "Look for loose earth downhill of a hole near a rock. Stonepips come out after sunrise to forage for roots. Pups head home first. At night the colony plugs the entrances with soil.",
      picture: { src: "/stonepip-foraging.webp", alt: "A Stonepip forages on all fours." },
    },
    {
      heading: "Two alarms",
      body: "High, wide-set eyes peek over the rim. Approach on foot and listen for a burst of chirps. Adults turn to face you or a Riftstalker while pups bolt. One falling call warns of a low Galekite or a ship with engines firing. Everyone dives for cover.",
      picture: {
        src: "/stonepip-hole.webp",
        alt: "A Stonepip peers out of a dark ring of soil in the snow.",
      },
    },
  ],
  drawing: {
    src: "/vesper-size.svg",
    alt: "A Stonepip on all fours reaches the ankle of a pilot about 1.75 m tall. A Galekite spans 4.5 m.",
    caption:
      "On all fours, an adult barely reaches your ankle. Look for the pale belly when it stands up.",
  },
};
