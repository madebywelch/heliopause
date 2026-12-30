// Runtime/FaunaFoldray.cs (Here, Draw, Window, Safe, Return, Work), FoldrayNest.cs (Hollows).
export default {
  name: "Foldray",
  since: "0288",
  changed: "0368",
  related: ["vesper", "vesper-plants", "wickwing"],
  keywords: ["pearls", "Knotbloom", "nectar"],
  summary: "The Foldray is a low-flying pollinator with long, pale-edged wings.",
  action: "On Vesper, follow one back from the Knotbloom to a nest under a flat stone.",
  facts: [
    // Runtime/FaunaFoldrayMeadow.cs (FoldrayMeadow), FaunaFoldray.cs (Foldrays).
    ["Family size", "2 to 6", "Foldrays"],
    ["Minimum distance between nests", "40", "m"],
    ["Air temperature for flight", "10 to 28", "°C"],
    ["Maximum wind along the route", "2", "m/s"],
    ["Pearls per store", "10", "pearls"],
  ],
  hero: {
    src: "/0346-flight.webp",
    alt: "A Foldray glides past a flat stone with its long wings spread wide.",
  },
  sections: [
    {
      // Runtime/FaunaFoldray.cs (Bank, Here, SurveyRays, Rations, Grow, Return).
      // Runtime/FaunaBuildFoldray.cs (FoldrayMotion), FoldrayNest.cs.
      heading: "Find the nest",
      body: "Search sheltered, level patches of grass among thick stands of Knotbloom across Vesper. The family comes into view within 32 m of its stone. Older flights keep their original nest.",
      picture: {
        src: "/0368-family.webp",
        alt: "Six Foldrays huddle in three rows behind a rim of golden straw under the stone.",
      },
    },
    {
      heading: "Watch the wings",
      body: "As a Foldray lands, each wing doubles back halfway along its length. Look for smooth pleats tucked against its sides.",
      picture: {
        src: "/0346-rest.webp",
        alt: "A Foldray rests beside the straw nest with a folded wing fanned into narrow pleats along its side.",
      },
    },
    {
      // Runtime/JourneyRecord.cs (legacy home fittings 63 and 64).
      // Runtime/FaunaFoldray.cs (Gathering) needs a mate. No flight calls JoinMate.
      heading: "Pearls at the wild nest",
      keywords: ["Hand case", "cold sleep", "shutter", "pearl marker"],
      picture: {
        src: "/0346-store.webp",
        alt: "Three Foldrays stand behind a row of white pearls in the straw.",
      },
      body: "In calm daylight, Foldrays take turns fetching nectar. Listen for a pearl rolling into a hollow. The family opens it when fresh sugar runs out. Both family and pearls stay at the wild nest. Loading an old flight returns 3 blocks and 1 steel bar per retired shutter, 1 steel and 1 glass bar per pearl marker. Bars go to ship storage. Overflow becomes building stock.",
    },
  ],
};
