import { animal, fauna } from "../lib/fauna";
import { shapes } from "../lib/shapes";
import { round } from "../lib/source";

type Profile = { id: Id; a: NonNullable<ReturnType<typeof animal>> };
type Id = keyof typeof shapes;
export const isAnimal = (id: string): id is Id => Object.hasOwn(shapes, id);
const names = (id: string) => id[0].toUpperCase() + id.slice(1);
const colours: Record<string, string> = {
  Drink: "#88dbdc",
  Graze: "#92c69e",
  Lie: "#557481",
  Watch: "#ffc47d",
  Ambush: "#d88859",
};

// Both bodies at 84 units to the metre. Editor/Shipyard.cs sets the pilot to 1.76 m.
function Size({ id, a }: Profile) {
  return (
    <svg viewBox="0 0 360 196" role="img" aria-label={`A pilot of 1.76 m beside a ${names(id)}.`}>
      <path stroke="#557481" d="M0 160H360" />
      <path
        fill="#88dbdc"
        d="M34 35H50L59 41 64 87 57 88 51 54 53 96 57 156 60 160H46L42 99 38 160H24L27 156 31 96 33 54 27 88 20 87 25 41Z M31 23a11 11 0 1 0 22 0a11 11 0 1 0 -22 0"
        transform="translate(-20 0)"
      />
      <path
        fill="#ffc47d"
        d={shapes[id]}
        transform={`translate(54 160) scale(${(0.84 * a.scale).toFixed(3)})`}
      />
      <g fontSize="17" fill="#f5f3eb">
        <text x="0" y="184">
          Pilot
        </text>
        <text x="70" y="184">
          {names(id)}
        </text>
      </g>
    </svg>
  );
}

// Seen from above, the nose to the top.
function Sight({ id, a }: Profile) {
  const far = 104;
  const near = (far * a.leave) / a.look;
  const half = (a.view / 2) * (Math.PI / 180);
  const [x, y] = [far * Math.sin(half), -far * Math.cos(half)];
  const large = a.view > 180 ? 1 : 0;
  return (
    <svg
      viewBox="0 0 360 240"
      role="img"
      aria-label={`Seen from above, a ${names(id)} sees ${a.view} degrees around. It notices a walker at ${a.look} m and runs at ${a.leave} m.`}
    >
      <g transform="translate(116 120)">
        <circle r={far} fill="none" stroke="#557481" strokeDasharray="3 5" />
        <path
          d={`M0 0L${-x} ${y}A${far} ${far} 0 ${large} 1 ${x} ${y}Z`}
          fill="#88dbdc"
          opacity=".28"
        />
        <circle r={near} fill="none" stroke="#ffc47d" strokeWidth="2" />
        <path d="M0 -13L6 9L0 5L-6 9Z" fill="#f5f3eb" />
      </g>
      <g fontSize="17">
        <text x="238" y="92" fill="#88dbdc">
          Sees you
        </text>
        <text x="238" y="112" fill="#f5f3eb">
          {a.look} m
        </text>
        <text x="238" y="150" fill="#ffc47d">
          Runs
        </text>
        <text x="238" y="170" fill="#f5f3eb">
          {a.leave} m
        </text>
      </g>
    </svg>
  );
}

function Day({ a }: Profile) {
  const { day } = a;
  let at = 0;
  return (
    <>
      <svg viewBox="0 0 360 40" aria-hidden="true">
        {day.map((s) => {
          const x = at * 360;
          at += s.share;
          return <rect key={x} x={x} width={s.share * 360 - 2} height="40" fill={colours[s.act]} />;
        })}
      </svg>
      <ol className="day">
        {day.map((s, i) => (
          <li key={`${i}${s.act}`}>
            <span aria-hidden="true" style={{ color: colours[s.act] }}>
              ■{" "}
            </span>
            {s.word} {round(s.share * 100)}%
          </li>
        ))}
      </ol>
    </>
  );
}

const sight: Record<Id, string> = {
  reedhart: "Even from behind, it can hear your steps and catch your scent on the wind.",
  frostback: "It is slow to worry. Stay beyond the inner ring and the herd grazes on.",
  ledgehorn: "It looks out further than any other animal here.",
  ferndiver:
    "At the outer ring it stands still. At the inner ring it is gone. In dim light both shrink by a fifth. Run at it and it goes at once.",
  riftstalker: "Her eyes face forward, so you can come up behind her. She runs from you too.",
};

export function Animal({ id }: { id: Id }) {
  const a = animal(id);
  if (!fauna || !a) return <FoodWeb />;
  const { roundMinutes } = fauna;
  return (
    <>
      <div className="system grid md:grid-cols-2 gap-10 items-start">
        <figure>
          <Size id={id} a={a} />
          <figcaption>
            <h2>Beside you</h2>
            <p>A grown {names(id)} and a pilot, drawn to the same scale.</p>
          </figcaption>
        </figure>
        <figure>
          <Sight id={id} a={a} />
          <figcaption>
            <h2>What it sees</h2>
            <p>
              {sight[id]}
              {id !== "ferndiver" &&
                " The distances are for a walk in daylight. Crouching cuts them to a third or less. A trike doubles them."}
            </p>
          </figcaption>
        </figure>
      </div>
      <section className="chart">
        <h2>{id === "ferndiver" ? "Between patrols" : "What it does all day"}</h2>
        <p className="mb-6">
          One round takes {Number(roundMinutes.toFixed(1))} minutes, then it starts again. These are
          the shares of its time without the walks in between.
          {id === "ferndiver" &&
            " Every two rounds, the pair spends about 10 minutes patrolling instead. When a calf lies hidden, both parents visit it each round."}
          {id === "reedhart" &&
            " Where there’s no open water, the herd grazes instead of drinking."}
        </p>
        <Day id={id} a={a} />
      </section>
      <FoodWeb />
    </>
  );
}

// Forage.cs (plants), FaunaThimbleback.cs (fallen sedge), FaunaHunt.cs (prey), KiteField.cs (the dead), ColonyField.cs (alarm).
const nodes: Record<string, [number, number, string, string?]> = {
  galekite: [84, 24, "Galekite", "/almanac/galekite/"],
  carrion: [84, 98, "Carrion"],
  riftstalker: [262, 74, "Riftstalker", "/almanac/riftstalker/"],
  reedhart: [50, 166, "Reedhart", "/almanac/reedhart/"],
  ledgehorn: [180, 166, "Ledgehorn", "/almanac/ledgehorn/"],
  stonepip: [306, 166, "Stonepip", "/almanac/stonepip/"],
  frostback: [112, 226, "Frostback", "/almanac/frostback/"],
  ferndiver: [250, 226, "Ferndiver", "/almanac/ferndiver/"],
  sedge: [70, 306, "Ribbon Sedge", "/almanac/vesper-plants/"],
  mat: [240, 306, "Lantern Mat", "/almanac/vesper-plants/"],
  thimbleback: [70, 366, "Thimbleback", "/almanac/thimbleback/"],
};
const plants = ["sedge", "mat"];
const eaten = [
  ["carrion", "galekite"],
  ["sedge", "reedhart"],
  ["sedge", "thimbleback"],
  ["mat", "frostback"],
  ["mat", "ledgehorn"],
  ["mat", "ferndiver"],
  ["reedhart", "riftstalker"],
  ["frostback", "riftstalker"],
  ["ledgehorn", "riftstalker"],
  ["ferndiver", "riftstalker"],
];
const feared = [
  ["riftstalker", "stonepip"],
  ["galekite", "stonepip"],
];

export function FoodWeb() {
  const line = ([a, b]: string[]) => {
    const [x0, y0] = nodes[a];
    const [x1, y1] = nodes[b];
    const down = y1 > y0 ? 1 : -1;
    return `M${x0} ${y0 + 15 * down}L${x1} ${y1 - 19 * down}`;
  };
  return (
    <figure className="system grid md:grid-cols-2 gap-6 items-center" id="food-web">
      <svg viewBox="0 0 360 390">
        <title>Who eats whom on Vesper. The text beside it says the same.</title>
        <defs>
          <marker
            id="eats"
            viewBox="0 0 8 8"
            refX="6"
            refY="4"
            markerWidth="7"
            markerHeight="7"
            orient="auto"
          >
            <path d="M0 0L8 4L0 8Z" fill="#ffc47d" />
          </marker>
        </defs>
        <g stroke="#ffc47d" strokeWidth="1.5" fill="none">
          {eaten.map((e) => (
            <path key={e.join()} d={line(e)} markerEnd="url(#eats)" />
          ))}
          {/* From the Thimbleback to the Riftstalker, around everybody else. */}
          <path d="M125 366H349Q357 366 357 358V82Q357 74 349 74H320" markerEnd="url(#eats)" />
        </g>
        <g stroke="#88dbdc" strokeWidth="1.5" strokeDasharray="3 5" fill="none">
          {feared.map((e) => (
            <path key={e.join()} d={line(e)} />
          ))}
        </g>
        {Object.entries(nodes).map(([id, [x, y, name, href]]) => {
          const wide = name.length * 8.6 + 14;
          const label = (
            <>
              <rect
                x={x - wide / 2}
                y={y - 15}
                width={wide}
                height="30"
                rx="4"
                fill={plants.includes(id) ? "#1b3b3e" : "#1c2a35"}
                stroke="#557481"
              />
              <text x={x} y={y + 6} textAnchor="middle" fontSize="16" fill="#f5f3eb">
                {name}
              </text>
            </>
          );
          return href ? (
            <a key={id} href={href}>
              {label}
            </a>
          ) : (
            <g key={id}>{label}</g>
          );
        })}
      </svg>
      <figcaption>
        <h2>Who eats whom</h2>
        <p>
          Reedharts look for Ribbon Sedge first, the other grazers for Lantern Mats. When they find
          none, they take the other. The Riftstalker hunts all four and snaps up Thimblebacks on her
          way. Galekites come down to the dead, and she walks to where they circle. Thimblebacks
          gather only fallen blades of sedge.
        </p>
        <p className="mt-4">
          The dashed lines are fear. Stonepips live in colonies and bolt into their burrows when
          either one comes near.
        </p>
      </figcaption>
    </figure>
  );
}
