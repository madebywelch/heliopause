import { z } from "zod";

const text = z.string().trim().min(1);
const build = z.string().regex(/^\d{4}$/);
const picture = z.strictObject({ src: z.string().regex(/^\/[a-z0-9-]+\.webp$/), alt: text });
const entry = z
  .strictObject({
    name: text,
    kind: z.enum(["World", "Ship", "System"]),
    summary: text,
    action: text,
    facts: z.array(z.tuple([text, text, text])).min(1),
    hero: picture,
    sections: z.array(z.strictObject({ heading: text, body: text, picture })).min(2),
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
export type Entry = z.infer<typeof entry>;
export function catalog(data: Record<string, unknown>) {
  const entries = z.record(z.string().regex(/^[a-z0-9-]+$/), entry).parse(data);
  for (const [id, e] of Object.entries(entries)) {
    for (const link of e.related)
      if (link === id || !Object.hasOwn(entries, link))
        throw Error(`${id}: invalid related entry ${link}`);
  }
  return entries;
}
