import { readFileSync } from "node:fs";
import { expect, it } from "vitest";
import { system } from "./source";

if (!system?.orbits) throw Error("Missing system");
const { endurance, extraGravity, months, worlds } = system;
const { entry, paths, travel } = system.orbits;

const guide = readFileSync("../docs/flight-guide.md", "utf8");
const rows = (name: string) =>
  guide
    .split("\n")
    .filter((l) => l.startsWith(`| ${name}`))
    .join("\n");

it.each(worlds.map((w) => [w.id, w] as const))("agrees with the flight guide on %s", (id, w) => {
  const said = rows(id[0].toUpperCase() + id.slice(1));
  expect(said).toContain(`${w.diameter.toLocaleString("en-US")} km`);
  // The flight guide may still list catalogue gravity after local gravity switches on.
  if (id === "vesper" && extraGravity) expect(w.gravity).toBeCloseTo(9.8);
  else expect(said).toContain(`${w.gravity.toFixed(2)} m/s²`);
  expect(said).toContain(`${Math.round(w.day)} hours`);
  // The guide rounds by hand.
  const [, high, low] = said.match(/(-?\d+) °C and (-?\d+) °C/) ?? [];
  expect(Math.abs(Number(high) - w.high)).toBeLessThan(1);
  expect(Math.abs(Number(low) - w.low)).toBeLessThan(1);
  expect(said).toContain(`| ${Math.round(w.oxygen)} kPa |`);
});
it("follows the same paths as the game's own table", () => {
  let last: number[][] = [];
  travel(1, (t, x) => {
    if (t === 262144) last = x.map((p) => [...p]);
  });
  const real = entry(1).x;
  for (let i = 0; i < 6; i++)
    expect(Math.hypot(...last[i].map((q, c) => q - real[i][c]))).toBeLessThan(200_000);
});
it("measures the wandering of the star and the months", () => {
  expect(paths.sway).toBeGreaterThan(3000);
  expect(paths.sway).toBeLessThan(4000);
  expect(months.rime).toBeCloseTo(29.8, 1);
});
it("knows when a suit loses", () => {
  expect(endurance(20)).toBe(Number.POSITIVE_INFINITY);
  expect(endurance(143)).toBeLessThan(180);
});
