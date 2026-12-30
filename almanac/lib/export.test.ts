import { expect, it } from "vitest";
import { generateStaticParams } from "../app/almanac/[id]/page";
import { GET } from "../app/almanac/almanac.json/route";
import sample from "../test/sample.json";
import { format } from "./export";

it("accepts the three-entry sample and refuses other formats", () => {
  expect(
    format
      .parse(sample)
      .entries.map((e) => e.kind)
      .sort(),
  ).toEqual(["Animal", "Ship", "World"]);
  expect(format.safeParse({ ...sample, format: 2 }).success).toBe(false);
});

it("exports every site page and searchable comparisons", async () => {
  const { entries } = format.parse(await GET().json());
  expect(entries.map(({ id }) => ({ id }))).toEqual(generateStaticParams());
  const sections = entries.flatMap((e) => e.sections);
  const ships = sections.find((s) => s.id === "ships");
  for (const ship of entries.filter((e) => e.kind === "Ship"))
    expect(ships?.text).toContain(ship.name);
  expect(ships?.text).toContain("Dry mass");
  for (const id of ["compare", "temperature", "air", "suits", "printer"])
    expect(sections.some((s) => s.id === id)).toBe(true);
});
