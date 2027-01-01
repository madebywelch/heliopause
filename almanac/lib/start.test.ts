import { expect, it } from "vitest";
import { deeds, keyboard, limits, suits } from "./start";

it("puts every key of the game on the keyboard", () => {
  for (const { key, place } of deeds) {
    if (place === "Trike") continue;
    const cap = keyboard.flat().find((k) => k.key === key);
    expect(
      cap?.does.some((d) => d.place === place),
      key,
    ).toBe(true);
  }
  expect(keyboard[1].filter((k) => k.fixed === "Belt").map((k) => k.key)).toEqual([..."12345678"]);
  expect(deeds.length).toBeGreaterThan(55);
});
it("prints Backquote as a backtick next to 1", () => {
  expect(keyboard[1][0]).toMatchObject({
    key: "Backquote",
    name: "`",
    does: [{ place: "Foot", word: "Mode" }],
  });
});
it("draws rows of the same width", () => {
  for (const row of keyboard) expect(row.reduce((s, k) => s + k.width, 0)).toBe(60);
});
it("keeps the keys that the first flight names", () => {
  const at = (id: string) => deeds.find((d) => d.id === id)?.key;
  expect(
    [
      "foot.use",
      "ship.engine",
      "ship.rise",
      "ship.ahead",
      "ship.brake",
      "ship.gear",
      "ship.sink",
      "ship.stand",
    ].map(at),
  ).toEqual(["E", "I", "Space", "W", "X", "L", "C", "F"]);
});
it("reads the limits of the pilot", () => {
  expect(suits.map((s) => s.minutes)).toEqual([4, 10, 20]);
  expect(limits).toMatchObject({ noAir: 12, refill: 60, openRefill: 5, touch: 3 });
});
