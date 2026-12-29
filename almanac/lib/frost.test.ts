import { readFileSync } from "node:fs";
import { expect, it } from "vitest";
import { entries } from "./entries";
import { find, number, text } from "./game";

// The pages Snow and frost and Ochre hold these numbers in words. When the game changes them, look again.
const fact = (label: string) => entries.frost.facts.find((f) => f[0] === label)?.[1];

it("keeps how cold frost needs it", () => {
  const [low, high] = find(text("ThermalZone"), /Frost = 1f - SmoothStep\(([\d.]+)f, ([\d.]+)f/);
  const [cold, warm] = find(text("WorldClimate"), /Coldest=(-\d+), Warmest=(\d+)/).map(number);
  const celsius = (index: string) => Math.round(cold + (warm - cold) * number(index));
  expect(fact("Frost grows in damp air")).toBe(`below about −${-celsius(high)}`);
  expect(fact("Frost grows fastest")).toBe(`below about −${-celsius(low)}`);
});
it("keeps how frost and snow leave", () => {
  const [sun] = find(text("HullFrost"), /\+(\.\d+)f\*Math\.Max\(0,sunlight\)/);
  expect(Math.round(Math.LN2 / number(sun) / 10) * 10).toBe(100);
  const [slow, fast] = find(
    text("SnowClimate"),
    /blown=\.002f\*SnowReading\.Rise\((\d+),20,wind\)\+1\.4f\*SnowReading\.Rise\((\d+),70,wind\)/,
  );
  const [side] = find(text("HullFrost"), /loss=1\.4f\*SnowReading\.Rise\((\d+),70,speed\)/);
  expect(fact("Snow blows off the top")).toBe(`above ${slow}, faster above ${fast}`);
  expect(fact("Snow blows off the sides")).toBe(`above ${side}`);
});
it("keeps when fog lies on Ochre and how deep", () => {
  find(text("WorldDamp"), /GroundFog=(sun<0 && cover<\.25f && speed<3 && Ground<DewPoint);/);
  const air = readFileSync("../Assets/Heliopause/Shaders/AerialPerspective.hlsl", "utf8");
  find(air, /float y = (clamp\(h,0,5\));/);
});
