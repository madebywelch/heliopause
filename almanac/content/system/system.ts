import { omitted } from "../../lib/game";
import { round, system } from "../../lib/source";

// Everything is read or worked out in lib/source.ts from SolarSystem.cs, BinarySystem.cs and the table
// of Ephemeris.cs. The eclipse over the first landing: docs/flight-guide.md.
// Frost: Runtime/HullFrost.cs, 0.007 a second in full sun at Vesper, so half is gone in 99 s.
const frost =
  "In orbit near Vesper, sunlight takes half the frost off your hull in under two minutes. In shadow the frost stays.";
const [vesper, ochre, lumen, rime] = [0, 1, 2, 3];
// To the nearest 100 km.
const near = (km: number) => round(Math.round(km / 100) * 100);

const paths = system?.orbits?.paths;
const range = (label: string, i: number) =>
  paths ? [label, `${near(paths.near[i])} to ${near(paths.far[i])}`, "km"] : omitted;
export default {
  name: "Solar system",
  keywords: [
    "worlds",
    "orbits",
    "planets",
    "moons",
    "gravity",
    "sun",
    "ship overheating",
    "wreckage",
  ],
  order: 0,
  since: "0071",
  changed: "0275",
  related: ["ochre", "vesper", "lumen", "rime"],
  summary:
    "One star, three planets and two moons move by gravity alone, and each pulls on all the others.",
  action: "Hold T on the map to run them ahead and see where a planet or moon will be.",
  facts: system
    ? [
        ["Width of the star", round(system.starRadius * 2), "km"],
        range("Ochre from the star", ochre),
        range("Vesper from the star", vesper),
        range("Lumen from the star", lumen),
        range("Rime from Lumen", rime),
        ["Rime around Lumen", round(system.months.rime), "h"],
        ["Cinder around Vesper", round(system.months.cinder), "h"],
      ]
    : [omitted],
  hero: {
    src: "/cinder-day.webp",
    alt: "Vesper, blue and white, hangs in the black sky over the grey craters of Cinder.",
  },
  // Runtime/SolarSystem.cs (Flux, Fatal), HullDamage.cs (SolarLimit, SolarExposure), Wreckage.cs.
  drawing: {
    src: "/stellar-heat.svg",
    alt: "A ship approaching the star crosses the heat limit before it reaches the surface. Pieces drift apart at the surface.",
    caption:
      "Turn away before sunlight exceeds five times its strength at Vesper. Above that limit, heat eats through the hull. When hull integrity reaches zero, the ship breaks into drifting wreckage. Touching the star destroys even an intact ship instantly.",
  },
  sections: [
    {
      heading: "Even the star moves",
      body: paths
        ? `Nothing runs on rails. The planets swing the star up to ${round(paths.sway)} km from the common centre, almost its own width. Pulled by their neighbours, planets drift nearer and farther by a few percent, so no two turns are quite the same. The ranges above are from the first ${round(paths.days)} days of a new journey.`
        : "Nothing runs on rails. Pulled by their neighbours, planets drift nearer and farther.",
      picture: {
        src: "/ochre-day.webp",
        alt: "Vesper and its moon Cinder, two pale discs in the daytime sky of Ochre.",
      },
    },
    {
      heading: "Shadows are real",
      body: system
        ? `When a planet or moon passes in front of the star, the ground below goes dark. On a new journey Cinder covers the star over your first valley after a little more than an hour, for ten minutes. Lumen fills nearly ${round((2 * Math.asin(system.world("lumen").diameter / 2 / 16000) * 180) / Math.PI)} degrees of the sky of Rime and can hide the star for an hour and a half. ${frost}`
        : `When a planet or moon passes in front of the star, the ground below goes dark. ${frost}`,
      picture: { src: "/rime-dusk.webp", alt: "Lumen stands huge over the snow of Rime at dusk." },
    },
  ],
};
