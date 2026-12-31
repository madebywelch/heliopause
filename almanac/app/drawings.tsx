import { order, round, system } from "../lib/source";

const tint = {
  vesper: "#92c69e",
  ochre: "#d88859",
  lumen: "#88dbdc",
  rime: "#deeaf1",
  cinder: "#d8b8a1",
};
const names = (id: string) => id[0].toUpperCase() + id.slice(1);
// From the star outwards.
const ring = ["ochre", "vesper", "lumen", "rime"] as const;

const places = [
  [0, "Equator", "#ffc47d"],
  [45, "Halfway", "#f5f3eb"],
  [90, "Cold pole", "#88dbdc"],
] as const;
export const hours = ["Noon", "Sunset", "Midnight"];
export function temperatures(id: string) {
  if (!system) return [];
  const w = system.world(id);
  return places.map(([latitude, place, colour]) => ({
    place,
    colour,
    values: [0, 0.25, 0.5].map((turn) => `${round(w.celsius(latitude, turn))} °C`),
  }));
}

// Open ground over one day at three latitudes. The scale is the same on every page.
export function Climate({ id }: { id: string }) {
  if (!system) return null;
  const { world, suit } = system;
  const w = world(id);
  const x = (t: number) => 66 + t * 280;
  const y = (c: number) => 22 + ((150 - c) / 250) * 250;
  const rows = temperatures(id);
  return (
    <figure className="system grid md:grid-cols-2 gap-6 items-center">
      <svg
        viewBox="0 0 360 306"
        role="img"
        aria-label={`Temperature on ${names(id)} over one day.`}
      >
        <rect
          x={x(0)}
          y={y(suit.high)}
          width={x(1) - x(0)}
          height={y(suit.low) - y(suit.high)}
          fill="#1b3b3e"
        />
        <g className="climate-labels" stroke="#30424e" fill="#a9bec8" fontSize="12">
          {[150, 100, 50, 0, -50, -100].map((c) => (
            <g key={c}>
              <path d={`M${x(0)} ${y(c)}H${x(1)}`} />
              <text x={x(0) - 6} y={y(c)} dy="0.35em" textAnchor="end" stroke="none">
                {round(c)}°
              </text>
            </g>
          ))}
          {["Sunrise", "Noon", "Sunset", "Midnight"].map((label, i) => (
            <text
              key={label}
              x={x(i / 4)}
              y="298"
              className={i % 2 === 0 ? "max-md:hidden" : undefined}
              textAnchor={i ? "middle" : "start"}
              stroke="none"
            >
              {label}
            </text>
          ))}
        </g>
        {places.map(([latitude, , colour]) => (
          <path
            key={latitude}
            fill="none"
            stroke={colour}
            strokeWidth="2.5"
            d={Array.from(
              { length: 97 },
              (_, i) =>
                `${i ? "L" : "M"}${x(i / 96).toFixed(1)} ${y(w.celsius(latitude, i / 96 - 0.25)).toFixed(1)}`,
            ).join("")}
          />
        ))}
      </svg>
      <figcaption>
        <h2>Heat and cold</h2>
        <table aria-label={`Temperature on ${names(id)} by place and hour`}>
          <thead>
            <tr>
              <th scope="col">Sea level</th>
              {hours.map((h) => (
                <td key={h}>{h}</td>
              ))}
            </tr>
          </thead>
          <tbody>
            {rows.map(({ place, colour, values }) => (
              <tr key={place}>
                <th scope="row">
                  <span aria-hidden="true" style={{ color: colour }}>
                    ━{" "}
                  </span>
                  {place}
                </th>
                {values.map((value, i) => (
                  <td key={hours[i]}>{value}</td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
        <p className="mt-4">
          In the green band, {round(suit.low)} to {round(suit.high)} °C, the field suit costs no
          extra air. Every 100 m uphill is 2 °C colder, and one region can be milder than the next.
        </p>
      </figcaption>
    </figure>
  );
}

// True sizes, true distances, true paths. One unit is 1,000 km.
export function TrueOrbits() {
  if (!system?.orbits) return null;
  const {
    world,
    orbits: { paths },
    starRadius,
  } = system;
  const line = (p: [number, number][]) =>
    p.map(([a, b], i) => `${i ? "L" : "M"}${a.toFixed(1)} ${b.toFixed(1)}`).join("");
  return (
    <svg
      viewBox="-425 -425 850 850"
      role="img"
      aria-label="The orbits seen from above, everything to scale."
    >
      {order.map((id, i) => (
        <path
          key={id}
          d={line(paths.lines[i])}
          fill="none"
          stroke={tint[id]}
          strokeWidth="1"
          opacity=".6"
        />
      ))}
      <circle cx={paths.first[5][0]} cy={paths.first[5][1]} r={starRadius / 1000} fill="#ffc47d" />
      {order.map((id, i) => {
        const [a, b] = paths.first[i];
        const r = (id === "cinder" ? 800 : world(id).diameter) / 2000;
        const moon = id === "rime" || id === "cinder";
        return (
          <g key={id} fill={tint[id]}>
            <circle cx={a} cy={b} r={r} />
            <text
              x={a + (moon ? -14 : 14)}
              y={b + (moon ? -8 : 10)}
              textAnchor={moon ? "end" : "start"}
              className="orbit-name"
            >
              {names(id)}
            </text>
          </g>
        );
      })}
    </svg>
  );
}

// Distances squeezed, so that names and numbers fit. The globes are true to one another.
// On a screen 320 px wide one unit is 0.8 px: 20 is the size of body text.
export function ReadableOrbits() {
  if (!system) return null;
  const { world, months } = system;
  const rows = [
    ["ochre", 98, null],
    ["vesper", 188, ["cinder", 800, months.cinder]],
    ["lumen", 302, ["rime", world("rime").diameter, months.rime]],
  ] as const;
  const size = (km: number) => km / 230;
  return (
    <svg
      viewBox="0 0 360 370"
      role="img"
      aria-label="The star, its planets and their moons in order."
      style={{ maxWidth: 440 }}
      fontSize="20"
      fill="#a9bec8"
    >
      <circle cx="78" cy="-44" r="70" fill="#ffc47d" />
      <text x="156" y="22" fill="#f5f3eb">
        The star
      </text>
      {rows.map(([id, y, moon]) => (
        <g key={id}>
          <path d={`M4 ${y - 12}Q78 ${y + 12} 152 ${y - 12}`} fill="none" stroke="#557481" />
          {moon && (
            <>
              <ellipse
                cx="78"
                cy={y}
                rx="46"
                ry="12"
                fill="none"
                stroke="#557481"
                strokeDasharray="2 4"
              />
              <circle cx="122" cy={y - 4} r={size(moon[1])} fill={tint[moon[0]]} />
            </>
          )}
          <circle cx="78" cy={y} r={size(world(id).diameter)} fill={tint[id]} />
          <text x="156" y={y - 16} fill={tint[id]}>
            {names(id)}
          </text>
          <text x="156" y={y + 8}>
            {round(world(id).distance)} km out
          </text>
          <text x="156" y={y + 32}>
            {round(world(id).day)} h a turn
          </text>
          {moon && (
            <text x="156" y={y + 56}>
              <tspan fill={tint[moon[0]]}>{names(moon[0])}</tspan>, {round(moon[2])} h around
            </text>
          )}
        </g>
      ))}
    </svg>
  );
}

export function worldRows() {
  if (!system) return [];
  const { facts } = system;
  const all = ring.map((id) => facts(id));
  return all[0].map(([label, , unit], i) => ({
    label: i < 8 ? `${label}, ${unit}` : label,
    values: all.map((f) => f[i][1]),
  }));
}
export const worldNames = ring.map(names);
export function Compare() {
  if (!system) return null;
  return (
    <section className="chart" id="compare">
      <h2>Side by side</h2>
      <table className="compare" aria-label="The three planets and Rime compared">
        <thead>
          <tr>
            <td />
            {ring.map((id) => (
              <th scope="col" key={id}>
                <a href={`/almanac/${id}/`}>{names(id)}</a>
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {worldRows().map(({ label, values }) => (
            <tr key={label}>
              <th scope="row">{label}</th>
              {values.map((value, i) => (
                <td key={ring[i]} className={label === "Life" ? "life" : undefined}>
                  {label === "Life" && (
                    <span aria-hidden="true" className="hidden">
                      {worldNames[i]}
                    </span>
                  )}
                  {value}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  );
}

export function System() {
  if (!system) return null;
  const { world } = system;
  return (
    <>
      <figure className="system grid md:grid-cols-2 gap-6 items-center">
        <ReadableOrbits />
        <figcaption>
          <h2>In order</h2>
          <p>
            The globes are true to one another in size. The distances are squeezed. No planet or
            moon spins: a planet’s day is one turn around the star, and a moon has the day of its
            planet.
          </p>
        </figcaption>
      </figure>
      {system.orbits && (
        <figure className="system grid md:grid-cols-2 gap-6 items-center">
          <TrueOrbits />
          <figcaption>
            <h2>In true proportion</h2>
            <p>
              The dots are the real size of the planets, moons and star. From Vesper to Lumen there
              is room for{" "}
              {round(
                (world("lumen").distance - world("vesper").distance) / world("lumen").diameter,
              )}{" "}
              globes as wide as Lumen. The wavy lines are the ways of Rime and Cinder, which circle
              a planet while it circles the star.
            </p>
          </figcaption>
        </figure>
      )}
      <Compare />
    </>
  );
}
