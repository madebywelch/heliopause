// Runtime/FaunaFoldray.cs (Here, Draw, Window, Safe, Return, Work), FoldrayNest.cs (Hollows).
export default {
  name: "Foldray",
  since: "0288",
  changed: "0288",
  related: ["vesper", "vesper-plants", "wickwing", "home"],
  keywords: ["pearls", "Knotbloom", "nectar"],
  summary: "The Foldray is a low-flying pollinator with dark wings edged in pale spots.",
  action: "Follow one through Vesper’s meadow grass to a nest under a flat stone.",
  facts: [
    ["Family size", "6", "Foldrays"],
    ["Air temperature for flight", "10 to 28", "°C"],
    ["Maximum wind along the route", "2", "m/s"],
    ["Nest capacity", "10", "pearls"],
  ],
  hero: {
    src: "/foldray-wild-0.webp",
    alt: "A Foldray skims between grass stems with its wide wings spread and a narrow tail trailing behind.",
  },
  sections: [
    {
      heading: "A store for the night",
      body: "In calm daylight, watch for one Foldray at a time to leave the stone for an open Knotbloom. It brings nectar back to the family. Listen for a pearl rolling into a hollow as they store the surplus. When fresh sugar runs out, they open a pearl for food.",
      picture: {
        src: "/foldray-wild-2.webp",
        alt: "A Foldray steps onto the stone lip beside a straw nest. The rest of the family lies together in the shade.",
      },
    },
    {
      // Runtime/HomeBoard.cs (FoldrayShutter).
      heading: "Check a shutter at home",
      body: "A shutter you build starts empty. Stow the Builder and press E to inspect it. Look for “No family” and “0 pearls”. To watch a family bring nectar home, look for a wild nest instead.",
      picture: {
        src: "/foldray-shutter-open.webp",
        alt: "An orange handle holds the shutter open over an empty stone shelter.",
      },
    },
  ],
};
