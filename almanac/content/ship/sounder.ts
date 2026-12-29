import { shipFacts } from "../../lib/ships";

// Runtime/ShipType.cs, ShipMass.cs, CargoRamp.cs, SternGate.cs, Expedition.cs and LandingStruts.cs.
// The freight release introduced Sounder in 0015.
export default {
  name: "Sounder",
  order: 7,
  ship: {
    work: "Vehicle runs",
    profile:
      "M0 3H37L44 0 80 3 94 8 100 15 95 20 82 23H79L82 29H84V30H76V29H78L75 23H32L29 29H31V30H23V29H25L28 23H0Z M82 6L91 9 96 14H85Z M4 7H34V11H4Z",
  },
  since: "0015",
  changed: "0185",
  summary: "Sounder is a legacy freighter with a vehicle hold behind the engine room.",
  action: "Drive a trike down the stern ramp to reach a pickup beyond the landing site.",
  facts: [...shipFacts("Sounder"), ["Cargo", "Open", "hold"]],
  related: ["kestrel", "dray", "freight"],
  hero: { src: "/sounder.webp", alt: "Sounder with its long freight hold in low sunlight." },
  sections: [
    {
      heading: "Leave room behind you",
      body: "Sounder has Kestrel’s main thrust and a heavier hull. Freight sits aft and slows turns. Brake early with H, level with R and lower the gear with L below 70 m/s. Hold C to land with flat ground behind the stern.",
      picture: {
        src: "/sounder-helm.webp",
        alt: "Looking forward from Sounder’s helm across the flight displays.",
      },
    },
    {
      heading: "Roll out",
      body: "Press F and walk aft through engineering. Open the bulkhead with E and shut it behind you to keep air in the engine room. Facing the stern, use the control on your left. Wait for the end of the ramp to touch down. Drive a heavy vehicle to one side of the hold and the parked ship leans that way. In orbit the same control first lets the air out of the hold, then lowers the ramp for a spacewalk.",
      picture: {
        src: "/sounder-hold.webp",
        alt: "A trike on Sounder’s cargo deck, seen from the stern.",
      },
    },
  ],
  drawing: {
    src: "/hold.svg",
    alt: "The engine room separates the forward cabin from the hold and stern ramp.",
    caption:
      "Sounder has no rated load in kilograms. The weight of every case and vehicle still slows acceleration.",
  },
};
