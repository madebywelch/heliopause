// Runtime/FaunaField.cs (Tuftlings), FaunaTuftling.cs (TuftlingFlock, Want, Heed),
// FaunaPocketbillFlock.cs (BillSpots) and FaunaTemper.cs (Tuftling).
export default {
  name: "Tuftling",
  since: "0359",
  changed: "0362",
  related: ["lumen", "lowmane"],
  keywords: ["woolly bird", "lookout", "alarm call", "herd raises heads"],
  summary: "The Tuftling is a small woolly bird that rides on Lowmanes on Lumen.",
  action: "Watch the highest part of a Lowmane’s back for a grey ball of wool with a black beak.",
  facts: [
    ["Tuftlings per herd", "2 or 3", "birds"],
    ["Change of lookout", "every 75", "s"],
    ["Overlap between turns", "20", "s"],
    ["Herd alarm range", "48", "m"],
    // Runtime/TuftlingAudio.cs (ContactAudio), PocketbillAudio.cs (Cue.Play).
    ["Pecks audible within", "3", "m"],
    ["Snow landings audible within", "6", "m"],
    // Runtime/FaunaTuftlingNest.cs (DrawTuftlingNest, At).
    ["Clutch size", "3 or 4", "eggs"],
    ["Eggs visible for", "18", "Earth days"],
  ],
  hero: {
    src: "/0359-tuftling.webp",
    alt: "A round grey Tuftling raises its beak to call, pale toes planted in a Lowmane’s coat.",
  },
  sections: [
    {
      heading: "When the herd looks up",
      body: "Even if you approach from behind a Lowmane, a Tuftling can spot you and call. Watch for heads lifting across the herd. Birds on the ground hop onto nearby backs. If you stay in sight, the calls come farther apart.",
      picture: {
        src: "/0359-herd.webp",
        alt: "A Tuftling rides high above a Lowmane calf sheltering under an adult on the snowy plain.",
      },
    },
    {
      heading: "Between turns",
      body: "Two birds can ride at once while they change watch. Look for the others pecking beside fresh dung or following a grazing muzzle. Listen for the tap of a beak and the soft crunch as a bird lands in snow. On a quiet night, check the flank of a resting Lowmane for the whole flock asleep together.",
      picture: {
        src: "/lowmane-dung.webp",
        alt: "A dark heap of Lowmane dung on the snow marks a feeding spot.",
      },
    },
    {
      // Runtime/FaunaTuftlingNest.cs (Site, Dawn, Fed, FeltCup).
      heading: "A nest of shed wool",
      keywords: ["blue eggs", "Lowmane wool"],
      body: "Search 6 m from the centre of the herd’s summer sleeping ground for a cup of shed Lowmane wool. Once a year at dawn, the flock lays pale blue-green eggs. The empty cup stays on the ground after the eggs are gone.",
      picture: {
        src: "/0362-nest.webp",
        alt: "Four blue-green eggs sit inside a thick ring of tan wool on the snow.",
      },
    },
  ],
};
