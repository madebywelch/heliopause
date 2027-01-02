// Runtime/HullFrost.cs, IceLoad.Advance: frost needs cold, damp air. Whole hull and drives apart. Engines warm
// only their own skin. Sun in orbit takes 0.007 a second at Vesper, so half in 99 s. DriftLoad: snow on the sides.
// ThermalZone.cs, Frost: none above index 0.38 (-4.6 °C), full below 0.18 (-20.6 °C), index from WorldClimate.cs.
// SnowClimate.cs, SnowLoad and SnowCover: wind strips the top. HullFrost.cs, DriftLoad: sides. No mass anywhere. SnowField.cs (Gain), SnowClimate.cs (SnowCover.Hold) give 0.005 × 0.4 per second in heavy snow.
// WetHull.hlsl and Snow.hlsl: wet plates show neither. JourneyRecord.cs keeps Ice (0182) and Drift (0174).
export default {
  name: "Snow and frost",
  order: 12,
  since: "0065",
  changed: "0182",
  keywords: ["ice", "hoar", "rime", "winter", "white ship", "frozen hull", "deice", "melt", "cold"],
  related: ["rime", "lumen", "system", "swift", "dray"],
  summary: "Snow and frost turn a ship white in the cold, and each leaves in its own way.",
  action:
    "Look at which side is white to see where the wind came from, then fly to shake the snow off.",
  facts: [
    ["Heavy snow turns a parked ship white", "in about 5", "min"],
    ["Frost grows in damp air", "below about −5", "°C"],
    ["Frost grows fastest", "below about −21", "°C"],
    ["Snow blows off the top", "above 8, faster above 24", "m/s"],
    ["Snow blows off the sides", "above 26", "m/s"],
    ["Sun in orbit at Vesper melts half the frost", "in about 100", "s"],
  ],
  hero: {
    src: "/frost-snow.webp",
    alt: "A Dray stands on its legs in falling snow with warm light in the cab, its front plates dusted white.",
  },
  sections: [
    {
      heading: "Snow shows the wind",
      body: "Snow lies on top of the hull and sticks to the side that faces the wind. The sheltered side stays bare. When the wind turns, the old snow stays where it was. It adds no weight. Fast flight strips it and warm air melts it.",
      picture: {
        src: "/frost-side.webp",
        alt: "Snow clings to the ribbed wall of a Dray in ragged white patches, while the end behind the frame stays dark.",
      },
    },
    {
      heading: "Frost comes from the air",
      body: "In cloud, rain or damp air near the ground, a thin grey bloom grows on cold metal. Running engines clear only the skin around them, within seconds. Warm air or the heat of entry clears the rest. In orbit sunlight melts it, but in the shadow of a planet or moon it stays.",
      picture: {
        src: "/frost-orbit.webp",
        alt: "The same hull in orbit twice. On the left frost turns its dark panels grey. On the right sunlight has cleared them to black.",
      },
    },
  ],
  drawing: {
    src: "/frost.svg",
    alt: "A floating ship seen from the front with wind from the left. Snow covers the top and the left side. The right side is bare, and so is the wet hull at the waterline.",
    caption:
      "Wet plates at the waterline show no snow or frost. Save and load, and frost and wind-blown snow are still where you left them.",
  },
};
