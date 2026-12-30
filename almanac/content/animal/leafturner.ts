// Runtime/FaunaField.cs (DrawLeafturners), FloraDrift.cs (DriftSource), FaunaBuildLeafturner.cs.
// Runtime/FaunaLeafturners.cs (Settle, Step, Beam, Draw), FaunaLeafturnerLitter.cs.
export default {
  name: "Leafturner",
  since: "0358",
  changed: "0358",
  related: ["vesper", "vesper-plants"],
  keywords: ["lava tube", "cave", "wet leaves", "shredding", "footsteps"],
  summary: "The Leafturner is a pale crawler that shreds wet Tidewillow leaves in Vesper’s caves.",
  action: "Crouch beside the fallen leaves and aim your light to one side to watch it feed.",
  facts: [
    ["Legs", "28", "per animal"],
    ["Feeding cycle", "24", "s"],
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
      heading: "Follow the rustle",
      body: "Look below a gap in the roof near a Tidewillow. Among the fallen slabs, watch the ribs of the wet leaves. A Leafturner braces its legs, lifts a scrap and tears into it. Up close you can hear the rip and the scrap falling back.",
      picture: {
        src: "/0354-drift.webp",
        alt: "A pool of light reveals yellow leaves scattered between dark rocks on the cave floor.",
      },
    },
    {
      heading: "When the whole group vanishes",
      body: "One footstep close to a single Leafturner can send them all under cover. A beam aimed at one from the front can do the same. Have everyone stand still and turn their lights aside. After 2.5 seconds of quiet the group starts to creep back out.",
      picture: {
        src: "/0358-cover.webp",
        alt: "The Leafturner has disappeared, leaving a torn scrap on the wet leaves.",
      },
    },
  ],
};
