import { builds } from "./builds";
import { entries } from "./entries";

// Pick the picture of the action when the entry cover shows something else.
const illustrations: [string, string, string?][] = [
  ["The Builder ring", "home", "/0403-ring.webp"],
  ["See furnace progress", "furnace", "/0394-batch.webp"],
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
