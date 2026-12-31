import { catalog } from "./catalog";
import { content } from "./discovered";

export const entries = catalog(content);
export function label(id: string) {
  const { kind } = entries[id];
  return kind === "World" ? (id === "rime" ? "Moon" : "Planet") : kind;
}
export const index = Object.entries(entries).map(([id, e]) => ({
  id,
  name: e.name,
  kind: label(id),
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
