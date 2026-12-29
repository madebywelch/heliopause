type Section = { id: string; heading: string; text: string };
type Entry = {
  id: string;
  name: string;
  names?: string[];
  kind: string;
  summary: string;
  action?: string;
  facts: string[][];
  sections: Section[];
};

export type Book = {
  format: number;
  entries: Entry[];
  words?: Record<string, [string, string, number][]>;
};

type Source = { id: string; name: string; heading: string; text: string };

const stop = new Set(
  "a an the of to in is are do does how i my can what when where which on for it and or with you your me be about s".split(
    " ",
  ),
);

function terms(text: string) {
  return new Set(
    (
      text
        .normalize("NFKC")
        .toLowerCase()
        .match(/[\p{L}\p{N}]+/gu) ?? []
    ).filter((w) => !stop.has(w)),
  );
}

// Built once per isolate. Treat the fact table as a section so matches there
// actually give the model the numbers, without repeating them on every hit.
export function searchBook(book: Book) {
  if (book.format !== 1) throw new Error("Unsupported Almanac format");
  const index = new Map<string, Map<Source, number>>();
  const sections = new Map<string, Source>();
  function add(text: string, source: Source, weight: number) {
    for (const term of terms(text)) {
      let hits = index.get(term);
      if (!hits) {
        hits = new Map();
        index.set(term, hits);
      }
      hits.set(source, Math.max(hits.get(source) ?? 0, weight));
    }
  }

  for (const entry of book.entries) {
    const { id, name, kind, summary, action, facts } = entry;
    const overview = {
      id: "",
      heading: kind,
      text: [summary, action, ...facts.map((row) => row.join(" "))].join("\n"),
    };
    for (const section of [overview, ...entry.sections]) {
      const { heading, text } = section;
      const source = { id, name, heading, text };
      sections.set(`${id}/${section.id}`, source);
      add([name, ...(entry.names ?? [])].join(" "), source, 4);
      add(heading, source, 5);
      if (section === overview || !book.words) add(text, source, 1);
    }
  }
  for (const [word, hits] of Object.entries(book.words ?? {})) {
    for (const [entry, section, weight] of hits) {
      const source = sections.get(`${entry}/${section}`);
      if (source && weight > 0) add(word, source, weight);
    }
  }

  return (question: string) => {
    const scores = new Map<Source, number>();
    for (const word of terms(question)) {
      const hits = index.get(word);
      if (!hits) continue;
      const rarity = Math.log1p(sections.size / hits.size);
      for (const [source, weight] of hits) {
        scores.set(source, (scores.get(source) ?? 0) + rarity * weight);
      }
    }
    return [...scores]
      .sort((a, b) => b[1] - a[1])
      .slice(0, 4)
      .map(([source]) => source);
  };
}
