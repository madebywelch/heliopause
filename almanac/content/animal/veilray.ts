// Runtime/MarineField.cs: depth of water (Room plus Draft), groups, pace, alarm distances and a round of 6.28 / .13 s
// from feeding to drifting that knows no day or night. WorldShape.cs, HasSeaLife: Vesper only. Calls: FaunaVoices.cs.
// Fed and Populate: the share of homes that are taken at each depth, and by whom. Size: Runtime/MarineAnatomy.cs. Nothing in FaunaHunt.cs or KiteField.cs takes a sea animal.
export default {
  name: "Veilray",
  keywords: ["manta", "spotted ray"],
  since: "0007",
  changed: "0181",
  related: ["vesper", "glassfin", "ridgewhale"],
  summary:
    "The Veilray is a dark, pale-spotted ray that glides through Vesper’s sea on wide wings.",
  action: "Swim over sand 5 to 8 m down and watch for one gliding low over the seabed.",
  facts: [
    ["Wingspan", "about 3.5", "m"],
    ["Group", "1 or 2", "rays"],
    ["Lives in water deeper than", "4.1", "m"],
    ["Cruising speed", "1.5", "m/s"],
    ["Notices a swimmer", "9", "m away"],
  ],
  hero: {
    src: "/veilray.webp",
    alt: "Two spotted Veilrays, one behind the other, glide over sand patterned with sunlight.",
  },
  sections: [
    {
      heading: "Down to feed",
      body: "The Veilray filters its food from the water. To feed it sinks toward the seabed for about 15 seconds, but no deeper than 8.5 m. Then it drifts, swims on and begins again, by day and by night. Look between 4 and 9 m of water. Deeper down there is less food and about a fifth as many rays.",
      picture: {
        src: "/veilray-pair.webp",
        alt: "A Veilray turns with one wing raised, a second one close behind it.",
      },
    },
    {
      heading: "Give it room",
      body: "Nothing hunts it, but it flees from a swimmer and from a resting ship within about 20 m. A fast or thrusting ship startles it at about 60 m. A hull that hits it at more than 3 m/s injures it for a moment. From a ship afloat you can hear its calls up to 60 m away.",
      picture: {
        src: "/veilray-surface.webp",
        alt: "Two Veilrays seen from above the water, pale spots across their backs.",
      },
    },
  ],
  drawing: {
    src: "/sea-size.svg",
    alt: "A pilot of 1.76 m, a Glassfin of 1.1 m, a Veilray 3.5 m across and a Ridgewhale of 7.8 m, to the same scale.",
    caption: "Seen from above, a Veilray is twice as wide as you are tall.",
  },
};
