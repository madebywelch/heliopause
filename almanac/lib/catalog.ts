import { z } from "zod";
import { omitted } from "./game";

const text = z.string().trim().min(1);
const build = z.string().regex(/^\d{4}$/);
const picture = z.strictObject({ src: z.string().regex(/^\/[a-z0-9-]+\.webp$/), alt: text });
const entry = z
  .strictObject({
    name: text,
    keywords: z.array(text).optional(),
    order: z.number().optional(),
    ship: z.strictObject({ work: text, profile: text }).optional(),
    summary: text,
    action: text,
    facts: z
      .array(z.union([z.tuple([text, text, text]), z.custom<typeof omitted>((v) => v === omitted)]))
      .min(1)
      .transform((rows) => rows.filter((row) => row !== omitted)),
    hero: picture,
    sections: z
      .array(
        z.strictObject({ heading: text, body: text, picture, keywords: z.array(text).optional() }),
      )
      .min(2),
    // Worlds and the system are drawn from the numbers of the game instead.
    drawing: z
      .strictObject({
        src: z.string().regex(/^\/[a-z0-9-]+\.svg$/),
        alt: text,
        caption: text,
      })
      .optional(),
    related: z.array(text).min(1),
    since: build,
    changed: build,
  })
  .refine((e) => e.changed >= e.since, "Change predates introduction");
export type Entry = z.infer<typeof entry> & { kind: string };

export function catalog(content: Record<string, unknown>) {
  const data = z.record(z.string().regex(/^[a-z0-9-]+\/[a-z0-9-]+$/), entry).parse(content);
  const entries: Record<string, Entry> = {};
  const sorted = Object.entries(data).sort(
    ([, a], [, b]) => (a.order ?? Infinity) - (b.order ?? Infinity),
  );
  for (const [path, value] of sorted) {
    const [kind, id] = path.split("/");
    if (kind === "ship" && !value.ship) throw Error(`${path}: missing ship profile`);
    if (Object.hasOwn(entries, id)) throw Error(`${path}: duplicate entry id ${id}`);
    entries[id] = {
      ...value,
      keywords: [
        ...(value.ship ? [value.ship.work] : []),
        ...(value.keywords ?? []),
        ...value.sections.flatMap((s) => s.keywords ?? []),
      ],
      kind: kind[0].toUpperCase() + kind.slice(1),
    };
  }
  for (const [id, e] of Object.entries(entries)) {
    for (const link of e.related) {
      if (link === id || !Object.hasOwn(entries, link))
        throw Error(`${id}: invalid related entry ${link}`);
      const reverse = entries[link].related;
      if (!reverse.includes(id)) reverse.push(id);
    }
  }
  return entries;
}
