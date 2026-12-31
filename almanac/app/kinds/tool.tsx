import { hose, sealing } from "../../lib/ground";
import { round } from "../../lib/source";

function HoseWork() {
  if (!hose) return null;
  const ground = "#6b5136";
  const panels = [
    {
      name: "Take",
      key: "Tap or hold left",
      note: `Reaches ${hose.reach} m`,
      draw: <path d="M0 50H34Q56 92 80 50H120V100H0Z" fill={ground} />,
    },
    {
      name: "Give",
      key: "Hold right button",
      note: `Banks lie at ${round(hose.heap)}°`,
      draw: <path d="M0 70H18L56 40H66L104 70H120V100H0Z" fill={ground} />,
    },
    {
      name: "Level",
      key: "R, stand still, hold left",
      note: "Cuts orange, fills blue",
      draw: (
        <>
          <path d="M0 60H120V100H0Z" fill={ground} />
          <path d="M8 60Q32 30 56 60Z" fill="#e58a3c" />
          <path d="M62 60Q88 88 114 60Z" fill="#4f9fd6" />
        </>
      ),
    },
    {
      name: "Tunnel",
      key: "R, walk forward, hold left",
      note: "2 m wide, 2.5 m high",
      draw: (
        <>
          <path d="M20 22H120V100H0V82H20Z" fill={ground} />
          <path d="M20 40H92V82H20Z" fill="#0a131a" />
        </>
      ),
    },
  ];
  return (
    <figure className="system">
      <div className="grid grid-cols-2 md:grid-cols-4 gap-6">
        {panels.map((p) => (
          <div key={p.name}>
            <svg viewBox="0 0 120 100" aria-hidden="true">
              {p.draw}
            </svg>
            <h3>{p.name}</h3>
            <p>{p.key}</p>
            <p>{p.note}</p>
          </div>
        ))}
      </div>
    </figure>
  );
}

function FoamClock() {
  if (!sealing) return null;
  const { dry } = sealing;
  const x = (minute: number) => 14 + (minute / dry) * 332;
  const spans = [
    ["Soft", 0, sealing.firm, "#88dbdc"],
    ["Bears your weight", sealing.firm, sealing.bears, "#92c69e"],
    ["Crumbles", sealing.bears, sealing.dry, "#d88859"],
  ] as const;
  return (
    <figure className="system grid md:grid-cols-2 gap-6 items-center">
      <svg
        viewBox="0 0 360 118"
        role="img"
        aria-label={`Foam is soft for ${round(sealing.firm)} minute, bears weight until about minute ${round(sealing.bears)}, then crumbles until minute ${round(sealing.dry)}.`}
      >
        {spans.map(([name, a, b, colour], i) => (
          <g key={name}>
            <path d={`M${x(a)} 44H${x(b)}V72H${x(a)}Z`} fill={colour} />
            <text
              x={i === 0 ? x(a) : (x(a) + x(b)) / 2}
              y="34"
              fontSize="15"
              fill="#f5f3eb"
              textAnchor={i === 0 ? "start" : "middle"}
            >
              {name}
            </text>
          </g>
        ))}
        <g fontSize="14" fill="#a9bec8">
          <text x={x(0)} y="96">
            0
          </text>
          <text x={x(sealing.firm)} y="96" textAnchor="middle">
            {round(sealing.firm)}
          </text>
          <text x={x(sealing.bears)} y="96" textAnchor="middle">
            {round(sealing.bears)}
          </text>
          <text x={x(sealing.dry)} y="96" textAnchor="end">
            {round(sealing.dry)} min
          </text>
        </g>
      </svg>
      <figcaption>
        <h2>Ten minutes</h2>
        <p>
          That is a mild day. Heat dries foam up to twice as fast, and in the cold it takes up to
          twice as long. Over a hole it leaves a welded plate for good. Anywhere else nothing stays.
        </p>
      </figcaption>
    </figure>
  );
}

export default function Tool({ id }: { id: string }) {
  if (id === "soil-hose") return <HoseWork />;
  if (id === "sealing-foam") return <FoamClock />;
  return null;
}
