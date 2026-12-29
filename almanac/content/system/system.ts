import { months, paths, round, starRadius, world } from "../../lib/source";

// Everything is read or worked out in lib/source.ts from SolarSystem.cs, BinarySystem.cs and the table
// of Ephemeris.cs. The eclipse over the first landing: docs/flight-guide.md.
const [vesper, ochre, lumen, rime] = [0, 1, 2, 3];
// To the nearest 100 km.
const near = (km: number) => round(Math.round(km / 100) * 100);
const range = (i: number) => `${near(paths.near[i])} to ${near(paths.far[i])}`;
export default {
  name: "Solar system",
  kind: "System",
  since: "0071",
  changed: "0103",
  related: ["ochre", "vesper", "lumen", "rime"],
  summary:
    "One star, three planets and two moons move by gravity alone, and each pulls on all the others.",
  action: "Hold T on the map to run them ahead and see where a world will be.",
  facts: [
    ["Width of the star", round(starRadius * 2), "km"],
    ["Ochre from the star", range(ochre), "km"],
    ["Vesper from the star", range(vesper), "km"],
    ["Lumen from the star", range(lumen), "km"],
    ["Rime from Lumen", range(rime), "km"],
    ["Rime around Lumen", round(months.rime), "h"],
    ["Cinder around Vesper", round(months.cinder), "h"],
  ],
  hero: {
    src: "/cinder-day.webp",
    alt: "Vesper, blue and white, hangs in the black sky over the grey craters of Cinder.",
  },
  sections: [
    {
      heading: "Even the star moves",
      body: `Nothing runs on rails. The planets swing the star up to ${round(paths.sway)} km from the common centre, almost its own width. Pulled by their neighbours, planets drift nearer and farther by a few percent, so no two turns are quite the same. The ranges above are from the first ${round(paths.days)} days of a new journey.`,
      picture: {
        src: "/ochre-day.webp",
        alt: "Vesper and its moon Cinder, two pale discs in the daytime sky of Ochre.",
      },
    },
    {
      heading: "Shadows are real",
      body: `When one world passes in front of the star, the ground below goes dark. On a new journey Cinder covers the star over your first valley after a little more than an hour, for ten minutes. Lumen fills nearly ${round((2 * Math.asin(world("lumen").diameter / 2 / 16000) * 180) / Math.PI)} degrees of the sky of Rime and can hide the star for an hour and a half.`,
      picture: { src: "/rime-dusk.webp", alt: "Lumen stands huge over the snow of Rime at dusk." },
    },
  ],
};
