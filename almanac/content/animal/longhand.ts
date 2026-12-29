// Runtime/LifeHemling.cs (Hunt call), LifeLonghand.cs (Footfall, Hunt, Slap), FaunaBuildLonghand.cs (Length).
export default {
  name: "Longhand",
  keywords: ["ambush predator", "pool hunter", "wet slap", "tentacle"],
  since: "0196",
  changed: "0198",
  related: ["rime", "hemling"],
  summary:
    "The Longhand is a predator that reaches out of a small hole beside a tidal pool on Rime.",
  action: "Shuffle on the rock ledge, then stand still while a pale arm feels your boot.",
  facts: [
    ["Maximum reach", "2.5", "m"],
    ["Slap audible within", "12", "m"],
    ["Time touching a boot", "3", "seconds"],
    ["Time between hunting sweeps", "2", "minutes"],
  ],
  hero: {
    src: "/longhand-boot.webp",
    alt: "A thin white arm reaches from a dark hole in the orange wall to a pilot’s boot.",
  },
  sections: [
    {
      heading: "Look along the ledge",
      body: "Try an opening without an ice tower in the first two hours of outward airflow. Shine your lamp along the rust-red band of Tidefelt. Look for a round hole close to the ledge.",
      picture: {
        src: "/rime-tidefelt.webp",
        alt: "A wet band of rust-red Tidefelt above white strands under the ice.",
      },
    },
    {
      heading: "Watch the grazers",
      body: "The arm slides along the wall towards a Hemling. Most sweeps stop just short of the shell. On a feeding sweep the tip curls shut and the Hemling disappears.",
      picture: {
        src: "/hemling-hem-grazing.webp",
        alt: "Pale oval Hemlings cling to the wall just above the pool.",
      },
    },
    {
      heading: "One wet slap",
      body: "A soft step draws the five pads towards your boot. Wait and they let go gently. Run or dig while the arm is out and it snaps back into the wall with one quiet, wet slap.",
      picture: {
        src: "/longhand-snap.webp",
        alt: "Five small golden pads spread like fingers at the narrow end of the retreating arm.",
      },
    },
  ],
};
