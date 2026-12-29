// Runtime/MarineField.cs: depth of water (Room plus Draft), groups, pace, alarm distances and a round of 6.28 / .13 s
// from feeding to drifting that knows no day or night. WorldShape.cs, HasSeaLife: Vesper only. Calls: FaunaVoices.cs.
// Fed and Populate: the share of homes that are taken at each depth, and by whom. Size: Runtime/MarineAnatomy.cs. Nothing in FaunaHunt.cs or KiteField.cs takes a sea animal.
export default {
  name: "Glassfin",
  keywords: ["silver fish", "whiskers"],
  since: "0007",
  changed: "0181",
  related: ["vesper", "veilray", "ridgewhale"],
  summary:
    "The Glassfin is a silver fish with two long barbels that lives in schools in Vesper’s sea.",
  action:
    "Swim out until the water is deeper than you are tall and look for a school over the sand.",
  facts: [
    ["Length", "about 1.1", "m"],
    ["School", "up to 7", "fish"],
    ["Lives in water deeper than", "1.8", "m"],
    ["Cruising speed", "1.2", "m/s"],
    ["Notices a swimmer", "9", "m away"],
  ],
  hero: {
    src: "/glassfin.webp",
    alt: "Three Glassfins with large scales swim over sunlit sand, the surface of the sea above them.",
  },
  sections: [
    {
      heading: "In the shallows",
      body: "The Glassfin comes into shallower water than any other sea animal, and schools are most common where it is less than 4 m deep. It filters its food from the water and slows down to eat. A school feeds, drifts and swims on in a round of about 48 seconds, by day and by night. An adult turns toward a young one that falls behind.",
      picture: {
        src: "/glassfin-school.webp",
        alt: "Glassfins seen through clear green water, with dark backs and forked tails.",
      },
    },
    {
      heading: "Easy to startle",
      body: "Nothing hunts it, but it flees from you. It turns away, dives and swims up to three times as fast. A resting ship startles it within about 20 m, a fast or thrusting one within about 60 m. From a ship afloat you can hear its calls up to 24 m away.",
      picture: {
        src: "/glassfin-surface.webp",
        alt: "A loose school of Glassfins under the surface beside the glint of the sun.",
      },
    },
  ],
  drawing: {
    src: "/sea-size.svg",
    alt: "A pilot of 1.76 m, a Glassfin of 1.1 m, a Veilray 3.5 m across and a Ridgewhale of 7.8 m, to the same scale.",
    caption:
      "The Glassfin is the smallest of Vesper’s three sea animals, not quite two thirds as long as you are tall.",
  },
};
