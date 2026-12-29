// Runtime/WorldShape.cs (radii), SolarSystem.cs (distance and period), JourneyStart.cs (stock).
// Vesper predates numbered releases. 0008 is the first numbered Standalone build in git.
export default {
  name: "Vesper",
  kind: "World",
  since: "0008",
  changed: "0165",
  related: ["swift"],
  summary: "Vesper is the green planet where a new journey begins.",
  action: "Follow the red stones across the valley to find iron for your first steel.",
  facts: [
    ["Diameter", "4,000", "km"],
    ["Mean day", "110", "h"],
    ["Mean orbit radius", "200,000", "km"],
    ["Moon diameter (Cinder)", "800", "km"],
  ],
  hero: {
    src: "/ridge.webp",
    alt: "Sunlight breaks through the clouds over a valley of drooping trees on Vesper.",
  },
  sections: [
    {
      heading: "The iron trail",
      body: "Look ahead of Swift for rust-red rocks. Pick up a piece and the unknown deposits of the same ore get a name on your map. Your starting 180 kg of supplies will cover a furnace and the post that feeds it power.",
      picture: {
        src: "/reef.webp",
        alt: "Red rock breaks through the soil in a line between the trees.",
      },
    },
    {
      heading: "Above the trees",
      body: "As you climb into colder air, trees give way to ferns, then grass. From orbit, look through gaps in the clouds for the white valleys where snow covers the rock.",
      picture: {
        src: "/basin.webp",
        alt: "A band of woodland thins out on the hills above a coastal valley.",
      },
    },
  ],
  drawing: {
    src: "/orbits.svg",
    alt: "Vesper and its moon Cinder orbit between Ochre and Lumen. Rime circles Lumen.",
    caption:
      "Vesper doesn’t spin. One trip around the star gives the valley one day and one night.",
  },
};
