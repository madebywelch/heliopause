"use client";
import { useState } from "react";
import { news, topic } from "./topics";

type Result = { name: string; kind: string; href: string };
export type Destination = Result & { keywords: string[] };
type Entry = { id: string; name: string; kind: string; words: string };

function normalize(value: string) {
  return value
    .toLowerCase()
    .replace(/[’']/g, "")
    .replace(/[^\p{L}\p{N}]+/gu, " ")
    .trim();
}

export function search(query: string, index: Entry[] = [], destinations: Destination[] = []) {
  const term = normalize(query);
  if (!term) return [];
  const words = term.split(" ");
  const matches = (value: string) => words.every((word) => value.includes(word));
  const ids = topic(query.trim())?.ids ?? [];
  const results: (Result & { rank: number })[] = [];
  for (const destination of destinations) {
    const name = normalize(destination.name);
    const keys = destination.keywords.map(normalize);
    if (matches(name) || keys.some(matches)) {
      const rank = name === term ? 1 : keys.includes(term) ? 3 : 4;
      results.push({ ...destination, rank });
    }
  }
  for (const entry of [news, ...index]) {
    const exact = normalize(entry.name) === term;
    const position = ids.indexOf(entry.id);
    if (!exact && position < 0 && !matches(entry.words) && !matches(normalize(entry.words)))
      continue;
    const rank = exact ? 0 : position >= 0 ? 2 + position / ids.length : 5;
    results.push({ name: entry.name, kind: entry.kind, href: `/almanac/${entry.id}/`, rank });
  }
  return results.sort((a, b) => a.rank - b.rank);
}

export default function Search({
  index,
  destinations,
  failed,
}: {
  failed: boolean;
  index?: Entry[];
  destinations?: Destination[];
}) {
  const [query, setQuery] = useState("");
  const [open, setOpen] = useState(false);
  const results = search(query, index, destinations);
  const noMatches = /\s/.test(query.trim()) ? "Try fewer words." : "No entries found";
  const target = results.length === 1 || results[0]?.rank < 5 ? results[0] : undefined;
  return (
    <search
      className="search relative"
      onBlur={(event) => {
        if (!event.currentTarget.contains(event.relatedTarget)) setOpen(false);
      }}
      onKeyDown={(event) => {
        if (event.key === "Escape") setOpen(false);
      }}
    >
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (target) {
            setOpen(false);
            location.assign(target.href);
          } else setOpen(true);
        }}
      >
        <svg
          aria-hidden="true"
          width="20"
          height="20"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          strokeWidth="1.6"
        >
          <circle cx="10" cy="10" r="7" />
          <path d="M15 15L22 22" />
        </svg>
        <input
          aria-label="Search the Almanac"
          placeholder="Search"
          type="search"
          value={query}
          onFocus={() => setOpen(true)}
          onChange={(event) => {
            setQuery(event.target.value);
            setOpen(true);
          }}
        />
      </form>
      {open && query.trim() && (
        <div className="results absolute z-10">
          {results.map((e) => (
            <a
              className="flex justify-between gap-3"
              key={e.href}
              href={e.href}
              onClick={() => setOpen(false)}
            >
              {e.name}
              <span className="shrink-0 text-sm">{e.kind}</span>
            </a>
          ))}
          {!results.length && (
            <p role="status">
              {failed
                ? "Search unavailable. Reload to retry."
                : index
                  ? noMatches
                  : "Loading entries…"}
            </p>
          )}
        </div>
      )}
    </search>
  );
}
