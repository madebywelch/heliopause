// Runtime/FaunaFoldray.cs (Here, Draw, Window, Safe, Return, Work), FoldrayNest.cs (Hollows).
export default {
  name: "Foldray",
  since: "0288",
  changed: "0343",
  related: ["vesper", "vesper-plants", "wickwing", "home"],
  keywords: ["pearls", "Knotbloom", "nectar"],
  summary: "The Foldray is a low-flying pollinator with long copper-brown wings.",
  action: "On Vesper, follow one back from the Knotbloom to a nest under a flat stone.",
  facts: [
    // Runtime/HomePearls.cs (Pocket).
    ["Shutter nest by day", "6 to 24", "°C"],
    ["Shutter nest at night", "4 to 18", "°C"],
    ["Air temperature for flight", "10 to 28", "°C"],
    ["Maximum wind along the route", "2", "m/s"],
    ["Pearls per store", "10", "pearls"],
  ],
  hero: {
    src: "/foldray-wild-0.webp",
    alt: "A Foldray raises its wings among the grass stems, showing the pale ribs underneath.",
  },
  drawing: {
    // Runtime/HomePearls.cs (Drains, SplitFood).
    src: "/foldray-drainage.svg",
    alt: "A straight metre of ground falls away from the nest. A dip that rises again within that metre fails the check. Two shutters each reach 40 roots, but 10 overlap, leaving 70 distinct roots.",
    caption:
      "The shutter checks 16 directions. In at least one, the ground must slope downhill for 1 m and stay above sea level. For food, each shutter needs 40 full Knotbloom roots within reach. Shared roots count only once toward the 80 needed for two families.",
  },
  sections: [
    {
      // Runtime/FaunaFoldray.cs (Bank, Here, SurveyRays, Rations, Grow, Return).
      // Runtime/FaunaBuildFoldray.cs (FoldrayMotion), FoldrayNest.cs.
      heading: "Find the nest",
      body: "On Vesper’s original and new terrain, look among the Knotbloom in the meadow. The family comes into view within 32 m of the nest. Watch a Foldray land. It sweeps its wings back and tucks each tip underneath. The family sleeps pressed together in the straw.",
      picture: {
        src: "/foldray-wild-2.webp",
        alt: "A Foldray glides over the stone lip toward a straw nest sheltered by a flat rock.",
      },
    },
    {
      // Runtime/FaunaFoldray.cs (Gathering) needs a mate. No flight calls JoinMate.
      heading: "A store for the night",
      keywords: ["Hand case", "cold sleep"],
      picture: {
        src: "/0291-nest.webp",
        alt: "A Foldray stands on the stone with its wings folded beside the straw rim of the nest.",
      },
      body: "In calm daylight, watch for one Foldray at a time to leave the stone for an open Knotbloom. It brings nectar back to the family. Listen for a pearl rolling into a hollow as they store the surplus. When fresh sugar runs out, they open a pearl for food. The family stays at the wild nest. You can’t take Foldrays or their pearls home in a Hand case.",
    },
    {
      // Runtime/HomeBoard.cs (FoldrayShutter), HomePearls.cs (Read, Air, Pocket, Inspect, RouteFault, SplitFood).
      heading: "Check a shutter at home",
      keywords: [
        "Bedding",
        "drainage",
        "Day pocket",
        "Night pocket",
        "second shutter",
        "Nearest shutter",
      ],
      body: "On Vesper, stow the Builder and press E at an empty shutter. A bedding warning means the ground won’t drain. “Day pocket” or “Night pocket” shows the first temperature outside the nest’s range under the stone. Keep looking. Once this site passes, “Nearest shutter” flags the first problem at the closest empty shutter at this home. “Both shutters” shows how many distinct full roots the pair can reach.",
      picture: {
        src: "/foldray-shutter-open.webp",
        alt: "An orange handle holds the shutter open over an empty stone shelter.",
      },
    },
  ],
};
