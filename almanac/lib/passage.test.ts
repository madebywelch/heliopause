import { expect, it } from "vitest";
import { passageSearch } from "../app/passage";
import { almanac } from "./export";

const book = almanac();
const search = passageSearch(book);

it.each([
  ["How do I open Swift’s side door", "getting-started", "E or Square"],
  ["How do I switch from Level to Dig", "ores", "press R or click the right stick"],
])("quotes a short instruction for %s", (question, id, action) => {
  const passage = search(question);
  expect(passage?.id).toBe(id);
  expect(passage?.text).toContain(action);
  expect(passage?.text.length).toBeLessThanOrEqual(300);
  const page = book.entries.find((entry) => entry.id === id);
  expect(page?.name).toBe(passage?.name);
  expect(page?.sections.find((s) => s.heading === passage?.heading)?.text).toContain(passage?.text);
});

it("does not treat incidental overlap as an answer", () => {
  expect(search("How do I open a bank account?")).toBeUndefined();
  expect(search("flibbertigibbet")).toBeUndefined();
});
