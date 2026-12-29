// Runtime/MarineField.cs: depth of water (Room plus Draft), groups, pace, alarm distances and a round of 6.28 / .13 s
// from feeding to drifting that knows no day or night. WorldShape.cs, HasSeaLife: Vesper only. Calls: FaunaVoices.cs.
// Fed and Populate: one home each 68 m, 21% taken over the deep and 26% of those by whales, so 1.9 within 228 m.
// Size: Runtime/MarineAnatomy.cs. Nothing in FaunaHunt.cs or KiteField.cs takes a sea animal.
export default {
  name: "Ridgewhale",
  keywords: ["whale", "biggest sea creature"],
  since: "0007",
  changed: "0181",
  related: ["vesper", "glassfin", "veilray"],
  summary: "The Ridgewhale is the largest animal in Vesper’s sea, dark above and pale below.",
  action:
    "Set down on deep water, listen for its call and look for a long dark back under the waves.",
  facts: [
    ["Length", "about 7.8", "m"],
    ["Group", "1 or 2", "whales"],
    ["Lives in water deeper than", "8.9", "m"],
    ["Cruising speed", "2.4", "m/s"],
    ["Notices a swimmer", "9", "m away"],
  ],
  hero: {
    src: "/ridgewhale.webp",
    alt: "A Ridgewhale swims under the surface, raised lines along its back and one long fin spread.",
  },
  sections: [
    {
      heading: "Ridges and calves",
      body: "Look for the raised lines along its back, three on each side. It filters its food from the water, about 4 to 10 m down, by day and by night. That food is scarce over the deep, so expect one or two groups within 230 m of you, sometimes none. When two swim together, one is young. If it falls behind, the adult turns back toward it.",
      picture: {
        src: "/ridgewhale-under.webp",
        alt: "A Ridgewhale glides through dim blue water beside a shaft of light.",
      },
    },
    {
      heading: "Hear it first",
      body: "From a ship afloat you can hear its calls up to 180 m away. The wildlife scan names it within 64 m and shows its depth. Nothing hunts it, yet it flees from a resting ship within about 20 m and from a fast or thrusting one within about 60 m.",
      picture: {
        src: "/ridgewhale-surface.webp",
        alt: "The back of a Ridgewhale shows through waves that glitter in the sun.",
      },
    },
  ],
  drawing: {
    src: "/sea-size.svg",
    alt: "A pilot of 1.76 m, a Glassfin of 1.1 m, a Veilray 3.5 m across and a Ridgewhale of 7.8 m, to the same scale.",
    caption: "More than four pilots lying head to foot are as long as one Ridgewhale.",
  },
};
