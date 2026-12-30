import { materials, prints } from "../../lib/ores";

const parts = prints.find((row) => row.name === "Satellite")?.cost;
const recipe = parts
  ? new Intl.ListFormat("en").format(
      parts.map(([id, count]) => `${count} ${materials[id].toLowerCase()}`),
    )
  : null;

// Tracking shipped in 0337. Runtime/Substance.cs (Items, Print), Crafting.cs (TakeBox),
// Spacewalk.cs (Line.Clip), FreightSatellite.cs (SatelliteHands, WorkSatellite, ReleaseSatellite),
// SatelliteForecast.cs (Finish), Satellite.cs (Capacity, Radio, Tank, Readout).
export default {
  name: "Satellite",
  since: "0337",
  changed: "0345",
  keywords: [
    "satellites",
    "safety line",
    "spacewalk",
    "battery only",
    "misses home",
    "collision",
    "broken solar leaf",
  ],
  related: ["places", "ores", "home", "heron", "furnace"],
  summary: "A satellite is a solar-powered radio that reports on your home as it passes overhead.",
  action: "Print one aboard your ship and launch it by hand from the safety line in orbit.",
  facts: [
    ["Mass", "20", "kg"],
    ["Print time at full power", "60", "s"],
    ["Print energy", "0.75", "kWh"],
    ["Nitrogen for pointing", "20", "g"],
    ["Radio draw", "12", "W"],
    ["Full battery in darkness", "60", "min"],
    ["Push speed", "0.25 to 3", "m/s"],
  ],
  hero: {
    src: "/0342-satellite.webp",
    alt: "Both solar panels spread out from the case in the pilot’s hand.",
  },
  sections: [
    {
      heading: "Take the case outside",
      body: `At the ship printer, choose Satellite.${recipe ? ` Bring ${recipe}.` : ""} Only the captain can print, collect and launch it. Empty your hands to take the case. In orbit, step through the hatch. The line clips on automatically. Drift clear of the hull and stop gripping or hauling.`,
      picture: {
        src: "/heron-bench.webp",
        alt: "Heron’s printer sits at the right end of the wooden bench beside the helm.",
      },
    },
    {
      heading: "Open both panels",
      body: "Hold L (L3) until the left panel opens. Release and hold again for the right. After release, short bursts of gas turn the case toward the sun. In shadow the jets rest. One working panel supplies half power. Lose both and the battery cannot recharge. The radio and jets can still run on battery. A flat battery stops the jets and radio until the panels supply more than 12 W. Compare Longest darkness with the hour a full battery lasts.",
      picture: {
        src: "/0342-forecast.webp",
        alt: "The panels supply 35 W against a 12 W draw. The longest stretch in shadow is 44.3 minutes.",
      },
    },
    {
      heading: "Launch over your world",
      body: "Look where you want the case to go. Check the next two orbits for a pass over home. If you see “Misses home”, change your aim and check again. Hold G (R3) to build speed and release to launch. Look for the satellite number, charge and gas remaining. After a hit the jets can slow a tumble but cannot restore the orbit. A hard hit can empty the tank. Match speed with a tumbling case and press G (R3) within reach to steady it by hand.",
      picture: {
        src: "/0338-satellite.webp",
        alt: "Satellite 1 circles Vesper at 145 km with a full battery.",
      },
    },
    {
      // Runtime/PlaceMap.cs (DrawHomePacket), Satellite.cs (SilentSeconds, Transmitting).
      heading: "Check the first report",
      body: "Press M and select the world to trace the dotted orbit. Point to your home in Places. “Last pass” tells you how old the report is. “Satellite silent for” counts from the moment the last linked radio went quiet. You can still read the last report. “No home on this world” at launch means the satellite has no home link.",
      picture: {
        src: "/0343-silent.webp",
        alt: "North Ridge has been silent for 7 minutes. Its last report came 18 minutes ago and shows 6.4 kWh left.",
      },
    },
    {
      // Runtime/ShipSatellite.cs (Sweep, closing speed normal to the hull), Satellite.cs (Power, Output).
      heading: "Why a satellite tumbles",
      body: "If your ship hits the case, the satellite tumbles into a new orbit. Press M and select the world to check whether the dotted path still crosses home. While tumbling, two open panels produce 10% of the power they would facing the sun. At 8 m/s or more straight into the hull, one open panel breaks off, leaving just 5%.",
      picture: {
        src: "/0345-impact.webp",
        alt: "Before and after a ship strike above Vesper. Two blue solar panels flank the case before impact. Only one remains afterward.",
      },
    },
  ],
  drawing: {
    src: "/satellite.svg",
    alt: "Open the left panel, then the right, then aim and release the case.",
    caption: "Release L or L3 between holds. Both panels must open fully before they supply power.",
  },
};
