import { wells } from "../../lib/ground";
import {
  allPrints,
  allRecipes,
  lumpKg,
  materials,
  oreName,
  ores,
  planets,
  prints,
  recipes,
} from "../../lib/ores";

const word = { common: "Common", some: "Some", none: "No" } as const;

function OreTable() {
  if (!ores.length) return null;
  return (
    <section className="chart" id="all-ores">
      <h2>All {ores.length} ores</h2>
      <p className="mb-6">
        Match the sign beside each rock to your visor. A filled dot beside a planet or moon means
        small finds are scattered there. An open dot means you have to search for a deposit.
      </p>
      <div className="ores">
        {ores.map((o) => (
          <div key={o.id} id={o.id.toLowerCase()} className="ore">
            <h3>
              {o.sign && (
                <svg viewBox="-14 -14 28 28" width="28" height="28" aria-hidden="true">
                  <path
                    d={o.sign}
                    transform="scale(1 -1)"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth="3"
                    strokeLinecap="round"
                    strokeLinejoin="round"
                  />
                </svg>
              )}
              {o.name}
            </h3>
            {o.mark && <p>{o.mark}</p>}
            {o.worlds.length > 0 && (
              <ul aria-label={`Where ${o.name} lies`}>
                {planets.map((p, i) => (
                  <li key={p} className={o.worlds[i]}>
                    <span aria-hidden="true">
                      {o.worlds[i] === "common" ? "●" : o.worlds[i] === "some" ? "○" : "–"}
                    </span>{" "}
                    {p}
                    <span className="sr-only">: {word[o.worlds[i] as keyof typeof word]}</span>
                  </li>
                ))}
              </ul>
            )}
            <p className="makes">
              {o.makes.length ? (
                lumpKg ? (
                  <a href="#recipes">{o.makes.join(", ")}</a>
                ) : (
                  o.makes.join(", ")
                )
              ) : allRecipes ? (
                "No use in the furnace"
              ) : null}
            </p>
          </div>
        ))}
      </div>
    </section>
  );
}

export const parts = (lumpKg: number, r: (typeof recipes)[number]) =>
  r.parts.map((p) => {
    const either = [p.ore, p.or].filter((id) => id !== undefined).map((id) => oreName(id));
    return `${Number((p.share * lumpKg).toFixed(2))} kg ${either.join(" or ")}`;
  });

export const printerCosts = prints.map((p) => ({
  name: p.name === "Upgrade multi-tool" ? `${p.name} (Swift, after “A light to carry”)` : p.name,
  cost: [
    ...(p.name === "Upgrade multi-tool" ? ["Your existing multi-tool"] : []),
    ...(p.blocks ? [`${p.blocks} blocks`] : []),
    ...p.cost.map(([what, n]) => `${n} ${materials[what].toLowerCase()}`),
    ...(p.oilGrams ? [`${p.oilGrams} g oil`] : []),
  ].join(", "),
}));
function Recipes() {
  const weight = lumpKg;
  const kinds = Object.keys(materials).filter((k) => recipes.some((r) => r.makes === k));
  if (!prints.length && (!kinds.length || !lumpKg)) return null;
  return (
    <section className="chart" id="recipes">
      <h2>From ore to tool</h2>
      {weight && kinds.length > 0 && (
        <>
          <p className="mb-6">
            One lump is {lumpKg} kg. The bars are for one lump of good ore. A rich grade gives more,
            a poor one less.
          </p>
          <div className="ores">
            {kinds.map((kind) => (
              <div key={kind} className="ore">
                <h3>{materials[kind]}</h3>
                {recipes
                  .filter((r) => r.makes === kind)
                  .map((r) => (
                    <p key={r.main}>
                      <a href={`#${r.main.toLowerCase()}`}>1 lump {oreName(r.main)}</a>
                      {parts(weight, r).map((p) => ` + ${p}`)} → {r.bars} bars
                    </p>
                  ))}
                <p className="makes">
                  {prints
                    .filter((p) => p.cost.some(([what]) => what === kind))
                    .map((p) => p.name)
                    .join(", ") || (allPrints ? "No use at the printer" : null)}
                </p>
              </div>
            ))}
          </div>
        </>
      )}
      {prints.length > 0 && (
        <>
          <h3 className="mt-8">What the printers ask for</h3>
          <table aria-label="Printer costs">
            <tbody>
              {printerCosts.map((p) => (
                <tr key={p.name}>
                  <th scope="row">{p.name}</th>
                  <td>{p.cost}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </section>
  );
}

function Well() {
  if (!wells) return null;
  const bed = 214;
  return (
    <figure className="system grid md:grid-cols-2 gap-6 items-center">
      <svg
        viewBox="0 0 360 290"
        role="img"
        aria-label="Turnstone stands on four legs above a buried bed. The drill goes straight down from the ship into it."
      >
        <path d="M0 92H360V290H0Z" fill="#3a2f27" />
        <path d="M0 126Q90 118 180 128T360 122V290H0Z" fill="#2a2523" />
        <ellipse cx="180" cy={bed + 12} rx="96" ry="22" fill="#c8893e" />
        <ellipse cx="180" cy={bed + 12} rx="96" ry="22" fill="none" stroke="#ffc47d" />
        <path d="M112 62L124 38H232L254 62L244 74H118Z" fill="#c9d2d2" />
        <path d="M176 38V14H192V38" fill="none" stroke="#c9d2d2" strokeWidth="4" />
        <path
          d="M130 74L118 92M144 74L152 92M214 74L206 92M236 74L248 92"
          stroke="#a9bec8"
          strokeWidth="4"
        />
        <path d={`M184 74V${bed}`} stroke="#f5f3eb" strokeWidth="4" />
        <path d={`M30 92V${bed - 2}M24 92H36M24 ${bed - 2}H36`} stroke="#ffc47d" fill="none" />
        <g fontSize="15" fill="#f5f3eb">
          <text x="42" y="158">
            {wells.oil.shallow} to {wells.oil.deep} m
          </text>
          <text x="180" y={bed + 17} textAnchor="middle" fill="#0a131a">
            Oil or brine
          </text>
          <text x="180" y="272" textAnchor="middle">
            The drill reaches {wells.reach} m
          </text>
        </g>
      </svg>
      <figcaption>
        <h2>Stand over the bed</h2>
        <p>
          The hole is under the drill, not under your seat. WELL shows how far to move and how wide
          the bed is. One oil bed in five lies {wells.oil.tooDeep} m down, out of reach.
        </p>
      </figcaption>
    </figure>
  );
}

export default function Material({ id }: { id: string }) {
  if (id === "ores")
    return (
      <>
        <OreTable />
        <Recipes />
      </>
    );
  if (id === "liquids") return <Well />;
  return null;
}
