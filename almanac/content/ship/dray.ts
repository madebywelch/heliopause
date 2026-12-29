import { shipFacts } from "../../lib/ships";

// Runtime/ShipType.cs, ShipMass.cs, Expedition.cs, CraneFreight.cs and LandingStruts.cs. EngineDray.ogg.
// Runtime/CrewCrane.cs, CraneVehicle.cs, ShipCargo.cs (OfferLash), CaseLash.cs, DriveVoices.cs.
export default {
  name: "Dray",
  order: 8,
  ship: {
    work: "Heavy freight",
    profile:
      "M0 6H17L20 3 66 0 72 6H91L97 15 91 20H79V23H100V25H74V29H76V30H68V29H70V25H20V14H10V29H13V30H5V29H7V14H0Z M85 8H90L95 15H86Z M21 5H64V8H21Z",
  },
  since: "0067",
  changed: "0197",
  summary: "Dray is a heavy hauler with an overhead crane inside the hold.",
  action: "Use the crane to move cases or lift a trike or a loaded Drover.",
  facts: shipFacts("Dray"),
  related: ["freight", "sounder", "kestrel"],
  hero: {
    src: "/dray.webp",
    alt: "Dray at low sun with an orange frame around the hold and a white cab out front.",
  },
  sections: [
    {
      heading: "Choose a long clearing",
      body: "Listen for the deep electric drone from the cab near the nose. Press V to check the ground under the stern. Brake with H and level with R. Below 70 m/s, press L to lower the gear. Hold C until the flight display reads LANDED. Check for GEAR 4/4. Lowered legs stay down even in a fast descent.",
      picture: { src: "/dray-helm.webp", alt: "The view from Dray’s high central pilot seat." },
    },
    {
      heading: "Take the crane",
      body: "Anyone in the crew can lift and park a trike or Drover. Leave the seat empty. Cases can stay on the Drover. Free your hands and press E at the crane control. Use W A S D to move, Space to raise and Ctrl to lower. Centre the hook over a case or the vehicle’s ring and hold F to grab it. At NO ROOM, clear the deck and ask crew to step back. Hold F again at SET DOWN.",
      picture: {
        src: "/dray-deck.webp",
        alt: "Two vehicles parked under the overhead crane rail on Dray’s cargo deck.",
      },
    },
    // Runtime/CaseLash.cs, VehicleLash.cs, Vehicle.cs, ShipCargo.cs, LashStraps.cs and Substance.cs (Print).
    {
      heading: "Strap it down",
      body: "Print a cargo strap at the ship printer for 1 steel and 1 carbon. On foot in the hold, aim at a case on the floor or a parked trike or Drover. Press L at Lash down. One strap from your pack secures the load in a crash. You’ll see one orange band over a case or four around a vehicle. Press L again to return the strap to your pack. Guests can lash cases with their own straps and release them. Only the host can lash vehicles.",
      picture: {
        src: "/dray-strap.webp",
        alt: "An orange strap holds a white case to the slotted rails in Dray’s hold, a loose case behind it.",
      },
    },
    // ShipCargo.cs (Knock, 8 m/s), OpenHold.cs (JoltVehicles, Slide), VehicleDrive.cs (SlideOnDeck), CaseLash.cs (parked).
    {
      heading: "What a crash does",
      body: "Hit something at 8 m/s or more and a loose trike or Drover slides along the deck. A lashed one stays put. Getting in undoes the straps, so lash it again after every drive. You can park close to a lashed case: its strap runs round the vehicle to a free rail.",
      picture: {
        src: "/dray-vehicles.webp",
        alt: "A Drover stands in Dray’s hold, held by orange straps with steel ratchets hooked into the floor rails, a lashed trike behind it.",
      },
    },
  ],
  drawing: {
    src: "/crane.svg",
    alt: "Lower the hook over a case, lift it clear and travel across the hold before lowering it.",
    caption:
      "A heavy case off centre makes the parked ship lean and slows manual turns. Keep it near the centre.",
  },
};
