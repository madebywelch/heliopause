// Runtime/CourierManifest.cs, FreightDepot.cs, LoadSlings.cs, Pillow.cs and Pools.cs.
// CourierManifest first shipped with the 0008 playtest.
export default {
  name: "Freight",
  order: 10,
  since: "0008",
  changed: "0144",
  summary: "Freight is paid cargo booked at the helm.",
  action: "Reserve a shipment on the map, secure it aboard and follow the marker to its buyer.",
  related: ["swift", "kestrel", "dray", "sounder"],
  hero: {
    src: "/delivery.webp",
    alt: "A pilot holds a storm recorder at the receiving cabinet on Ochre.",
  },
  facts: [
    ["Terminal radius", "150", "m"],
    ["Tank hose reach", "30", "m"],
    ["Tank shipment", "600", "L"],
    ["Oil with tank", "503", "kg"],
    ["Brine with tank", "725", "kg"],
  ],
  sections: [
    {
      heading: "Collect a case",
      body: "Press M at the helm, open Browse freight and reserve an offer. Land on dry ground at PICKUP LZ. Press E at the marked cabinet. Secure the case on deck or use Swift’s hatch plate outside. The last secured case switches guidance to the receiver. Carry the case to the matching door and press E to deliver.",
      picture: { src: "/sounder-hold.webp", alt: "Room for cases in Sounder’s hold." },
    },
    {
      heading: "Carry a tank in Swift",
      body: "Empty the slings and land with the left side within hose reach. Press E at the terminal to fill the tank. When the hose comes off, use E at the hatch plate to hoist it. At delivery, lower it first, then use the terminal. Payment follows the last drop.",
      picture: {
        src: "/swift.webp",
        alt: "Swift parked with the side hatch accessible for loading.",
      },
    },
  ],
  drawing: {
    src: "/sling.svg",
    alt: "A yoke lifts the load beside Swift, draws it in under the hull and fastens the sling.",
    caption:
      "Leave the ground beside Swift clear. The sling travels sideways before it lifts the load tight against the belly.",
  },
};
