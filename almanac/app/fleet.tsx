import type { Entry } from "../lib/catalog";
import { pilotHeight } from "../lib/ships";

export const columns = [
  "Work",
  "Cargo",
  "Length",
  "Dry mass",
  "Main thrust",
  "Ore scan",
  "Crew seats",
];
export function comparison(entries: Record<string, Entry>) {
  const fleet = Object.entries(entries).filter(([, e]) => e.kind === "Ship");
  if (!fleet.some(([, e]) => e.facts.some(([key]) => key === "Length"))) return [];
  return fleet.map(([id, e]) => {
    const fact = (key: string) =>
      e.facts
        .find(([label]) => label === key)
        ?.slice(1)
        .join(" ");
    return {
      id,
      name: e.name,
      cells: [
        e.ship?.work,
        fact("Rated load") ?? fact("New journey load") ?? fact("Cargo"),
        fact("Length"),
        fact("Dry mass"),
        fact("Main thrust"),
        fact("Ore scan range"),
        fact("Crew seats"),
      ],
    };
  });
}

export default function Fleet({ entries }: { entries: Record<string, Entry> }) {
  const fleet = comparison(entries);
  if (!fleet.length) return null;
  return (
    <section className="fleet my-12" id="ships">
      <h2>Choose a ship</h2>
      <p>
        In solo play on a planet, press F4 to try a ship on Vesper. Choose Return to journey to
        resume your flight. Test flights are temporary.
      </p>
      <div className="my-6 grid gap-6 md:grid-cols-2 lg:hidden">
        {fleet.map(({ id, name, cells }) => (
          <div key={id}>
            <h3>
              <a href={`/almanac/${id}/`}>{name}</a>
            </h3>
            <dl>
              {columns.map((c, i) => (
                <div key={c} className="flex justify-between gap-4 border-b border-(--rule) py-1">
                  <dt className="shrink-0 text-(--rain)">{c}</dt>
                  <dd className="text-right tabular-nums">{cells[i]}</dd>
                </div>
              ))}
            </dl>
          </div>
        ))}
      </div>
      <div className="my-6 hidden lg:block">
        <table className="w-full" aria-label="Ship comparison">
          <thead>
            <tr>
              <th scope="col">Ship</th>
              {columns.map((c) => (
                <th scope="col" key={c}>
                  {c}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {fleet.map(({ id, name, cells }) => (
              <tr key={id}>
                <th scope="row">
                  <a href={`/almanac/${id}/`}>{name}</a>
                </th>
                {columns.map((c, i) => (
                  <td key={c}>{cells[i]}</td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p>
        Swift’s rating applies to a new journey. Loads include supplies and gear. Above its rating a
        ship climbs slowly, and at twice the rating it stays on the ground on Vesper. All ships fly
        on battery power. The reactor recharges the battery when demand falls. You never need to buy
        fuel.
      </p>
    </section>
  );
}

export function Scale({ ship }: { ship: Entry }) {
  if (pilotHeight === null || !ship.facts.some(([key]) => key === "Length")) return null;
  const measure = (key: string) => {
    const value = Number(ship.facts.find(([label]) => label === key)?.[1]);
    if (!(value > 0)) throw Error(`Missing ${key} for ${ship.name}`);
    return value;
  };
  const length = measure("Length");
  const height = measure("Parked height");
  const x = length + 1.6;
  return (
    <figure className="my-8">
      <svg
        aria-hidden="true"
        className="w-full max-w-2xl"
        viewBox={`0 0 ${x + 1} ${height + 0.25}`}
      >
        <path
          d={ship.ship?.profile}
          transform={`scale(${length / 100} ${height / 30})`}
          fill="#88dbdc"
          fillRule="evenodd"
        />
        <g transform={`translate(${x} ${height - pilotHeight})`} fill="#ffc47d">
          <circle cy=".18" r=".18" />
          <path d="M-.19 .4H.19L.33 1H.21L.16 .78 .19 1.76H.04L0 1.1 -.04 1.76H-.19L-.16 .78 -.21 1H-.33Z" />
        </g>
        <path d={`M0 ${height + 0.1}h${x + 1}`} stroke="#a9bec8" strokeWidth=".06" />
      </svg>
      <figcaption>
        Approximate profile of {ship.name} ({length} m long, {height} m high) beside a {pilotHeight}{" "}
        m pilot. Steps and ramps excluded.
      </figcaption>
    </figure>
  );
}
