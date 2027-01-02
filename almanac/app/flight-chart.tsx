import type { ReactNode } from "react";
import styles from "./flight-chart.module.css";

// Runtime/KeyMap.cs, Hands.cs (Foot and Flight), FlightSettings.cs (mouse steering).
const pads = {
  E: "Square",
  F: "Triangle",
  X: "Circle",
  I: "D-pad left",
  L: "D-pad up",
  Space: "R2",
  C: "L2",
  W: "left stick",
  WASD: "left stick",
  Mouse: "right stick",
  N: "D-pad down",
  Tab: "D-pad down",
  R: "D-pad down",
};
const faces: Record<string, string> = { Square: "□", Circle: "○", Triangle: "△" };
function Pad({ name }: { name: string }) {
  return (
    <kbd
      aria-label={name}
      data-face={faces[name]}
      className={`${styles.pad} ${faces[name] ? styles.face : styles.stick}`}
    >
      {name}
    </kbd>
  );
}

function Control({ input }: { input: keyof typeof pads }) {
  const pad = pads[input];
  return (
    <span className={styles.pair}>
      {input === "WASD" ? [...input].map((k) => <kbd key={k}>{k}</kbd>) : <kbd>{input}</kbd>}
      or
      <Pad name={pad} />
    </span>
  );
}

const gold = "#ffc47d";
const ice = "#98e4e5";
function Swift({ x, y, legs = false }: { x: number; y: number; legs?: boolean }) {
  return (
    <g transform={`translate(${x} ${y})`}>
      {legs && (
        <path d="M-19 7l-5 11h-5m48-11 5 11h5" fill="none" stroke="#c9d8dc" strokeWidth="3" />
      )}
      <path d="M-37 -6L-21 -17H13Q28 -17 38 2L30 10H-28Z" fill="#ecddc8" />
      <path d="M-34 0H37L30 11H-27Z" fill="#e37337" />
      <path d="M14 -15Q27 -14 34 -2H17Z" fill="#377989" />
      <path d="M-43 -13H5L11 -7V2H-39Z" fill="#a7bac3" />
      <path d="M-38 -10H3L6 -7H-37Z" fill="#ebf2ef" />
      <path d="M-35 3H5" stroke="#385260" strokeWidth="4" />
    </g>
  );
}
function Arrow({ d }: { d: string }) {
  return <path d={d} fill="none" stroke={gold} strokeWidth="3" markerEnd="url(#flight-arrow)" />;
}
const ore = (
  <path d="M180 43l18 -9 18 9 -18 9Z M180 51l18 9 18 -9" fill="none" stroke={ice} strokeWidth="3" />
);
const surface = (
  <>
    <path d="M0 92L55 61L77 77L152 49L240 91V120H0Z" fill="#1e4049" />
    <path d="M0 103L27 91L90 102L164 95L240 101V120H0Z" fill="#31564b" />
    <path
      d="M10 99L23 74H18L26 57L36 75H31L43 99ZM204 103L216 81H212L220 65L236 103Z"
      fill="#56856a"
    />
    <path d="M0 105Q110 97 240 106V120H0Z" fill="#638869" />
  </>
);
type Step = {
  title: string;
  drawing: ReactNode;
  action: ReactNode;
  result: string;
  interior?: boolean;
};
const steps: Step[] = [
  // JourneyStart.WakeInSwift, Berth.Morning, QuestWindow.HelmMark.
  {
    title: "Open the cabin door",
    interior: true,
    drawing: (
      <>
        <path d="M0 100L67 85H173L240 100V120H0Z" fill="#36515c" />
        <rect
          x="88"
          y="12"
          width="64"
          height="88"
          rx="7"
          stroke="#839ba4"
          strokeWidth="5"
          fill="#915e40"
        />
        <path d="M95 21H145V34H95Z" fill="#25414b" />
        <path d="M127 59H142" stroke={gold} strokeWidth="4" />
        <path d="M0 78H54L70 95H0Z" fill="#ead9b7" />
        <Arrow d="M194 45L155 58" />
      </>
    ),
    action: (
      <>
        You stand up automatically facing the cabin door. At “Open”, tap <Control input="E" />. Walk
        with <Control input="WASD" />. Look with <Control input="Mouse" />.
      </>
    ),
    result: "The door slides open. Follow the gold Door mark to the side door for First iron.",
  },
  {
    title: "Take the helm",
    interior: true,
    drawing: (
      <>
        <path d="M0 100H240V120H0Z" fill="#36515c" />
        <path d="M88 74V99M150 66V99" stroke="#8ba2ad" strokeWidth="9" />
        <path d="M55 28H71L80 64H116V80H67Z" fill="#df823f" />
        <path d="M129 45H186V70H129Z" fill="#647d88" />
        <path d="M135 50H158V64H135ZM162 50H180V64H162Z" fill={ice} />
        <Arrow d="M118 21L94 51" />
      </>
    ),
    action: (
      <>
        At “Find graphite”, return through Swift’s side door. At “Open”, tap <Control input="E" />.
        Follow “Helm door” and open it the same way. Aim at the pilot seat and tap{" "}
        <Control input="E" />.
      </>
    ),
    result: "The flight screens come into view.",
  },
  // QuestText.FlightStep, SurfaceInstruction and Avionics.cs.
  {
    title: "Find Graphite",
    interior: true,
    drawing: (
      <>
        <rect
          x="18"
          y="14"
          width="204"
          height="92"
          rx="9"
          fill="#173e49"
          stroke="#64818b"
          strokeWidth="3"
        />
        <path d="M40 88A68 68 0 0 1 176 88M66 88A42 42 0 0 1 150 88" stroke="#47737a" fill="none" />
        <Arrow d="M108 89L169 53" />
        {ore}
      </>
    ),
    action: (
      <>
        If the right screen shows Wildlife, switch to Ore. Press <kbd>N</kbd> or choose{" "}
        <Pad name={pads.N} /> → More → Scanner mode. No mark yet? Press <kbd>Tab</kbd> or choose{" "}
        <Pad name={pads.Tab} /> → More → Scan pulse.
      </>
    ),
    result: "Look for two stacked layers beside Graphite.",
  },
  {
    title: "Start the engines",
    drawing: (
      <>
        <Swift x={120} y={82} legs />
        <path d="M82 47L72 34M120 43V24M158 47L168 34" stroke={gold} strokeWidth="4" />
      </>
    ),
    action: (
      <>
        At ENGINE OFF, tap <Control input="I" /> once. Wait for the engines to spin up.
      </>
    ),
    result: "ENGINE STARTING changes to ENGINE RUNNING.",
  },
  {
    title: "Clear the trees",
    drawing: (
      <>
        <Swift x={120} y={30} legs />
        <Arrow d="M59 89V26" />
        <path d="M106 51V76M119 51V84M132 51V76" stroke={ice} strokeWidth="3" />
      </>
    ),
    action: (
      <>
        Hold <Control input="Space" /> to lift off. Keep holding while the visor says to climb, then
        release. Once clear, fold the legs with <Control input="L" /> before flying fast.
      </>
    ),
    result: "The trees drop below you. Folded legs show GEAR UP.",
  },
  {
    title: "Turn toward the mark",
    drawing: (
      <>
        <Swift x={65} y={48} />
        <Arrow d="M116 45Q135 30 162 40" />
        {ore}
      </>
    ),
    action: (
      <>
        Steer with <Control input="Mouse" /> until the Graphite arrow is straight ahead. Hold{" "}
        <kbd>W</kbd> or push the <Pad name={pads.W} /> forward.
      </>
    ),
    result: "The distance to Graphite falls.",
  },
  {
    title: "Coast",
    drawing: (
      <>
        <Swift x={90} y={44} />
        <path d="M22 38H39M9 48H39M137 44H170" stroke={ice} strokeWidth="3" strokeDasharray="6 5" />
        {ore}
      </>
    ),
    action: (
      <>
        At “Coast” or “Get ready to brake”, release <kbd>W</kbd> or centre the{" "}
        <Pad name="left stick" />. Let go of climb and descent. Wait out any countdown.
      </>
    ),
    result: "Swift keeps moving. Listen for the brake warning.",
  },
  {
    title: "Brake once",
    drawing: (
      <>
        <Swift x={100} y={45} />
        <Arrow d="M196 43H155" />
        <path d="M100 62V98" stroke={ice} strokeDasharray="4 5" strokeWidth="2" />
      </>
    ),
    action: (
      <>
        Release thrust first. When asked to brake, tap <Control input="X" /> once. Already BRAKING?
        Wait. A second Circle tap releases the hold.
      </>
    ),
    result:
      "Speed falls. At HOLD, you’re hovering. If you missed the mark, follow the arrow again.",
  },
  // QuestText.LandingStep: high approach with gear up can precede the gear prompt.
  {
    title: "Descend over flat ground",
    drawing: (
      <>
        <Swift x={119} y={25} />
        <Arrow d="M119 46V80" />
        <path d="M64 100H174" stroke={gold} strokeWidth="4" />
      </>
    ),
    action: (
      <>
        With GEAR UP, follow the visor. When asked to descend, hold <Control input="C" />. Release
        to coast down. Brake again only on a fresh tap prompt.
      </>
    ),
    result: "Height falls. Watch for “Lower the landing gear”.",
  },
  {
    title: "Check the legs",
    drawing: (
      <>
        <Swift x={120} y={45} legs />
        <Arrow d="M70 48V76" />
        <Arrow d="M170 48V76" />
      </>
    ),
    action: (
      <>
        At GEAR 4/4, leave the legs down. Only at GEAR UP and “Lower the landing gear”, tap{" "}
        <Control input="L" /> once.
      </>
    ),
    result: "GEAR 4/4 confirms all four legs are down and intact.",
  },
  {
    title: "Touch down",
    drawing: (
      <>
        <Swift x={120} y={82} legs />
        <Arrow d="M57 31V84" />
        <path d="M81 102H161" stroke={gold} strokeWidth="3" />
      </>
    ),
    action: (
      <>
        Follow the visor over flat, dry ground. At “Tap”, tap <Control input="C" /> briefly. At
        “Hold”, hold only <Control input="C" /> until touchdown. Release early to hover.
      </>
    ),
    // Avionics.cs replaces LANDED with BoardingSteps.FlightState on dry ground.
    result: "On the ground, look for STEPS DEPLOYING or STEPS DOWN and “Leave the helm”.",
  },
  // Expedition.cs: a second attempt to leave while hovering overrides the height warning.
  {
    title: "Leave the helm",
    interior: true,
    drawing: (
      <>
        <path d="M0 100H240V120H0Z" fill="#36515c" />
        <path d="M74 74V99" stroke="#8ba2ad" strokeWidth="9" />
        <path d="M41 28H57L66 64H102V80H53Z" fill="#df823f" />
        <path d="M150 100V22H208V100" fill="#447080" stroke="#839ba4" strokeWidth="5" />
        <path d="M153 81L181 61L205 76V99H153Z" fill="#638869" />
        <Arrow d="M94 49H166" />
      </>
    ),
    action: (
      <>
        Once landed, tap <Control input="F" /> to stand. If “Still” shows a height, you’re hovering.
        Stay seated and finish landing.
      </>
    ),
    result: "On your feet, follow the arrow to the side door.",
  },
];

export function Flight() {
  return (
    <section className="chart" id="flight">
      <h2>Takeoff and landing</h2>
      <p>
        Fly Swift to the Graphite mark on Vesper. Use the default keyboard and mouse or a
        PlayStation controller.
      </p>
      <svg width="0" height="0" className="absolute" aria-hidden="true">
        <marker
          id="flight-arrow"
          viewBox="0 0 10 10"
          refX="5"
          refY="5"
          markerWidth="4"
          markerHeight="4"
          orient="auto"
        >
          <path d="M0 0L10 5L0 10Z" fill={gold} />
        </marker>
      </svg>
      <ol className={`steps grid sm:grid-cols-2 lg:grid-cols-3 gap-8 ${styles.list}`}>
        {steps.map((s) => (
          <li key={s.title}>
            <svg className={styles.scene} viewBox="0 0 240 120" aria-hidden="true">
              {!s.interior && surface}
              {s.drawing}
            </svg>
            <h3>{s.title}</h3>
            <p>{s.action}</p>
            <p className="sign">{s.result}</p>
          </li>
        ))}
      </ol>
      <p className={`mt-6 ${styles.list}`}>
        Tipped over? Press <kbd>R</kbd> or choose <Pad name={pads.R} /> → More → Level the ship.
        Leave the steering alone until Swift levels out.
      </p>
    </section>
  );
}
