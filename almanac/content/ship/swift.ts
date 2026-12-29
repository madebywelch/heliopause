// Runtime/ShipType.cs (dimensions, scan range), JourneyStart.cs (load), OreEye.cs (range), ShipAir.cs (VanPlan).
export default {
  name: "Swift",
  kind: "Ship",
  since: "0116",
  changed: "0163",
  related: ["vesper"],
  summary: "Swift is the small runabout you start with on Vesper.",
  action: "Fly low to spot ore, then carry freight in the slings beneath the hull.",
  facts: [
    ["Length", "9.42", "m"],
    ["Width", "4.74", "m"],
    ["Height", "3.56", "m"],
    ["Load on a new journey", "1,000", "kg"],
    ["Ore scan range", "1.5", "km"],
  ],
  hero: { src: "/swift.webp", alt: "Swift on its landing legs with the side steps down." },
  sections: [
    {
      heading: "Read the ground",
      body: "At the helm, look at the right screen. The ring marks the reach of the sensor under the nose. It sees exposed ore within 350 m when parked and up to 10 km as you climb. The line points to the nearest find. To mark ore and pools of oil around you, press N to switch the scanner to Ore, then Tab to send a pulse.",
      picture: {
        src: "/helm.webp",
        alt: "The pilot’s seat and instruments under Swift’s curved windscreen.",
      },
    },
    {
      heading: "Make room for cargo",
      body: "Your pack, building stock and stores count toward the load. Check your gear at the suit rail by the bunk and leave spare supplies ashore. Use the plate outside by the hatch to lift freight into the slings.",
      picture: {
        src: "/cabin.webp",
        alt: "A red suit hangs at the foot of the bunk in Swift’s aft cabin.",
      },
    },
  ],
  drawing: {
    src: "/deck.svg",
    alt: "From stern to bow, the cabin and utility room lead to the porch, then the helm. The hatch opens on the right side of the ship.",
    caption:
      "The porch doubles as an airlock. Shut the doors to the helm and cabin before opening the side hatch to space.",
  },
};
