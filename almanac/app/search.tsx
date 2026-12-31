"use client";
import { useState } from "react";
import { news, topic } from "./topics";
export default function Search({
  index,
  failed,
}: {
  failed: boolean;
  index?: { id: string; name: string; kind: string; words: string }[];
}) {
  const [query, setQuery] = useState("");
  const [open, setOpen] = useState(false);
  const term = query.trim().toLowerCase();
  const words = term.split(/\s+/);
  const ids = topic(term)?.ids;
  const results = [news, ...(index ?? [])].filter(
    (entry) => ids?.includes(entry.id) || words.every((word) => entry.words.includes(word)),
  );
  if (ids) {
    const rank = (id: string) => (ids.includes(id) ? ids.indexOf(id) : ids.length);
    results.sort((a, b) => rank(a.id) - rank(b.id));
  }
  const exact = results.findIndex((entry) => entry.name.toLowerCase() === term);
  if (exact > 0) results.unshift(...results.splice(exact, 1));
  const target = ids || exact >= 0 || results.length === 1 ? results[0] : undefined;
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
          if (target) location.assign(`/almanac/${target.id}/`);
          else setOpen(true);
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
      {open && term && (
        <div className="results absolute z-10">
          {results.map((e) => (
            <a className="flex justify-between" key={e.id} href={`/almanac/${e.id}/`}>
              {e.name}
              <span>{e.kind}</span>
            </a>
          ))}
          {!results.length && (
            <p role="status">
              {failed
                ? "Search unavailable. Reload to retry."
                : index
                  ? "No entries found"
                  : "Loading entries…"}
            </p>
          )}
        </div>
      )}
    </search>
  );
}
