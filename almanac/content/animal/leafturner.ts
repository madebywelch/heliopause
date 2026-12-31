// Runtime/FaunaField.cs (DrawLeafturners), FloraDrift.cs (DriftSource), FaunaBuildLeafturner.cs.
// Runtime/FaunaLeafturners.cs (Settle, Step, Beam, Draw), FaunaLeafturnerLitter.cs.
// Runtime/LeafturnerAudio.cs (Motion.Tick, Play and maxDistance).
export default {
  name: "Leafturner",
  since: "0358",
  changed: "0391",
  related: ["creative", "vesper", "vesper-plants", "freight"],
  keywords: ["lava tube", "cave", "wet leaves", "shredding", "footsteps", "tapping", "bites"],
  summary: "The Leafturner is a pale crawler that shreds wet Tidewillow leaves in Vesper’s caves.",
  action: "Crouch beside the fallen leaves and aim your light to one side to watch it feed.",
  facts: [
    // Runtime/Substance.cs (LeafturnerShell), FaunaShells.cs (Sift, HasShells), LifeClock.cs (RoundSeconds).
    ["Shells per pinch", "50", "mg"],
    ["Time for shells to return", "15.5", "min"],
    // Runtime/Inventory.cs (Sew), Substance.cs (ThreadLife).
    ["Plain spool", "2", "straps"],
    ["Shell-coated spool", "4", "straps"],
    ["Legs", "28", "per animal"],
    ["Feeding cycle", "24", "s"],
    ["You can hear them within", "2.2", "m"],
    ["Footsteps scare the group within", "1.05", "m"],
    ["Crouched footsteps within", "38", "cm"],
    ["Work light can scare them up to", "2.2", "m away"],
  ],
  hero: {
    src: "/0358-leafturner.webp",
    alt: "A cream Leafturner with a ridged back and two short feelers grips the tip of a brown leaf.",
  },
  sections: [
    {
      // Runtime/FaunaPlacement.cs (FeedingGround, AimedFeedingSite), FaunaLeafturners.cs (Settle).
      heading: "Find or place a Leafturner colony",
      keywords: ["No spare wet leaves", "Colony already placed here"],
      body: "Below a gap in the cave roof near a Tidewillow, watch the ribs of wet leaves among the rocks. In Creative, press F4, open Animals and choose Leafturner colony. Select Aim to place and point at the leaves. At “No spare wet leaves”, try another patch. Click when you see “Stand still and turn your light aside”. Aim at the leaves and press X to remove only the colony you added.",
      picture: {
        src: "/0354-drift.webp",
        alt: "A pool of light reveals yellow leaves scattered between dark rocks on the cave floor.",
      },
    },
    {
      // Runtime/FaunaShells.cs (AimShells, BagShells, AwardShells), FaunaLeafturners.cs (Draw).
      heading: "Sift Leafturner shells",
      keywords: ["No shed shells left", "pack full", "lava tube"],
      body: "Empty your hands and aim at the wet leaves. Press E to sift. The shed shells disappear and one pinch goes into your pack. Use it to coat sedge thread before you sew cargo straps. Each lava tube has one pinch for the whole crew. At “No shed shells left”, try another tube or come back in 15 minutes and 30 seconds.",
      picture: {
        src: "/0363-shells.webp",
        alt: "Two ribbed amber strips lie on a wet leaf. After sifting, the same leaf is bare.",
      },
    },
    {
      heading: "From taps to bites",
      body: "Listen for light taps as a Leafturner walks, even out of sight. The taps stop as it lifts a wet leaf. It bites the tip about twice a second, then lets the scrap fall back.",
      picture: {
        src: "/0360-taps.webp",
        alt: "A row of pale feet crosses the wet leaves as a Leafturner approaches a pointed leaf tip.",
      },
    },
    {
      heading: "When the whole group vanishes",
      body: "One footstep close to a single Leafturner can send them all scurrying under cover. A beam aimed at one from the front can do the same. Have everyone stand still and turn their lights aside. After 2.5 seconds of quiet the group starts to creep back out.",
      picture: {
        src: "/0358-cover.webp",
        alt: "The Leafturner has disappeared, leaving a torn scrap on the wet leaves.",
      },
    },
  ],
};
