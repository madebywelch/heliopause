import { expect, it } from "vitest";
import { entries } from "./entries";
import { find, number, text } from "./source";

// The page about the Thatchcurl holds these numbers in words. When the game changes them, look again.
const source = text("HearthThatchcurl");
const fact = (label: string) => entries.thatchcurl.facts.find((f) => f[0] === label)?.[1];
const degrees = (rise: string) => Math.round((Math.asin(number(rise)) * 180) / Math.PI);

it("keeps where and when a Thatchcurl is out", () => {
  const [low, high] = find(source, /mean<(\d+) \|\| mean>(\d+) \|\| low<=0/);
  expect(fact("Mean habitat temperature")).toBe(`${low} to ${high}`);
  const [dawn, noon] = find(source, /Direction\.y is >([\d.]+)f and <([\d.]+)f/);
  expect(fact("Out while the sun stands")).toBe(`${degrees(dawn)} to ${degrees(noon)}`);
  expect(fact("On one ring")).toBe(`up to ${find(source, /Mathf\.Min\((\d+),/)[0]}`);
  const [reach] = find(source, /sqrMagnitude>(\d+)\*\1\)/);
  expect(fact("Seen from the middle of the ring")).toBe(`up to ${reach}`);
});
it("keeps the round of 32 seconds in the drawing", () => {
  find(source, /Floor\(clock\/(32)\)/);
  find(source, /radius=\.10f, lap=(18)/);
  find(source, /Min\(t-(20),27-t\)/);
  find(source, /Min\(t,(29)-t\)/);
});
