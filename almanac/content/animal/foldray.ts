// Runtime/FaunaFoldray.cs (Here, Draw, Window, Safe, Return, Work), FoldrayNest.cs (Hollows).
export default {
  name: "Foldray",
  since: "0288",
  changed: "0298",
  related: ["vesper", "vesper-plants", "wickwing", "home"],
  keywords: ["pearls", "Knotbloom", "nectar"],
  summary: "The Foldray is a low-flying pollinator with dark wings edged in pale spots.",
  action: "On Vesper, follow one back from the Knotbloom to a nest under a flat stone.",
  facts: [
    ["Air temperature for flight", "10 to 28", "°C"],
    ["Maximum wind along the route", "2", "m/s"],
    ["Pearls per store", "10", "pearls"],
  ],
  hero: {
    src: "/foldray-wild-0.webp",
    alt: "A Foldray skims between grass stems with its wide wings spread and a narrow tail trailing behind.",
  },
  sections: [
    {
      // Runtime/FaunaFoldray.cs (Bank, Here, SurveyRays, Rations, Grow, Return).
      heading: "Find the nest",
      body: "On Vesper’s original and new terrain, look among the Knotbloom in the meadow. The family comes into view within 32 m of the nest.",
      picture: {
        src: "/foldray-wild-2.webp",
        alt: "A Foldray steps onto the stone lip beside a straw nest. The rest of the family lies together in the shade.",
      },
    },
    {
      // Runtime/FaunaFoldray.cs (Gathering) needs a mate. No flight calls JoinMate.
      heading: "A store for the night",
      keywords: ["Hand case", "cold sleep"],
      picture: {
        src: "/0291-nest.webp",
        alt: "A Foldray returns to the woven nest where the family rests beneath a slab of stone.",
      },
      body: "In calm daylight, watch for one Foldray at a time to leave the stone for an open Knotbloom. It brings nectar back to the family. Listen for a pearl rolling into a hollow as they store the surplus. When fresh sugar runs out, they open a pearl for food. The family stays at the wild nest. You can’t take Foldrays or their pearls home in a Hand case.",
    },
    {
      // Runtime/HomeBoard.cs (FoldrayShutter), HomePearls.cs (SplitFood).
      heading: "Check a shutter at home",
      body: "A shutter you build starts empty. Stow the Builder and press E to inspect it. Look for “No family” and “0 pearls”. On Vesper, keep looking to check food for two families. The shutter compares its flowers with those around the nearest empty shutter at the same home. Each needs 40 full Knotbloom roots within reach. Look for 80 distinct roots between them. A flower both families can reach counts only once.",
      picture: {
        src: "/foldray-shutter-open.webp",
        alt: "An orange handle holds the shutter open over an empty stone shelter.",
      },
    },
  ],
};
