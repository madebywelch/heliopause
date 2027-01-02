import { renderToStaticMarkup } from "react-dom/server";
import { expect, it, vi } from "vitest";
import guide from "../content/guide/getting-started";
import { ores, prints, recipes } from "../lib/ores";
import Lamp from "./lamp";

function render() {
  return renderToStaticMarkup(<Lamp />);
}

it("separates the Hand lamp price from the melt and leftover Wire", () => {
  const html = render();
  const text = html.replace(/<[^>]+>/g, " ").replace(/\s+/g, " ");
  expect(text).toContain("Skip Iron and Graphite");
  expect(text).toContain("Load one Iron first, then one Graphite");
  expect(text).toContain("3 kg of Iron and 0.75 kg of Graphite");
  expect(text).toMatch(/1 Steel.*1 Glass.*1 Wire/);
  expect(text).toMatch(/Next Wire.*Bars out.*add another lump/);
  expect(text).toMatch(/Swift’s printer.*side door.*Hand lamp.*Print.*Printing.*Take/);
});

it("pairs each visor sign with readable ore text and links the three guide steps", () => {
  const html = render();
  for (const id of ["Iron", "Graphite", "Quartz", "Copper"]) {
    const ore = ores.find((o) => o.id === id);
    expect(html).toContain(`href="#${id.toLowerCase()}"`);
    expect(html).toContain(`d="${ore?.sign}" transform="scale(1 -1)"`);
    expect(html).toContain(`</svg>${ore?.name}</a>`);
  }
  for (const heading of ["First steel", "A light to carry", "Gather copper for wire"]) {
    const index = guide.sections.findIndex((s) => s.heading === heading);
    expect(index).toBeGreaterThanOrEqual(0);
    expect(html).toContain(`href="/almanac/getting-started/#step-${index + 1}"`);
  }
});

it("omits an incomplete route when the export loses a recipe or price", () => {
  const melt = vi.spyOn(recipes, "find").mockReturnValueOnce(undefined);
  try {
    expect(render()).toBe("");
  } finally {
    melt.mockRestore();
  }
  const cost = vi.spyOn(prints, "find").mockReturnValueOnce(undefined);
  try {
    expect(render()).toBe("");
  } finally {
    cost.mockRestore();
  }
});
