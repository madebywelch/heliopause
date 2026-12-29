import { catalog } from "./catalog";
import { content } from "./discovered";

export const entries = catalog(content);
export const builds = [...new Set(Object.values(entries).flatMap((e) => [e.since, e.changed]))];
export const index = Object.entries(entries).map(([id, e]) => ({
  id,
  name: e.name,
  kind: e.kind,
  words: [
    e.name,
    e.kind,
    e.summary,
    e.action,
    ...e.facts.flat(),
    ...e.sections.flatMap((s) => [s.heading, s.body, s.picture.alt]),
    e.drawing?.caption,
    e.drawing?.alt,
    e.hero.alt,
    ...(e.keywords ?? []),
    e.since,
    e.changed,
  ]
    .join(" ")
    .toLowerCase(),
}));
