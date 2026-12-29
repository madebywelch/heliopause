import { shipFacts } from "../../lib/ships";

// Runtime/ShipType.cs, ShipMass.cs, Expedition.cs, CraneFreight.cs and LandingStruts.cs. EngineDray.ogg.
// Runtime/CraneVehicle.cs, ShipCargo.cs (OfferLash), CaseLash.cs, DriveVoices.cs.
export default {
  name: "Dray",
  order: 8,
  ship: {
    work: "Heavy freight",
    profile:
      "M0 6H17L20 3 66 0 72 6H91L97 15 91 20H79V23H100V25H74V29H76V30H68V29H70V25H20V14H10V29H13V30H5V29H7V14H0Z M85 8H90L95 15H86Z M21 5H64V8H21Z",
  },
  since: "0067",
  changed: "0176",
  summary: "Dray is a heavy hauler with an overhead crane inside the hold.",
  action: "Use the crane to move cases or lift a parked trike.",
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
      body: "In the hold, free your hands and press E at the crane control. Use W A S D to move, Space to raise and Ctrl to lower. Hold F over a case to grab it. Flying solo, you can also pick up a parked trike from the ramp or hold. Centre the hook over its ring. At NO ROOM, move to clear deck. Hold F again at SET DOWN.",
      picture: {
        src: "/dray-deck.webp",
        alt: "Two vehicles parked under the overhead crane rail on Dray’s cargo deck.",
      },
    },
  ],
  drawing: {
    src: "/crane.svg",
    alt: "Lower the hook over a case, lift it clear and travel across the hold before lowering it.",
    caption:
      "A heavy case off centre makes the parked ship lean and slows manual turns. Keep it near the centre. As captain, aim at a case on the floor rails and press R at Lash down. The orange strap holds it in a crash. Press R again to undo it.",
  },
};
