import { expect, it } from "vitest";
import { searchBook } from "../ask/search";
import questions from "../test/questions.json";
import { almanac } from "./export";

it("retrieves the required entries in four sources for all 34 gameplay questions", () => {
  const book = almanac();
  expect(book.words).toBeDefined();
  const search = searchBook(book);
  const gameplay = questions.filter((q) => !q.trap);
  expect(questions).toHaveLength(40);
  expect(gameplay).toHaveLength(34);
  const misses = [];
  for (const { question, entries, contains } of gameplay) {
    expect(entries.length).toBeGreaterThan(0);
    for (const id of entries)
      expect(
        book.entries.some((e) => e.id === id),
        id,
      ).toBe(true);
    const hits = search(question);
    const evidence = hits
      .map((h) => `${h.name} ${h.text}`)
      .join("\n")
      .toLowerCase();
    const found = entries.every((id) => hits.some((h) => h.id === id));
    const supported = contains.every((group) =>
      group.some((term) => evidence.includes(term.toLowerCase())),
    );
    if (!found || !supported) misses.push(question);
  }
  expect(misses).toEqual([]);
  expect(search("Dray")[0].id).toBe("dray");
  expect(search("heavy freight").some((h) => h.id === "dray" && h.text.includes("24,000 kg"))).toBe(
    true,
  );
});
