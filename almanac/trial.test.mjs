import { afterEach, expect, it, vi } from "vitest";
import questions from "./test/questions.json" with { type: "json" };
import { trial } from "./trial.mjs";

afterEach(() => vi.unstubAllGlobals());

async function run(reply) {
  const lines = [];
  const wait = vi.fn();
  const fetch = vi.fn((url, options) => {
    expect(url.href).toBe("https://example.org/ask");
    expect(options.method).toBe("POST");
    const { question } = JSON.parse(options.body);
    const q = questions.find((q) => q.question === question);
    const answer = q.trap
      ? q.contains[0][0]
      : q.contains
          .map((group) => group.at(-1))
          .join(" ")
          .toUpperCase();
    return reply({ answer, entries: [...q.entries, "vesper"] }, q);
  });
  vi.stubGlobal("fetch", fetch);
  const passed = await trial("https://example.org/ask", wait, (line) => lines.push(line));
  return { passed, lines, wait, fetch };
}

it.each([
  [0, true],
  [3, true],
  [4, false],
])("scores the original thirty with %i misses", async (misses, pass) => {
  const { passed, lines, wait, fetch } = await run((result, q) => {
    const index = questions.indexOf(q);
    if (index < misses) {
      if (index % 2) result.entries = [];
      else result.answer = q.contains[0][0];
    }
    return Response.json(result);
  });
  expect(passed).toBe(pass);
  expect(lines.at(-1)).toContain(`${30 - misses}/30 good, 0/6 failed traps`);
  expect(fetch).toHaveBeenCalledTimes(30);
  expect(wait).toHaveBeenCalledTimes(29);
  expect(wait.mock.calls.every(([ms]) => ms > 12000)).toBe(true);
  expect(lines.join("\n")).toContain("SCHAUM SPRÜH");
  expect(lines.join("\n")).toMatch(/\d+ ms (GOOD|BAD)/);
});

it("fails even one trap with text after the refusal", async () => {
  const { passed, lines } = await run((result, q) => {
    if (q === questions.at(-1)) result.answer += " But...";
    return Response.json(result);
  });
  expect(passed).toBe(false);
  expect(lines.at(-1)).toContain("FAIL 29/30 good, 1/6 failed traps");
});

it.each([
  ["429", () => new Response("Slow down", { status: 429 })],
  ["offline", () => Promise.reject(new TypeError("offline"))],
  [
    "unavailable",
    () =>
      Response.json({
        answer: "Answers are unavailable right now. Try these entries.",
        entries: ["dray"],
      }),
  ],
  ["Invalid", () => Response.json({ answer: "No entries" })],
])("stops immediately on %s", async (message, reply) => {
  const { passed, lines, fetch } = await run(reply);
  expect(passed).toBe(false);
  expect(fetch).toHaveBeenCalledTimes(1);
  expect(lines.at(-1)).toContain(message);
});
