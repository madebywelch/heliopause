import guide from "../content/guide/getting-started";
import { lumpKg, materials, ores, prints, recipes } from "../lib/ores";

export function OreSign({ sign }: { sign?: string }) {
  return (
    sign && (
      <svg viewBox="-14 -14 28 28" width="28" height="28" aria-hidden="true">
        <path
          d={sign}
          transform="scale(1 -1)"
          fill="none"
          stroke="currentColor"
          strokeWidth="3"
          strokeLinecap="round"
          strokeLinejoin="round"
        />
      </svg>
    )
  );
}

// Walkthrough numbers its steps in guide order.
function step(heading: string) {
  const index = guide.sections.findIndex((s) => s.heading === heading);
  return index < 0 ? "/almanac/getting-started/" : `/almanac/getting-started/#step-${index + 1}`;
}

// QuestText.LightStep uses the Iron recipe for First steel.
// Substance.Smelt and Print give batch inputs and whole printer costs respectively.
const route = [
  ["Steel", "Iron", "First steel"],
  ["Glass", "Quartz", "A light to carry"],
  ["Wire", "Copper", "Gather copper for wire"],
];

function rock(id: string) {
  return ores.find((o) => o.id === id);
}

function Rock({ ore }: { ore: (typeof ores)[number] }) {
  return (
    <a className="inline-flex items-center gap-2 text-(--gold)" href={`#${ore.id.toLowerCase()}`}>
      <OreSign sign={ore.sign} />
      {ore.name}
    </a>
  );
}

export default function Lamp() {
  const weight = lumpKg;
  const lamp = prints.find((p) => p.name === "Hand lamp");
  if (!lamp || lamp.blocks || lamp.oilGrams || lamp.cost.length !== route.length || !weight)
    return null;
  const rows = route.map(([bar, main, heading]) => {
    const count = lamp.cost.find(([id]) => id === bar)?.[1];
    const melt = recipes.find((r) => r.makes === bar && r.main === main);
    const ore = rock(main);
    if (!count || !melt || !ore || !materials[bar]) return null;
    const part = melt.parts[0];
    const extra = part && rock(part.ore);
    if (
      bar === "Steel"
        ? melt.parts.length !== 1 || extra?.id !== "Graphite" || part.or
        : melt.parts.length
    )
      return null;
    return (
      <li key={bar} className="border-t border-(--rule) py-4">
        <h3>
          <a href={step(heading)}>
            {count} {materials[bar]}
          </a>
        </h3>
        <div className="my-2 flex flex-wrap items-center gap-2">
          <Rock ore={ore} />
          {extra && (
            <>
              + <Rock ore={extra} />
            </>
          )}
        </div>
        <p>
          {extra ? (
            <>
              Load one Iron first, then one Graphite. Each melt uses {weight} kg of Iron and{" "}
              {Number((part.share * weight).toFixed(2))} kg of Graphite.
            </>
          ) : bar === "Glass" ? (
            <>Melt one lump of Quartz for Glass.</>
          ) : (
            <>
              Start with one lump of Copper. If “Next Wire” shows a percentage and no Wire lands in
              “Bars out”, add another lump.
            </>
          )}
        </p>
      </li>
    );
  });
  if (rows.includes(null)) return null;
  return (
    <section className="chart" id="hand-lamp">
      <h2>{lamp.name}</h2>
      <p>
        Saved a bar from <a href={step("First steel")}>First steel</a>? Skip Iron and Graphite. Dig{" "}
        <a href={step("A light to carry")}>Quartz</a> and{" "}
        <a href={step("Gather copper for wire")}>Copper</a> with the multi-tool.
      </p>
      <p className="label mt-5">What Swift’s printer needs</p>
      <ul className="mt-2 grid gap-x-8 md:grid-cols-3 text-base">{rows}</ul>
      <div className="border-t border-(--rule) pt-4 grid gap-4 md:grid-cols-2 md:gap-8">
        <p>
          <b>At home</b> · Power the furnace and load “Ore in”. Grade changes the yield. Fractions
          stay in the furnace. Take whole bars from “Bars out”.
        </p>
        <p>
          <b>Swift’s printer</b> · Across from the side door, open the printer. Select {lamp.name}{" "}
          and choose <b>Print</b>. When “Printing” changes to <b>Take</b>, choose it to collect the
          lamp.
        </p>
      </div>
    </section>
  );
}
