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
  changed: "0367",
  keywords: [
    "satellites",
    "safety line",
    "spacewalk",
    "battery only",
    "misses home",
    "collision",
    "out of gas",
    "battery flat",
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
    // Runtime/FreightSatellite.cs (CatchTarget, WorkSatellite).
    ["Maximum catch distance", "1.2", "m"],
    ["Maximum relative speed to catch", "0.5", "m/s"],
    ["Radio draw", "12", "W"],
    ["Full battery in darkness", "60", "min"],
  ],
  hero: {
    src: "/0342-satellite.webp",
    alt: "Both solar panels spread out from the case in the pilot’s hand.",
  },
  sections: [
    {
      heading: "Take the case outside",
      body: `At the ship printer, choose Satellite.${recipe ? ` Bring ${recipe}.` : ""} In a friend’s game, use your own ship to print, collect and launch the satellite. Empty your hands to take the case. In orbit, step through the hatch. The line clips on automatically. Drift clear of the hull and stop gripping or hauling.`,
      picture: {
        src: "/heron-bench.webp",
        alt: "Heron’s printer sits at the right end of the wooden bench beside the helm.",
      },
    },
    {
      heading: "Open both panels",
      body: "Hold L (L3) until the left panel opens. Release and hold again for the right. Look for “Turns to the sun after release”. In sunlight, nitrogen jets turn the case once you let go. In shadow they rest. Compare Longest darkness with the hour a full battery lasts.",
      picture: {
        src: "/0361-panels.webp",
        alt: "Blue panels extend from both sides of the case above the clouds.",
      },
    },
    {
      // Runtime/FreightSatellite.cs (ReleaseHome, Tick), CrewSatellites.cs, SatelliteForecast.cs.
      heading: "Check the home link",
      keywords: ["guest", "standing home"],
      body: "Even as a guest, you link to the lowest-numbered home you own that’s still standing on this planet or moon. Check its name beside “Over” or “Misses”. The forecast looks up to two orbits ahead. If you see “Misses”, “Enters air”, “Hits ground” or a warning that the satellite will leave orbit, change your drift and check again.",
      picture: {
        src: "/0352-pass.webp",
        alt: "The forecast shows a 14.4-minute pass over Ridge Camp and 44.3 minutes of darkness. The panels supply 35 W against a 12 W draw.",
      },
    },
    {
      // Runtime/FreightSatellite.cs (Tick), ShipSatelliteSuit.cs (Bump), CrewSatellites.cs (Suit).
      heading: "Let go without recoil",
      keywords: ["push", "bump", "release"],
      body: "Press G (R3) once at “Let go”. The case keeps your velocity and you feel no kick. Back away to leave it on course. Bump it with your suit and you push each other apart, changing its orbit. A glancing blow can set it spinning. A suit strike leaves the panels intact.",
      picture: {
        src: "/0361-release.webp",
        alt: "The prompt shows “Turns to the sun after release” and “G Let go”.",
      },
    },
    {
      // Runtime/SatelliteModel.cs (Make, farCells), StarMap.cs (DrawSatelliteCard), Orbit.cs (Apsides).
      heading: "Follow the glint",
      keywords: ["solar leaves", "flicker"],
      body: "Look back as you fly away. In sunlight the grid of cells on each panel fades into a steadier glint. If you lose sight of it, press M and select the planet or moon to trace the dotted orbit. After a bump, compare Low and High on its card. Even if the line barely moves, these heights in kilometres can change. “Escape” means the satellite won’t circle back.",
      picture: {
        src: "/0362-glint.webp",
        alt: "Above the same curved horizon, two bright panels flank the case up close. Farther away the satellite is a sliver of light.",
      },
    },
    {
      // Runtime/PlaceMap.cs (DrawHomePacket), Satellite.cs (SilentSeconds, Transmitting).
      heading: "Check the first report",
      body: "Point to your home in Places. “Last pass” tells you how old the report is. “Satellite silent for” counts from the moment the last linked radio went quiet. You can still read the last report. If the launch warning says there’s no home on this planet or moon, the satellite has no home link.",
      picture: {
        src: "/0343-silent.webp",
        alt: "North Ridge has been silent for 7 minutes. Its last report came 18 minutes ago and shows 6.4 kWh left.",
      },
    },
    {
      // Runtime/Satellite.cs (Power, PanelFraction, Point).
      heading: "When the jets stop",
      body: "“Out of gas” means the case can no longer turn itself. If you see “Battery flat”, the jets and radio stay off until the panels supply more than 12 W. One intact panel gives half power. Lose both and the radio and jets run only until the battery empties.",
      picture: {
        src: "/0357-release.webp",
        alt: "One metre from the pilot, Satellite 1 shows 100% charge and 99% gas.",
      },
    },
    {
      // Runtime/ShipSatellite.cs (Sweep, closing speed normal to the hull), Satellite.cs (Power, Output).
      heading: "Why a satellite tumbles",
      body: "Your ship can knock even a friend’s satellite into deep space or down into the atmosphere. It’s lost on entering air or hitting the ground. An off-centre blow can start a tumble. Above 3° per second, the panels give just 10% of their sun-facing power. The jets can slow the spin and use up the tank doing it. They cannot restore the orbit. Clip a panel with the hull and it breaks off. A hit square on the open case at 50 m/s or more can also break the left panel.",
      picture: {
        src: "/0345-impact.webp",
        alt: "Before and after a ship strike above Vesper. Two blue solar panels flank the case before impact. Only one remains afterward.",
      },
    },
    {
      // Runtime/FreightSatellite.cs (SatelliteHands.Tick, WorkSatellite, CatchTarget, Follow, ReleaseSatellite).
      heading: "Catch and refill a satellite",
      keywords: ["Match satellite speed", "broken leaf"],
      body: "Catch a satellite if it tumbles or has used any gas. In a crew, only the host can do this. Drift clear of the hull on the safety line with empty hands. Stop gripping or hauling. Face the case and match its speed. At “Catch satellite”, press G (R3) to stop the spin. Open both panels if needed. Tap L (L3) to top up the nitrogen. Look for “Gas full”. Refilling leaves battery charge and panel damage unchanged. Check the forecast and press G (R3) to release. The home link stays the same.",
      picture: {
        src: "/0350-catch.webp",
        alt: "A satellite tumbles a metre away beside the open hatch. The prompt offers G to catch it.",
      },
    },
  ],
  drawing: {
    src: "/satellite.svg",
    alt: "Open the left panel, then the right, then check your drift and let go.",
    caption: "Release L or L3 between holds. Both panels must open fully before they supply power.",
  },
};
