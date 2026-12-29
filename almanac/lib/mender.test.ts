import { expect, it } from "vitest";
import { entries } from "./entries";
import { find, number, text } from "./game";

// The page about the Mender holds these numbers in words. When the game changes them, look again.
const watch = text("LifeMender");
const fact = (label: string) => entries.mender.facts.find((f) => f[0] === label)?.[1];

it("keeps who goes out, how far and in what weather", () => {
  expect(fact("Family in one tower")).toBe(find(watch, /8\*\(load\/10\)\)%(\d+)\)/)[0]);
  expect(fact("Outside at once")).toBe(`up to ${find(watch, /new FaunaContact\[(\d+)\]/)[0]}`);
  expect(number(find(watch, /speed=([\d.]+)f;/)[0])).toBe(Number(fact("Walking speed")));
  expect(find(watch, /SurfaceWind\.sqrMagnitude>=(\d+)/)[0]).toBe("4");
  expect(fact("Comes out in air warmer than")).toBe(
    `−${find(watch, /m\.Height,leave\)<=-(\d+)/)[0]}`,
  );
  find(watch, /reach=(4\+5)\*roll/);
  find(watch, /age>=(116) /);
});
it("does not claim a scanner contact while the detector has none", () => {
  expect(text("LifeDetector")).not.toMatch(/Mender/);
});
