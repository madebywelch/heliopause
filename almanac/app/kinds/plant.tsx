import { ranges } from "../../lib/ground";
import { round } from "../../lib/source";

// Where plants stand, by the warmth of the place. The scale is the same for both worlds.
export default function PlantRanges({ id }: { id: string }) {
  const rows = ranges?.[id];
  if (!rows) return null;
  const x = (c: number) => 14 + ((Math.min(24, c) + 10) / 34) * 332;
  const said = ([a, , , d]: number[]) =>
    d === Number.POSITIVE_INFINITY ? `above ${round(a)} °C` : `${round(a)} to ${round(d)} °C`;
  return (
    <figure className="system grid md:grid-cols-2 gap-6 items-center">
      <svg
        viewBox={`0 0 360 ${rows.length * 44 + 40}`}
        role="img"
        aria-label={rows.map(([name, r]) => `${name}: ${said(r)}.`).join(" ")}
      >
        {[-10, 0, 10, 20].map((c) => (
          <g key={c}>
            <path d={`M${x(c)} 20V${rows.length * 44 + 20}`} stroke="#30424e" />
            <text
              x={x(c)}
              y="13"
              fontSize="13"
              fill="#a9bec8"
              textAnchor={c === -10 ? "start" : "middle"}
            >
              {round(c)}°
            </text>
          </g>
        ))}
        {rows.map(([name, [a, b, c, d]], i) => {
          const y = i * 44 + 46;
          return (
            <g key={name}>
              <text x={x(a) + 2} y={y - 5} fontSize="15" fill="#f5f3eb">
                {name}
              </text>
              <path
                d={`M${x(a)} ${y + 14}L${x(b)} ${y}H${x(c)}L${x(d)} ${y + 14}Z`}
                fill="#5f9c79"
              />
            </g>
          );
        })}
      </svg>
      <figcaption>
        <h2>Cold decides</h2>
        <p>
          {id === "lumen-plants"
            ? "The scale is the mean temperature of a place over the year. A slope means the plant thins out there."
            : "The scale lies halfway between the yearly mean of a place and its coldest hour. A slope means the plant thins out there. Climb a hill and you see them go in this order."}
        </p>
        <ul className="mt-4">
          {rows.map(([name, r]) => (
            <li key={name}>
              {name}: {said(r)}
            </li>
          ))}
        </ul>
      </figcaption>
    </figure>
  );
}
