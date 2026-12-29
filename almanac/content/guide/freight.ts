// Runtime/CrewFreight.cs, ShipCargo.cs, CourierManifest.cs, FreightDepot.cs, LoadSlings.cs, Avionics.cs (lift warning).
// CourierManifest first shipped with the 0008 playtest.
// Runtime/StarMap.cs, FreightBoard.cs, FreightEconomy.cs (RestoreSaved, StockPrice), Items.cs (KitKg), HomeLedger.cs (Issued).
export default {
  name: "Ship services and freight",
  keywords: ["shipping", "hauling", "tie down", "cargo straps"],
  order: 10,
  since: "0008",
  changed: "0230",
  summary: "Ship services show your load, repair bill and building supplies.",
  action: "At the helm, press M and choose Ship. Follow the bearing to SITE for more crates.",
  related: ["swift", "kestrel", "heron", "dray", "turnstone", "ores", "home"],
  hero: {
    src: "/dray-deck.webp",
    alt: "Two vehicles beneath the crane rail on Dray’s cargo deck.",
  },
  facts: [
    ["Depot radius", "150", "m"],
    ["Ten building crates", "300", "kg"],
    ["Price for ten", "360", "credits"],
    ["Load for half climbing speed", "180", "kg"],
    ["Rack capacity", "1,200", "kg"],
  ],
  sections: [
    {
      // Runtime/CourierManifest.cs (ReadBalance) and FreightEconomy.cs (legacy payments).
      heading: "Credits, repairs and supplies",
      body: "You start with 1,200 credits and can’t earn more money on a new flight. You can’t sell ore, cargo or other items. Land on dry ground for repairs. To buy crates, land within 150 m of your original landing site, marked SITE. It doubles as a depot. Leave room for all ten crates, then select the offer and confirm the price. In a crew, only the host can buy crates.",
      picture: { src: "/helm.webp", alt: "Swift’s helm under the curved windscreen." },
    },
    {
      // Runtime/Rungs.cs, FlightRecord.cs and Burden.cs (Load includes the pack).
      heading: "Climb with cargo",
      body: "On Dray, Turnstone, Heron or Kestrel, face the side ladder and walk forward with a case, fuel cell or building crate. It swings onto your back, leaving both hands free for the rungs. Every kilogram slows the climb, including what’s in your pack. Reload mid-climb and you return to the same rung with the load still strapped on. Clear the bottom rung and you take it back in hand at your hip.",
      picture: {
        src: "/ladder-load.webp",
        alt: "A pilot grips the ladder below an open hatch with a rectangular load strapped to the pack.",
      },
    },
    {
      heading: "Carry an ore box",
      body: "Anyone in the crew can carry an ore box. Press E to pick it up and E again to set it down on clear deck or dry ground.",
      picture: {
        src: "/dray-strap.webp",
        alt: "One case strapped down and one loose on Dray’s deck.",
      },
    },
    // Runtime/FreightEconomy.cs (RestoreSaved), CourierManifest.cs (Value), OreBox.cs (Own).
    {
      heading: "What Continue does with old orders",
      body: "Choose Continue on an older save. You keep your ore boxes and their contents. Old orders clear automatically. You get back what you paid for pickups you never loaded. For orders loaded at least once, you earn the delivery fee adjusted for cargo condition. Liquid orders count as loaded as soon as filling starts.",
      picture: {
        src: "/trike-case.webp",
        alt: "A single case rides on the rack behind a trike rider in the snow.",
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
