import { drover, droverFacts } from "../../lib/vehicles";
// lib/vehicles.ts reads VehicleSpec.cs and FuelCell.cs. Ditches and rock faces: VehicleDrive.cs, Support, and VehicleGrip.cs.
// Tools/Tests/Vehicles/RoverDrive.cs, Trench: a ditch 44 to 60 cm wide and 55 cm deep. Use and cases: docs/flight-guide.md.
export default {
  name: "Drover",
  since: "0051",
  changed: "0183",
  keywords: ["car", "rover", "buggy", "four-wheeler", "vehicle", "drive", "stuck", "rolled over"],
  related: ["sounder", "dray", "freight", "cell-dock"],
  summary:
    "The Drover is an open four-wheeler with one seat and a bed for two cases, carried in the holds of Sounder and Dray.",
  action: "Aim at it and press F to drive down the ramp and fetch what lies too far to walk.",
  facts: droverFacts,
  hero: {
    src: "/drover.webp",
    alt: "A Drover with four big wheels and a tall roll bar stands beside a trike on the pale sand of Ochre.",
  },
  sections: [
    {
      heading: "Over ditches and ridges",
      body: "All four wheels drive. When one hangs over a narrow ditch, the others pull the Drover across. It climbs low, rocky ridges too. A steep side slope can still roll it over: press F to climb out, then aim at it and press F to heave it back onto its wheels.",
      picture: {
        src: "/drover-seat.webp",
        alt: "The driver’s view: two gloves on the wheel, a small screen behind it and dunes ahead.",
      },
    },
    {
      heading: "Two cases on the bed",
      body: "With a case in your hands, aim at the Drover and press E to strap it down. Fetch the second the same way. They stay strapped when you step off. A loaded Drover pulls away more slowly and swings wider in a corner. Back in the hold, press R to charge its cells and fill its air.",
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
