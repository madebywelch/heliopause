type Section = { id: string; heading: string; text: string; keywords?: string[] };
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
  build?: string;
  entries: Entry[];
  words?: Record<string, [string, string, number][]>;
};

type Source = { id: string; name: string; heading: string; text: string };

const stop = new Set(
  "a an the of to in is are do does how i my can what when where which on for it and or with you your me be about s should much use get why we would could there re have has if".split(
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

// The empty section id addresses the entry summary and fact table.
function sections(entry: Entry): Section[] {
  const { kind, summary, action, facts } = entry;
  return [
    {
      id: "",
      heading: kind,
      text: [summary, action, ...facts.map((row) => row.join(" "))].join("\n"),
    },
    ...entry.sections,
  ];
}

export function indexWords(entries: Entry[]) {
  const words: NonNullable<Book["words"]> = Object.create(null);
  for (const entry of entries) {
    for (const section of sections(entry)) {
      // Count a term once per section. A long article should not drown out its title.
      const weights = new Map<string, number>();
      function add(text: string, weight: number) {
        for (const word of terms(text)) weights.set(word, Math.max(weights.get(word) ?? 0, weight));
      }
      add(entry.name, section.id ? 3 : 8);
      add(section.heading, section.id === "drawing" ? 1 : section.id ? 5 : 2);
      if (section.keywords) add(section.keywords.join(" "), 5);
      add(section.text, section.id ? 1 : 2);
      if (!section.id) {
        add(entry.names?.join(" ") ?? "", 3);
        add(entry.facts.flat().join(" "), 3);
      }
      for (const [word, weight] of weights) {
        words[word] ??= [];
        words[word].push([entry.id, section.id, weight]);
      }
    }
  }
  return words;
}

export function searchBook(book: Book) {
  if (book.format !== 1) throw new Error("Unsupported Almanac format");
  const sources = new Map<string, Source>();
  for (const entry of book.entries) {
    for (const { id, heading, text } of sections(entry))
      sources.set(`${entry.id}/${id}`, { id: entry.id, name: entry.name, heading, text });
  }
  const words = book.words ?? indexWords(book.entries);

  return (question: string) => {
    const scores = new Map<Source, number>();
    for (const word of terms(question)) {
      const hits = Object.hasOwn(words, word) && words[word];
      if (!hits) continue;
      const rarity = Math.log1p(sources.size / hits.length);
      for (const [entry, section, weight] of hits) {
        const source = sources.get(`${entry}/${section}`);
        if (!source || weight <= 0) continue;
        scores.set(source, (scores.get(source) ?? 0) + rarity * weight);
      }
    }
    return [...scores]
      .sort((a, b) => b[1] - a[1])
      .slice(0, 4)
      .map(([source]) => source);
  };
}
