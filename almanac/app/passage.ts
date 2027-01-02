import { type Book, searchBook } from "../ask/search";

const filler = new Set(
  "a an the of to from in is are do does how i my can what when where which on for it and or with you your me be about s should much use get why we would could there re have has if please this that".split(
    " ",
  ),
);

function words(text: string) {
  return new Set(
    text
      .normalize("NFKC")
      .toLowerCase()
      .match(/[\p{L}\p{N}]+/gu),
  );
}

export function passageSearch(book: Book) {
  const search = searchBook(book);
  return (question: string) => {
    const terms = [...words(question)].filter((word) => !filler.has(word));
    if (!terms.length) return;
    // Keep the book's section order. Within a section, prefer the line
    // covering the most distinct terms, counting the heading only once.
    for (const source of search(question)) {
      let best = "";
      let score = 0;
      for (const line of source.text.split("\n")) {
        const pieces = line.length <= 300 ? [line] : line.split(/(?<=[.!?])\s+/);
        for (const text of pieces) {
          if (!text || text.length > 300) continue;
          const body = words(text);
          const context = words(`${source.name} ${source.heading} ${text}`);
          const hits = terms.filter((word) => context.has(word)).length;
          if (hits <= score || !terms.some((word) => body.has(word))) continue;
          score = hits;
          best = text;
        }
      }
      // A single shared word in a longer question is often incidental.
      if (score > terms.length / 2) return { ...source, text: best };
    }
  };
}

export type Passage = NonNullable<ReturnType<ReturnType<typeof passageSearch>>>;

let pending: Promise<ReturnType<typeof passageSearch>> | undefined;

export function loadPassages() {
  pending ??= fetch("/almanac/almanac.json", { credentials: "omit", cache: "no-cache" })
    .then(async (response) => {
      if (!response.ok) throw new Error(response.statusText);
      return passageSearch(await response.json());
    })
    .catch((error) => {
      pending = undefined;
      throw error;
    });
  return pending;
}
