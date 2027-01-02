// Runtime/FaunaFoldray.cs (Here, Draw, Window, Safe, Return, Work), FoldrayNest.cs (Hollows).
export default {
  name: "Foldray",
  since: "0288",
  changed: "0396",
  related: ["creative", "vesper", "vesper-plants", "wickwing", "thimbleback"],
  keywords: ["pearls", "Knotbloom", "nectar"],
  summary:
    "The Foldray is a low-flying pollinator with long, dark wings that fade to amber at the tips.",
  action: "On Vesper, follow one back from the Knotbloom to a nest under a flat stone.",
  facts: [
    // Runtime/FaunaFoldrayMeadow.cs (FoldrayMeadow), FaunaFoldray.cs (Foldrays).
    // Runtime/FaunaFoldray.cs (AtFamily), KeeperSleep.cs (HoldPair).
    ["Claim range", "1.5", "m"],
    ["Time per hold", "2", "s"],
    ["Family size", "2 to 6", "Foldrays"],
    ["Minimum distance between wild nests", "40", "m"],
    ["Air temperature for flight", "10 to 28", "°C"],
    ["Maximum wind along the route", "2", "m/s"],
    ["Pearls per store", "10", "pearls"],
  ],
  hero: {
    src: "/0346-flight.webp",
    alt: "A Foldray glides past a flat stone with its long wings spread wide.",
  },
  // Creative placement in Runtime/FaunaPlacement.cs (RaySite).
  sections: [
    {
      // Runtime/FaunaFoldray.cs (Bank, Here, SurveyRays, Rations, Grow, Return).
      // Runtime/FaunaBuildFoldray.cs (FoldrayMotion), FoldrayNest.cs.
      heading: "Find the nest",
      body: "Search sheltered, level patches of grass among thick stands of Knotbloom across Vesper. The family comes into view within 32 m of its stone. Older flights keep their original nest. In Creative, choose Foldray family and aim above the beach on undisturbed level ground. Leave 40 m between nests.",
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
      // Runtime/FaunaFoldray.cs (AtFamily), KeeperSleep.cs (AimPair, Claim), KeeperWake.cs (AimKept, MeasureBank).
      heading: "Carry the family home",
      keywords: ["Claim Foldray family", "Wait for the family to return", "cold sleep case"],
      body: "With empty hands, stand within 1.5 m and aim at the nest rim. Wait for every flier to return. Hold E at “Claim Foldray family”. They stay awake. Release E, aim at the nest and hold E again for cold sleep. Look for the number of Foldrays in cold sleep on screen.",
      picture: {
        src: "/0309-meadow.webp",
        alt: "Tall grass and clusters of buds in a Vesper meadow where a family can wake.",
      },
    },
    {
      // Runtime/JourneyRecord.cs (legacy home fittings 63 and 64).
      // Runtime/FaunaFoldray.cs (Gathering) needs a mate. No flight calls JoinMate.
      heading: "Pearls in the nest",
      keywords: ["Hand case", "cold sleep", "shutter", "pearl marker"],
      picture: {
        src: "/0346-store.webp",
        alt: "Three Foldrays stand behind a row of white pearls in the straw.",
      },
      body: "In calm daylight, Foldrays take turns fetching nectar. Listen for a pearl rolling into a hollow. The family opens it when fresh sugar runs out. Loading an old flight returns 3 blocks and 1 steel bar per retired shutter, 1 steel and 1 glass bar per pearl marker. Bars go to ship storage. Overflow becomes building blocks.",
    },
  ],
  drawing: {
    src: "/0372-foldray.svg",
    alt: "Hold E to claim the awake family. Release and hold again for cold sleep. Hold E on meadow ground to wake them.",
    caption:
      "On Vesper, aim at gentle ground near Knotbloom within 1.5 m. Look for “Meadow” beside “Wake Foldray family” and hold E. For a short move, stay within reach of the awake family and aim at the new spot for “Move Foldray family awake”. A crew can keep one family or one Thimbleback pair at a time.",
  },
};
