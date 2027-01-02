import { z } from "zod";
import { hours, temperatures, worldNames, worldRows } from "../app/drawings";
import { columns, comparison } from "../app/fleet";
import {
  breathing,
  dangers,
  friends,
  groups,
  refresh,
  replaceSave,
  requirements,
  shotReview,
  suitRows,
} from "../app/guide";
import { parts, printerCosts } from "../app/kinds/material";
import { indexWords } from "../ask/search";
import { builds, latest } from "./builds";
import { entries } from "./entries";
import { lumpKg, materials, oreName, ores, planets, recipes } from "./ores";
import { windowsAndLinux } from "./platforms.mjs";
import { deeds, label } from "./start";

const text = z
  .string()
  .min(1)
  .regex(/^(?!.*<\/?[a-z][^>]*>)/is);
const key = z.string().regex(/^[a-z0-9-]+$/);
const build = z.string().regex(/^\d{4}$/);
const picture = z.object({ src: z.string().regex(/^[a-z0-9-]+\.webp$/), alt: text });
const table = z
  .object({
    columns: z.array(text).min(2),
    rows: z.array(z.array(text.or(z.literal("")))).min(1),
  })
  .refine(
    ({ columns, rows }) => rows.every((row) => row.length === columns.length),
    "Missing table cells",
  );
const section = z.object({
  id: key,
  heading: text,
  text,
  picture: picture.optional(),
  table: table.optional(),
});
export const format = z.object({
  format: z.literal(1),
  build,
  entries: z
    .array(
      z.object({
        id: key,
        kind: text,
        name: text,
        names: z.array(text),
        summary: text,
        action: text,
        facts: z.array(z.tuple([text, text, text])),
        hero: picture,
        sections: z
          .array(section)
          .refine(
            (rows) => new Set(rows.map((row) => row.id)).size === rows.length,
            "Duplicate section id",
          ),
        links: z.array(key),
        since: build,
        changed: build,
      }),
    )
    .min(1),
  words: z
    .record(z.string(), z.array(z.tuple([key, key.or(z.literal("")), z.number().positive()])))
    .optional(),
});

function image({ src, alt }: z.infer<typeof picture>) {
  return { src: src.slice(1), alt };
}

export function almanac() {
  const pages = Object.entries(entries).map(([id, e]) => ({
    id,
    kind: e.kind,
    name: e.name,
    names: e.keywords ?? [],
    summary: e.summary,
    action: e.action,
    facts: e.facts,
    hero: image(e.hero),
    sections: [
      ...e.sections.map(({ heading, body, picture, keywords }) => ({
        keywords,
        id: heading
          .toLowerCase()
          .replaceAll(/[’']/g, "")
          .replace(/[^a-z0-9]+/g, "-")
          .replace(/^-|-$/g, ""),
        heading,
        text: body,
        picture: image(picture),
      })),
      ...tables(id),
      ...(e.drawing
        ? [
            {
              id: "drawing",
              heading: e.drawing.alt,
              text: e.drawing.caption,
              picture: { src: `drawing-${e.drawing.src.slice(1, -4)}.webp`, alt: e.drawing.alt },
            },
          ]
        : []),
    ],
    links: e.related,
    since: e.since,
    changed: latest(id),
  }));
  return format.parse({
    format: 1,
    build: builds[0].number,
    entries: pages,
    words: indexWords(pages),
  });
}

function tables(id: string) {
  const result: z.infer<typeof section>[] = [];
  function add(id: string, heading: string, rows: string[]) {
    if (rows.length) result.push({ id, heading, text: rows.join("\n") });
  }
  // Keep the original lines for search and readers that only know section.text.
  function grid(
    id: string,
    heading: string,
    columns: string[],
    rows: string[][],
    line: (cells: string[]) => string = ([name, value]) => `${name}: ${value}`,
  ) {
    if (rows.length)
      result.push({ id, heading, text: rows.map(line).join("\n"), table: { columns, rows } });
  }
  function labelled([name, ...values]: string[], labels: readonly string[]) {
    return [name, ...values.flatMap((value, i) => (value ? [`${labels[i]} ${value}`] : []))].join(
      " · ",
    );
  }
  // The same comparison appears on every ship. Index it once on the starting ship.
  if (id === "swift")
    grid(
      "ships",
      "Ship comparison",
      ["Ship", ...columns],
      comparison(entries).map((s) => [s.name, ...s.cells.map((cell) => cell ?? "")]),
      (cells) => labelled(cells, columns),
    );
  if (id === "system")
    grid(
      "compare",
      "The three planets and Rime compared",
      ["Measure", ...worldNames],
      worldRows().map((r) => [r.label, ...r.values]),
      (cells) => labelled(cells, worldNames),
    );
  if (entries[id].kind === "World")
    grid(
      "temperature",
      "Sea level temperature",
      ["Place", ...hours],
      temperatures(id).map((r) => [r.place, ...r.values]),
      (cells) => labelled(cells, hours),
    );
  if (id === "first-flight") {
    add("review", "Take a picture", [shotReview]);
    add("refresh", "Match the screen", [refresh]);
    add(
      "install",
      windowsAndLinux ? "Windows and Linux requirements" : "Windows and Mac requirements",
      [requirements],
    );
    add("replace-save", "Replace a saved flight", [replaceSave]);
    add("friends", "Play with friends", [friends.network, friends.host, friends.join]);
    grid(
      "air",
      "Breathing without a visor",
      ["Place", "Can you breathe?"],
      [...breathing.map((w) => [w.name, w.answer]), ["Space", "No"]],
    );
    grid(
      "suits",
      "Suits",
      ["Suit", "Air and temperature range"],
      suitRows.map((s) => [s.name, s.range]),
    );
    grid(
      "dangers",
      "What goes wrong, and what helps",
      ["Danger", "What happens", "What helps"],
      dangers,
      (cells) => cells.join(" "),
    );
    for (const [place, title] of groups)
      grid(
        `keys-${place.toLowerCase()}`,
        `Keys: ${title}`,
        ["Key", "Action"],
        deeds.filter((d) => d.place === place).map((d) => [label(d.key), d.title]),
      );
  }
  if (id === "ores") {
    grid(
      "all-ores",
      "Ore locations and uses",
      ["Ore", ...planets, "Mark", "Makes"],
      ores.map((o) => [
        o.name,
        ...planets.map((_, i) => o.worlds[i] ?? ""),
        o.mark ?? "",
        o.makes.join(" · "),
      ]),
      ([name, ...cells]) =>
        [
          labelled([name, ...cells.slice(0, planets.length)], planets),
          cells[planets.length],
          cells[planets.length + 1],
        ]
          .filter(Boolean)
          .join(" · "),
    );
    const weight = lumpKg;
    if (weight)
      grid(
        "recipes",
        `Furnace recipes for a ${weight} kg lump of good ore`,
        ["Material", "Ingredients", "Yield"],
        recipes.map((r) => [
          materials[r.makes],
          [`1 lump ${oreName(r.main)}`, ...parts(weight, r)].join(" + "),
          `${r.bars} bars`,
        ]),
        ([name, inputs, yieldText]) => `${name}: ${inputs} → ${yieldText}`,
      );
    grid(
      "printer",
      "Printer costs",
      ["Item", "Cost"],
      printerCosts.map((p) => [p.name, p.cost]),
    );
  }
  return result;
}
