// Runtime/LifeFrost.cs (Hemline at open mouths), LifeHemling.cs (Above, Seat, Wait,
// shut moves at 4/s, voice falls underwater), FaunaBuildHemling.cs (tuck).
export default {
  name: "Hemling",
  since: "0193",
  changed: "0195",
  keywords: ["rasping", "shell", "ice pool", "Tidefelt"],
  related: ["rime", "mender"],
  summary: "The Hemling is a pale, oval grazer that clings to the walls of Rime’s tidal pools.",
  action: "Stand still on the ledge and listen for a soft rasp from across the water.",
  facts: [
    ["Time to clamp down", "0.25", "seconds"],
    ["Rest after the last step", "60 to 106", "seconds"],
  ],
  hero: {
    src: "/hemling-awake.webp",
    alt: "Five ivory Hemlings with overlapping back plates and a fringe of tiny points.",
  },
  sections: [
    {
      heading: "Follow the waterline",
      body: "Look below an opening without an ice tower. When warm air flows out, Hemlings climb above the pool to scrape Tidefelt from the wall. When the flow reverses, they slip below the surface and the rasp grows faint.",
      picture: {
        src: "/hemling-hem-grazing.webp",
        alt: "Plump, striped Hemlings graze on a pale band of Tidefelt above the water.",
      },
    },
    {
      heading: "One step silences the pool",
      body: "A footstep near the opening makes them tuck in their fringes and flatten against the wall. Wait without moving. The ones farthest from your boots usually start feeding first.",
      picture: {
        src: "/hemling-hem-clamped.webp",
        alt: "The same Hemlings pressed flat against the wall, barely visible from the side.",
      },
    },
  ],
};
