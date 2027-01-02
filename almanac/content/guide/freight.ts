// Runtime/KeyMap.cs, Hands.cs, CrewFreight.cs, ShipCargo.cs, CourierManifest.cs, FreightDepot.cs, LoadSlings.cs, Avionics.cs (lift warning).
// CourierManifest first shipped with the 0008 playtest.
// Runtime/StarMap.cs, FreightBoard.cs, FreightEconomy.cs (RestoreSaved, StockPrice), Items.cs (KitKg), HomeLedger.cs (Issued).
export default {
  name: "Ship services and freight",
  keywords: ["shipping", "hauling", "tie down", "cargo straps"],
  order: 10,
  since: "0008",
  changed: "0552",
  summary: "Ship services show your load, repair bill and building supplies.",
  action:
    "At the helm, press M and choose Ship. For more crates, follow the bearing to SITE, your first landing spot.",
  related: [
    "swift",
    "furnace",
    "kestrel",
    "heron",
    "dray",
    "turnstone",
    "ores",
    "lumen",
    "home",
    "tripod-drill",
    "leafturner",
    "vesper-plants",
  ],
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
      // Runtime/OpenHold.cs (HoldCaution, Strain), Avionics.cs.
      heading: "Before cargo goes overboard",
      keywords: ["hatch bends", "door strain", "flooding", "cargo lost", "seal lost"],
      body: "If the panel says DOOR BENDS or STERN BENDS, slow down and close the door before you reach the speed shown. BENT / SEAL LOST means the door needs patching even when shut. Underwater, HULL OPEN warns that water can enter. Before warp, shut the door and ramp or secure everything in the open room. CARGO LOST means it’s already gone.",
      picture: { src: "/dray-deck.webp", alt: "Vehicles parked inside Dray’s hold." },
    },
    {
      // Runtime/FreightBoard.cs (IronOrder, DeliverIron), Substance.cs (LumpKg), Items.cs (KitKg), HomeLedger.cs (Issued).
      heading: "Trade banded iron for building crates on Lumen",
      body: "Load 340 lumps of banded iron (1,020 kg) into Dray’s stores or your ore boxes on deck. Leave at most six building crates on the racks. Land on dry ground on Lumen. At the helm, press M and choose Ship, then Deliver iron and Confirm exchange. Only the host can trade in a crew. You get 34 building crates on the racks and the ship’s mass stays the same.",
      picture: {
        src: "/iron-delivery.webp",
        alt: "Dray’s Ship screen shows 1,020 kg aboard and the Deliver iron button.",
      },
    },
    {
      // Runtime/FreightBoard.cs (NickelLumps, OreAboard), Substance.cs (Smelt, LumpKg).
      heading: "Track nickel for Turnstone",
      body: "At Dray’s helm, press M and choose Ship. The Turnstone line counts nickel in ship stores and your own ore boxes aboard. The target of 162 kg covers the nickel for 40 hard alloy bars even at the lowest grade. You also need chromite and titanium. The counter leaves your nickel aboard.",
      picture: {
        src: "/dray-helm.webp",
        alt: "The pilot’s seat at the front of Dray, where you can open Ship to check the load.",
      },
    },
    {
      // Runtime/CourierManifest.cs (ReadBalance), FreightEconomy.cs (CanRestock), HomeLedger.cs (Issued), FreightBoard.cs (available credits).
      heading: "Credits, repairs and supplies",
      body: "Your first balance is 1,200 credits. Check the Ship page for what you have left. Land on dry ground for repairs. To buy crates, land within 150 m of your original landing site, marked SITE. It doubles as a depot. With 900 blocks or fewer aboard, choose Review purchase. Check how many blocks and credits you’ll have left before choosing Confirm purchase. In a crew, only the host can buy crates.",
      picture: { src: "/helm.webp", alt: "Swift’s helm under the curved windscreen." },
    },
    {
      // Runtime/Rungs.cs, CrewStay.cs, FlightRecord.cs and Burden.cs (Load includes the pack).
      heading: "Climb with cargo",
      body: "On Dray, Turnstone, Heron or Kestrel, face the side ladder and walk forward with a case, fuel cell, oil canister or building crate. Listen for the straps tightening as the load swings onto your back and easing as you step off. Every kilogram slows the climb, including what’s in your pack. Reload mid-climb and you return to the same rung with the load still strapped on. This works on your captain’s ladder too. Clear the bottom rung and you take it back in hand at your hip.",
      picture: {
        src: "/ladder-load.webp",
        alt: "A pilot grips the ladder below an open door with a rectangular load strapped to the pack.",
      },
    },
    {
      // Runtime/Items.cs (KitKg), HeldTools.cs (Bundle), Inventory.cs (NeedsStrap).
      heading: "Building crate",
      body: "Look for orange straps around a stack of dark panels. Each crate holds 30 blocks (30 kg) and unfolds into a shelter. On a ladder it rides on your back.",
      picture: {
        src: "/building-crate.webp",
        alt: "Two orange straps hold the folded panels against a pilot’s pack.",
      },
    },
    {
      // Runtime/FreightCase.cs, LeftBehind.cs, CrewSession.cs (Visiting), OreBox.cs (OfferOre, HandleBox, TipBox), HandsTools.cs, CrewHomes.cs (ServeTip).
      heading: "Carry an ore box",
      body: "The open box has a black grip across the top. Anyone in the crew can carry it. Tap E or Square to pick it up. A lit Hand lamp on your belt hangs from the box’s left rail as you carry it. Away from Swift, look for the spot near your feet. Tap again to set the box on dry ground or clear deck. At a tripod drill, look for Set under chute.\nWith ore in the box, follow SLINGS to the side opposite Swift’s door. Aim low and tap E or Square at “Hang it in the slings”.\nVisiting a friend’s Swift? You can carry a box, but you can’t fill it or tip it into the furnace. Your ore goes into your pack. Leave room in a matching stack or free a slot before you dig. You’ll lose ore that won’t fit.\nWith your own ship, you can fill your own box even as a guest. Stow the Builder. Aim at your box on deck or on the ground. It needs room for more ore. Hold E or Square, point at “Put your ore in” with the mouse or right stick and release. Check how many kilograms went in. Any excess stays in your pack. As a guest, you must pick up the box to tip it. Carry it to the furnace. When “Tip in” appears, tap E or Square.",
      picture: {
        src: "/tool-box-ground.webp",
        alt: "Two open ore boxes in the grass. Green and brown lumps fill the one on the left.",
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
      body: "At the ship printer, choose Cargo strap. Each takes 1 steel, 1 carbon and 6 seconds. Put one in your pack for each case or vehicle on Dray’s deck. Aim at the load and press L. At a case you can also hold E and choose Lash down or Undo strap. Guests can secure cases with their own straps. Only the host can secure vehicles.",
      picture: {
        src: "/craft-strap.webp",
        alt: "The ship printer shows a rolled orange cargo strap with a silver ratchet and the Print button below.",
      },
    },
    {
      // Runtime/FloraPasture.cs (CanCut), Inventory.cs (DrawThread, Sew), Substance.cs (ThreadLife, Print.Table).
      heading: "Sew a cargo strap without a printer",
      keywords: ["Sedge thread", "Coated thread", "Straps left", "dry cuttings"],
      body: "At “Cut dry sedge”, tap E with empty hands beside rooted Ribbon Sedge. Open your pack with Tab, select Dry cuttings and spin one cutting into thread. One spool makes two straps. For four, choose “Coat with 1 pinch of shells” before you sew. Leafturner shells double only the straps left, so one remaining becomes two. Each time you choose “Sew cargo strap”, you spend 1 steel and 1 carbon.",
      picture: {
        src: "/0365-thread.webp",
        alt: "The pack shows one strap left on a spool of sedge thread and offers to coat it with one pinch of shells.",
      },
    },
    {
      // Runtime/Expedition.cs (HandReach), Freight.cs (FreightReach), LoadSlings.cs (Aim).
      heading: "Load Swift",
      body: "With a case in hand, follow SLINGS to the loading side of the hull. Move within 2 m and aim at the sling. When you see “Hang it in the slings”, press E. Aim at a hanging box and tap E or Square to let it down. If Swift waits, step aside to clear the landing spot. If other boxes are waiting below, hold E and choose Take in boxes. The plate outside the side door loads or unloads the whole set. If Flight reads TOO HEAVY TO LIFT on the ground or INSUFFICIENT LIFT in the air, Swift can’t hold her weight. Check the mass on the Ship page and unload before takeoff.",
      picture: {
        src: "/swift.webp",
        alt: "Swift’s side door is open. The slings are on the far side.",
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
