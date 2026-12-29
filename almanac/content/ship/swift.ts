// Runtime/ShipType.cs (dimensions, OreRange), JourneyStart.cs (load), ShipAir.cs (VanPlan).
// OreEye.Reach and AvionicsOre.cs (passive sensor), OreSweep.Start and OreDisplay.cs (pulse radius and clearance).
export default {
  name: "Swift",
  order: 5,
  since: "0116",
  changed: "0163",
  related: ["vesper", "ochre", "lumen", "rime"],
  summary: "Swift is the small runabout you start with on Vesper.",
  action: "Fly low to spot ore, then carry freight in the slings beneath the hull.",
  facts: [
    ["Length", "9.42", "m"],
    ["Width", "4.74", "m"],
    ["Height", "3.56", "m"],
    ["Load on a new journey", "1,000", "kg"],
    ["Passive nose sensor when parked", "350", "m"],
    ["Passive nose sensor at full reach", "10", "km"],
    ["Ore pulse radius (N then Tab)", "1.5", "km"],
    ["Maximum clearance for a pulse", "1.5", "km"],
  ],
  hero: { src: "/swift.webp", alt: "Swift on its landing legs with the side steps down." },
  sections: [
    {
      heading: "Read the ground",
      body: "The nose sensor spots exposed ore automatically. The ring on the right screen shows how far it can see, from 350 m when parked to 10 km as you climb. At the helm, press N to select Ore on the left screen, then Tab to send a pulse. It marks ore and liquids within a 1.5 km radius. If you see OUT OF RANGE, descend to within 1.5 km of the ground and press Tab again. Look for SCANNING.",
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
