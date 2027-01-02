import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { expect, it } from "vitest";
import { Flight } from "../app/flight-chart";

const html = renderToStaticMarkup(createElement(Flight));
const cards = Array.from(html.matchAll(/<li>(.*?)<\/li>/gs), ([, card]) => card);

it("pairs each Swift drawing with both default controls and a result", () => {
  const controls = [
    ["E", "Square", "W", "A", "S", "D", "left stick", "Mouse", "right stick"],
    ["E", "Square", "E", "Square"],
    ["N", "D-pad down", "Tab", "D-pad down"],
    ["I", "D-pad left"],
    ["Space", "R2", "L", "D-pad up"],
    ["Mouse", "right stick", "W", "left stick"],
    ["W", "left stick"],
    ["X", "Circle"],
    ["C", "L2"],
    ["L", "D-pad up"],
    ["C", "L2", "C", "L2"],
    ["F", "Triangle"],
  ];
  expect(cards).toHaveLength(controls.length);
  for (const [index, card] of cards.entries()) {
    expect(card).toContain("<svg");
    expect(card).toMatch(/class="sign">[^<]+/);
    const buttons = [...card.matchAll(/<kbd[^>]*>([^<]+)<\/kbd>/g)].map(([, key]) => key);
    expect(buttons).toEqual(controls[index]);
  }
});

it("keeps wake, coast, landing and standing in cue order", () => {
  const text = cards.map((card) => card.replace(/<[^>]+>/g, ""));
  expect(text[0]).toMatch(/stand up automatically[^.]+door\. At “Open”, tap E/);
  expect(text[6]).toMatch(/release W or centre.*Let go of climb and descent/);
  expect(text[7]).toMatch(/once.*BRAKING\? Wait.*HOLD.*hovering/);
  expect(text[9]).toMatch(/GEAR 4\/4, leave the legs down.*GEAR UP.*Lower the landing gear/);
  expect(text[10]).toMatch(/“Tap”, tap.*“Hold”, hold only.*until touchdown.*STEPS.*Leave the helm/);
  expect(text[11]).toMatch(/Once landed, tap F.*“Still”.*hovering.*finish landing/);
});
