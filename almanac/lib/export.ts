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
import { deeds, label } from "./start";

const text = z
  .string()
  .min(1)
  .regex(/^(?!.*<\/?[a-z][^>]*>)/is);
const key = z.string().regex(/^[a-z0-9-]+$/);
const build = z.string().regex(/^\d{4}$/);
const picture = z.object({ src: z.string().regex(/^[a-z0-9-]+\.webp$/), alt: text });
const section = z.object({ id: key, heading: text, text, picture: picture.optional() });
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
      ...(e.drawing ? [{ id: "drawing", heading: e.drawing.alt, text: e.drawing.caption }] : []),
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
  function row(name: string, labels: string[], values: (string | undefined)[]) {
    return [name, ...values.flatMap((value, i) => (value ? [`${labels[i]} ${value}`] : []))].join(
      " · ",
    );
  }
  // The same comparison appears on every ship. Index it once on the starting ship.
  if (id === "swift")
    add(
      "ships",
      "Ship comparison",
      comparison(entries).map((s) => row(s.name, columns, s.cells)),
    );
  if (id === "system")
    add(
      "compare",
      "The four worlds compared",
      worldRows().map((r) => row(r.label, worldNames, r.values)),
    );
  if (entries[id].kind === "World")
    add(
      "temperature",
      "Sea level temperature",
      temperatures(id).map((r) => row(r.place, hours, r.values)),
    );
  if (id === "first-flight") {
    add("review", "Take a picture", [shotReview]);
    add("refresh", "Match the screen", [refresh]);
    add("install", "Windows and Mac requirements", [requirements]);
    add("replace-save", "Replace a saved flight", [replaceSave]);
    add("friends", "Play with friends", [friends.network, friends.host, friends.join]);
    add("air", "Breathing without a visor", [
      ...breathing.map((w) => `${w.name}: ${w.answer}`),
      "Space: No",
    ]);
    add(
      "suits",
      "Suits",
      suitRows.map((s) => `${s.name}: ${s.range}`),
    );
    add(
      "dangers",
      "What goes wrong, and what helps",
      dangers.map((d) => d.join(" ")),
    );
    for (const [place, title] of groups)
      add(
        `keys-${place.toLowerCase()}`,
        `Keys: ${title}`,
        deeds.filter((d) => d.place === place).map((d) => `${label(d.key)}: ${d.title}`),
      );
  }
  if (id === "ores") {
    add(
      "all-ores",
      "Ore locations and uses",
      ores.map((o) =>
        [row(o.name, [...planets], o.worlds), o.mark, ...o.makes].filter(Boolean).join(" · "),
      ),
    );
    const weight = lumpKg;
    if (weight)
      add(
        "recipes",
        `Furnace recipes for a ${weight} kg lump of good ore`,
        recipes.map(
          (r) =>
            `${materials[r.makes]}: ${[`1 lump ${oreName(r.main)}`, ...parts(weight, r)].join(" + ")} → ${r.bars} bars`,
        ),
      );
    add(
      "printer",
      "Printer costs",
      printerCosts.map((p) => `${p.name}: ${p.cost}`),
    );
  }
  return result;
}
