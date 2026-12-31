import { builds } from "./builds";
import { entries } from "./entries";

const buildPictures: Record<string, [string, string]> = {
  "0453": ["getting-started", "/0453-quests.webp"],
  "0452": ["ores", "/0452-ore.webp"],
  "0451": ["getting-started", "/0451-iron.webp"],
  "0450": ["getting-started", "/oil-tank.webp"],
  "0449": ["first-flight", "/0413-continue.webp"],
  "0448": ["power-post", "/power-port-open.webp"],
  "0447": ["soil-press", "/0447-press.webp"],
  "0445": ["soil-hose", "/0445-rim.webp"],
  "0444": ["soil-hose", "/0444-iron.webp"],
  "0443": ["liquids", "/tripod-oil.webp"],
  "0442": ["soil-hose", "/dig-pit.webp"],
  "0439": ["soil-hose", "/dig-pit.webp"],
  "0438": ["first-flight", "/0435-quests.webp"],
  "0437": ["getting-started", "/0437-copper.webp"],
  "0435": ["getting-started", "/home-lived-hearth.webp"],
  "0434": ["first-flight", "/0435-quests.webp"],
  "0432": ["getting-started", "/home-lived-hearth.webp"],
  "0431": ["ores", "/0431-ore.webp"],
  "0430": ["getting-started", "/hose-iron.webp"],
  "0429": ["first-flight", "/swift.webp"],
  "0428": ["getting-started", "/0413-menu.webp"],
  "0427": ["first-flight", "/0435-quests.webp"],
  "0425": ["swift", "/0420-steps.webp"],
  "0424": ["soil-hose", "/dig-tunnel.webp"],
  "0421": ["first-flight", "/swift.webp"],
};

export function buildPicture(number: string) {
  const choice = buildPictures[number];
  if (!choice) return;
  const [id, src] = choice;
  return entries[id].sections.find((section) => section.picture.src === src)?.picture;
}

// Pick the picture of the action when the entry cover shows something else.
const illustrations: [string, string, string?][] = [
  ["Your visor follows", "getting-started", "/0453-quests.webp"],
  ["Ore shows its name", "ores", "/0452-ore.webp"],
  ["First iron marks", "getting-started", "/0451-iron.webp"],
  ["The multi-tool ring now shows only", "multi-tool", "/tool-ring.webp"],
  ["After the hand lamp", "getting-started", "/oil-tank.webp"],
  [
    "On Apple silicon Macs, a light circles while Continue loads",
    "first-flight",
    "/0413-continue.webp",
  ],
  ["The Almanac explains pit lighting", "power-post", "/power-port-open.webp"],
  ["The Builder and Almanac show", "soil-press", "/0447-press.webp"],
  ["Your work light", "soil-hose", "/0445-rim.webp"],
  ["Swift stays plugged in", "power-post", "/power-port-open.webp"],
  ["Iron bands stay visible", "soil-hose", "/0444-iron.webp"],
  ["The oil canister card", "liquids", "/tripod-oil.webp"],
  ["You no longer see through the rim of the first iron pit", "soil-hose", "/dig-pit.webp"],
  ["Completed quests", "first-flight", "/0435-quests.webp"],
  ["A light to carry", "getting-started", "/0437-copper.webp"],
  ["First steel remembers", "first-flight", "/0435-quests.webp"],
  ["Pickup messages wait", "first-flight", "/0435-quests.webp"],
  ["You no longer fall through the far wall of the first iron pit", "soil-hose", "/dig-pit.webp"],
  ["Power the furnace counts", "getting-started", "/home-lived-hearth.webp"],
  ["Ore markers and distances", "ores", "/0431-ore.webp"],
  ["First iron shows", "getting-started", "/hose-iron.webp"],
  ["The furnace quest", "getting-started", "/home-lived-hearth.webp"],
  ["Switching between parked ships", "first-flight", "/swift.webp"],
  ["New journeys skip the long pause", "getting-started", "/0413-menu.webp"],
  ["Blocked landing pads", "pad", "/home-robots-charging.webp"],
  ["The quest list now names", "getting-started", "/oil-canister.webp"],
  ["Stepping out of the Swift", "swift", "/0420-steps.webp"],
  ["Looking around in trenches", "soil-hose", "/dig-tunnel.webp"],
  ["Walk into the Swift", "swift", "/0420-steps.webp"],
  ["Hold Touchpad", "first-flight", "/0418-touchpad.webp"],
  ["Paused flight hints", "first-flight", "/0417-pause.webp"],
  ['"Joining your crew"', "first-flight", "/join-mega-server.webp"],
  ["Shorter hints in settings", "furnace", "/0417-furnace.webp"],
  ["Placement prompts", "home", "/tool-builder.webp"],
  ["Quests guide building", "getting-started", "/home-lived-hearth.webp"],
  ["Open Attributes", "first-flight", "/0414-attributes.webp"],
  ["Printers show what you need", "furnace", "/large-printer.webp"],
  ["See your flight beside Continue", "first-flight", "/0413-continue.webp"],
  ["First iron and First steel", "getting-started", "/hose-iron.webp"],
  ["Quests guides", "first-flight", "/0435-quests.webp"],
  ["Open Quests", "first-flight", "/0435-quests.webp"],
  ["Loading animals", "getting-started", "/0413-menu.webp"],
  ["Switch on terrain radar", "first-flight", "/terrain-radar.webp"],
  ["The furnace is electric", "furnace"],
  ["The flight guide explains aimed digging", "soil-hose", "/dig-tunnel.webp"],
  ["The main menu", "getting-started", "/0413-menu.webp"],
  ["Point at a Builder part", "home", "/0406-wheel.webp"],
  ["The Builder ring", "home", "/0406-wheel.webp"],
  ["Walk out of Swift", "swift", "/start-door.webp"],
  ["Mine loose ore", "multi-tool", "/claw-hand-dig.webp"],
  ["Maps show", "places", "/0393-globe.webp"],
  ["Map spots", "places", "/0394-ground.webp"],
  ["Marked places", "places", "/0393-globe.webp"],
  ["The Almanac hint", "first-flight", "/tool-scanner.webp"],
  ["The cabin suit card", "first-flight", "/start-suit.webp"],
  ["See furnace progress", "furnace", "/0417-furnace.webp"],
  ["On foot, the map", "places", "/0394-ground.webp"],
  ["Ground map labels", "places", "/0394-ground.webp"],
  ["On foot, Circle", "places", "/0394-ground.webp"],
  ["The map pointer", "places", "/0394-ground.webp"],
  ["Report notes", "first-flight", "/0379-report.webp"],
  ["Choose a controller button", "first-flight", "/terrain-radar.webp"],
  ["The field suit card", "first-flight", "/start-suit.webp"],
  ["Click a globe", "places", "/0393-globe.webp"],
  ["Place Foldray nests", "foldray", "/0368-family.webp"],
  ["Hear from your ship if the tripod", "tripod-drill"],
  ["See Ribbon Sedge", "vesper-plants", "/sedge-case.webp"],
  ["Watch oil climb", "turnstone", "/oil-canister.webp"],
  ["Follow WELL", "wells"],
  ["Follow the printer", "furnace", "/0346-print.webp"],
  ["Place a robot charger", "charger"],
];

// Prefer new things to do, across different subjects. Keep the full log below.
const days = Map.groupBy(
  builds.filter((b) => b.changes.length),
  (b) => b.date,
);
export const updates = Array.from(days, ([date, group]) => {
  const notes = group
    .flatMap(({ number, changes }) =>
      changes.map(({ text, ids }) => {
        const choice = illustrations.find(([start]) => text.startsWith(start));
        const id = choice?.[1] ?? ids[0];
        const entry = entries[id];
        const picture =
          entry?.sections.find((s) => s.picture.src === choice?.[2])?.picture ?? entry?.hero;
        const action =
          /^(Click|Place|Fly|Build|Grow|Plant|Meet|Watch|Explore|Warp|Make|Ride|Drive|Use|Take|Feed|Land|Dig|See|Hear|Call|Print|Climb|Scan|Start|Carry|Follow|Open)\b/.test(
            text,
          );
        return { number, text, id, picture, score: Number(action) * 2 + Number(!!picture) };
      }),
    )
    .sort((a, b) => b.score - a.score);
  const seen = new Set<string>();
  const picks = notes
    .filter(({ id, text }) => {
      const subject = id ?? text;
      if (seen.has(subject)) return false;
      seen.add(subject);
      return true;
    })
    .slice(0, 6);
  if (picks.length === 1 && notes.length > 1) picks.push(notes[1]);
  return {
    date,
    title: date
      ? new Date(date).toLocaleDateString("en-GB", {
          day: "numeric",
          month: "long",
          year: "numeric",
          timeZone: "UTC",
        })
      : "Date unavailable",
    picks,
  };
}).slice(0, 3);
