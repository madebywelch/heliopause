// Runtime/CrewFreight.cs, ShipCargo.cs, CourierManifest.cs, FreightDepot.cs, LoadSlings.cs, Avionics.cs (lift warning).
// CourierManifest first shipped with the 0008 playtest.
// Runtime/StarMap.cs, FreightBoard.cs, FreightEconomy.cs (RestoreSaved, StockPrice), Items.cs (KitKg), HomeLedger.cs (Issued).
export default {
  name: "Ship services and freight",
  keywords: ["shipping", "hauling", "tie down", "cargo straps"],
  order: 10,
  since: "0008",
  changed: "0197",
  summary: "Ship services show your load, repair bill and building supplies.",
  action: "At the helm, press M and choose Ship. Follow the bearing to SITE for more crates.",
  related: ["swift", "kestrel", "dray", "home"],
  hero: {
    src: "/dray-deck.webp",
    alt: "Two vehicles beneath the crane rail on Dray’s cargo deck.",
  },
  facts: [
    ["Depot radius", "150", "m"],
    ["Ten building crates", "300", "kg"],
    ["Price for ten", "360", "credits"],
    ["Rack capacity", "1,200", "kg"],
  ],
  sections: [
    {
      heading: "Repair and restock",
      body: "Land on dry ground for repairs. To buy crates, land within 150 m of your original landing site, marked SITE. It doubles as a depot. Leave room for all ten crates, then select the offer and confirm the price. In a crew, only the host can buy crates.",
      picture: { src: "/helm.webp", alt: "Swift’s helm under the curved windscreen." },
    },
    {
      heading: "Carry a case",
      body: "Anyone in the crew can carry a case. Press E to pick it up and E again to set it down on clear deck or dry ground. You need no delivery job. When you continue an older save, you keep your own cargo and receive refunds for pending pickups and payment for loaded orders.",
      picture: {
        src: "/dray-strap.webp",
        alt: "One case strapped down and one loose on Dray’s deck.",
      },
    },
    // Runtime/Substance.cs (Print.Table, Bar), ShipCargo.cs (Offer), CrewRequest.cs and LashStraps.cs.
    {
      heading: "Print a cargo strap",
      body: "At the ship printer, choose Cargo strap. Each takes 1 steel, 1 carbon and 6 seconds. Put one in your pack for each case or vehicle on Dray’s deck. Aim at the load and press L. Guests can secure cases with their own straps. Only the host can secure vehicles.",
      picture: {
        src: "/craft-strap.webp",
        alt: "The ship printer shows a rolled orange cargo strap with a silver ratchet and the Print button below.",
      },
    },
    {
      heading: "Load Swift",
      body: "With a case in hand, follow SLINGS to the loading side of the hull and press E. Use the hatch plate outside to load or unload Swift’s slings. If the helm reads INSUFFICIENT LIFT, the ship is too heavy to hover. Check the mass on the Ship page and unload before takeoff.",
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
