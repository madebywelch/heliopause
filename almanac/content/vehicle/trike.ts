import { trike, trikeFacts } from "../../lib/vehicles";
// lib/vehicles.ts reads VehicleSpec.cs and FuelCell.cs. One charged cell: Vehicle.cs, Strength. Water: TrikeFlood.cs.
// The case rides along with the one who carries it: Vehicle.cs, ShowFreight. Use: docs/flight-guide.md. Straps: ShipCargo.cs.
export default {
  name: "Cargo trike",
  since: "0021",
  // Runtime/CrewStay.cs restores charge by cell ID, even for cells on loan.
  changed: "0242",
  keywords: [
    "bike",
    "motorbike",
    "three-wheeler",
    "vehicle",
    "ride",
    "flat battery",
    "drowned",
    "flooded",
    "stuck",
  ],
  related: ["drover", "dray", "freight", "cell-dock"],
  summary:
    "The cargo trike is an open three-wheeler in Dray’s hold with one saddle and a rack for one case.",
  action: "Aim at it and press F to ride down the ramp and back with a case.",
  facts: trikeFacts,
  hero: {
    src: "/trike.webp",
    alt: "The cargo trike, with one wheel in front and two behind, on the orange rippled sand of Ochre in low sun.",
  },
  sections: [
    {
      heading: "One case on the rack",
      body: "Walk up with a case in your hands and press F. The case locks onto the rack behind you. Stop and press F again to step off with it in your hands. The trike is faster than the Drover. The Drover takes two cases and keeps them when you step off. Back in Dray, aim at the parked trike and press L with a cargo strap in your pack. A loose trike can roll over in a crash.",
      picture: {
        src: "/trike-case.webp",
        alt: "A rider in a brown suit on the trike in fresh snow, seen from behind. One case sits on the rack and an air hose runs to the suit.",
      },
    },
    {
      heading: "Power and air",
      body: "Press I to start the motor. The screen between the bars shows the way back, your air and both fuel cells. One charged cell still drives the trike at about two thirds of its speed. With none, W and S push it at walking pace. Park near the reel in the hold, step off and press R to charge the cells and fill the air tank. When the crew restarts, the host’s cells return to their original slots with their remaining charge, even if a guest borrowed them. Far from the ship, carry a full cell out and press E at an empty drawer.",
      picture: {
        src: "/trike-seat.webp",
        alt: "The rider’s view: two gloves on the bars and a small screen with an arrow, 55 m to the ramp, air and cells at 100%.",
      },
    },
  ],
  drawing: trike
    ? {
        src: "/trike-ford.svg",
        alt: "The trike stands in water. Below a line above the wheels the motors stay dry, above it they fill.",
        caption: `Water up to ${Math.round(trike.ford * 100)} cm does no harm. Deeper, the motors fill and stop. Push the trike out with W and S. If it drowned, let it drain, press R and stay close while it dries. Too deep to reach? Press R at the ramp switch to winch it home.`,
      }
    : undefined,
};
