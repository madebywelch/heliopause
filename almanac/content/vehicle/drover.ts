import { drover, droverFacts } from "../../lib/vehicles";
// lib/vehicles.ts reads VehicleSpec.cs and FuelCell.cs. Ditches and rock faces: VehicleDrive.cs, Support, and VehicleGrip.cs.
// Tools/Tests/Vehicles/RoverDrive.cs, Trench: a ditch 44 to 60 cm wide and 55 cm deep. Use and cases: docs/flight-guide.md.
export default {
  name: "Drover",
  since: "0051",
  // Runtime/CrewStay.cs restores charge by cell ID, even for cells on loan.
  changed: "0299",
  keywords: ["car", "rover", "buggy", "four-wheeler", "vehicle", "drive", "stuck", "rolled over"],
  related: ["cellarer", "dray", "freight", "cell-dock"],
  summary:
    "The Drover is an open four-wheeler with one seat and a bed for two cases. It rides in Dray’s hold.",
  action: "Aim at it and press F to drive down the ramp and fetch what lies too far to walk.",
  facts: droverFacts,
  hero: {
    src: "/drover.webp",
    alt: "A Drover with four big wheels and a tall roll bar stands beside a trike on the pale sand of Ochre.",
  },
  sections: [
    {
      heading: "Over ditches and ridges",
      keywords: ["flip rover", "upside down"],
      body: "All four wheels drive. When one hangs over a narrow ditch, the others pull the Drover across. It climbs low, rocky ridges too. A steep side slope can still roll it over: press F to climb out, then aim at it and press F to heave it back onto its wheels.",
      picture: {
        src: "/drover-seat.webp",
        alt: "The driver’s view: two gloves on the wheel, a small screen behind it and dunes ahead.",
      },
    },
    // Runtime/ShipCargo.cs, OpenHold.cs, VehicleRoll.cs and VehicleLash.cs.
    {
      // Runtime/VehicleDrive.cs, DrayRamp.cs, TrikeFilling.cs and KeeperCase.cs.
      heading: "Back in the hold",
      body: "Reverse down Dray’s steep ramp. To return, line up nose first and drive straight up. The Drover slows automatically at the lip. Park near a hose reel in the hold and press R to charge the cells and fill the air tank. Leave the hose connected to recharge a sealed Cellarer bed, even when the cells are full. When the crew restarts, the host’s cells return to their original slots with their remaining charge, even if a guest borrowed them. A hard sideways impact can roll a loose Drover over. After each drive, the host can aim at the parked Drover and press L with a cargo strap in their pack. Look for four orange bands.",
      picture: {
        src: "/dray-vehicles.webp",
        alt: "Orange straps hold a Drover and a trike to the rails in Dray’s deck.",
      },
    },
    {
      // Runtime/CourierManifest.cs (AttachBed), VehicleBed.cs (Stow), ShipCargo.cs (Offer), KeeperTray.cs and KeeperTransport.cs.
      heading: "Two small cases or one bed case",
      body: "With a case in your hands, aim at the Drover and press E to strap it down. Repeat for a second small case. A wide bed case takes both straps and stays centred when Dray’s crane lifts the Drover. For sealed Cellarers, free both straps and press E at the case by the burrow. Look through the window behind the seat to check both sleeping Cellarers. At home, press Shift+E at a sand bed to unload. A loaded Drover pulls away more slowly and swings wider in a corner.",
      picture: {
        src: "/drover-bed.webp",
        alt: "Two cases strapped side by side on the bed behind the Drover’s roll bar.",
      },
    },
  ],
  drawing: drover
    ? {
        src: "/drover-wheels.svg",
        alt: "With one wheel over a ditch half a metre wide the others keep driving. A steep rock lower than the hub is passed, a higher one stops the wheel.",
        caption: `One wheel can hang over a ditch about half a metre wide. A steep rock face stops the Drover once it is higher than the hub, ${Math.round(drover.hub * 100)} cm above the ground.`,
      }
    : undefined,
};
