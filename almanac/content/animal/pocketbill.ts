// Runtime/FloraKeepnut.cs (KeepnutPair.Arrived, KeepnutCrop), FaunaPocketbill.cs (Cool, Handling),
// FaunaPocketbillFlock.cs (BillSpots, Warn, Visit), PocketbillAudio.cs (CallRange).
export default {
  name: "Pocketbill",
  keywords: ["green bird", "cracked shells", "feeding stone", "buried nuts"],
  since: "0324",
  changed: "0551",
  related: ["creative", "vesper", "vesper-plants", "riftstalker"],
  summary: "The Pocketbill is a green bird that cracks Keepnuts on stones in Vesper’s woods.",
  action: "In Thinning, watch the ground under a Keepnut shrub in cool daylight.",
  facts: [
    ["Alarm call range", "12", "m"],
    ["Time to bury a nut", "4", "seconds"],
  ],
  hero: {
    src: "/0324-pocketbill.webp",
    alt: "A green Pocketbill with white eye stripes braces a nut against a grey stone.",
  },
  // Creative placement in Runtime/FaunaPocketbillFlock.cs (BillSite).
  sections: [
    {
      heading: "Look for split shells",
      body: "A Pocketbill hops out with a nut in its bill. Look for cream stripes running from the eyes across the green back, a white crest and orange thighs as it bends to strike the stone. If one spots you or a predator, its call sends nearby birds back under the shrubs. Listen for the hops as they scatter, even when you’re visiting a friend’s flight. In Creative, choose Pocketbill flock and aim beside a Keepnut with a feeding stone. Step back and wait for the birds to come out.",
      picture: {
        src: "/0324-shells.webp",
        alt: "Two pale shell halves lie open behind a Pocketbill on its feeding stone.",
      },
    },
    {
      heading: "Follow the fourth nut",
      body: "After three meals the flock can bury the next nut in a gap among the ferns. In Hard, Pocketbills dig up most of their stores. A forgotten nut can sprout there at the next Greenup.",
      picture: {
        src: "/0324-cache.webp",
        alt: "A Pocketbill hops through the grass with a whole Keepnut in its bill.",
      },
    },
  ],
};
