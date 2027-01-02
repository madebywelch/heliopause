import type { ReactNode } from "react";
import { currentRequirements, macHelp, windowsAndLinux } from "../lib/platforms.mjs";
import { system } from "../lib/source";
import { deeds, keyboard, label, limits, type Place, suits } from "../lib/start";

export const download = "https://dl.playheliopause.com/HeliopauseSetup.exe";
// Runtime/Snapshots.cs, ShotReview.cs and SettingsMenu.cs.
export const shotReview =
  "Press U or Create on a PlayStation controller. Middle-click or press Create again while the shot number is visible. You can also choose Report a problem in the pause menu. If you have no picture, the game takes one. When flying with friends, close chat first. Crew pictures hide chat and instrument text. Select Read everything to see the full report, including your position and frame times. Add a note if you like. Nothing leaves your computer until you press Send. Look for “Arrived” to confirm delivery. We store reports privately and delete them when we no longer need them. To finish later, add a note and choose Close.";

// Runtime/FlightOptions.cs, SettingsTable.cs and RenderScale.cs.
export const refresh = windowsAndLinux
  ? "In Display, Match the screen times each frame to the screen refresh."
  : "In Display, Match the screen times each frame to the screen refresh. On Mac it switches on when you update older settings. You can turn it off again. On Mac you can keep Match the screen on and set Picture size to Automatic in Graphics. When the graphics chip falls behind, the scene softens to keep motion smooth. Instruments stay sharp. Raise Smallest automatic size to keep more detail.";

const Key = ({ children }: { children: ReactNode }) => <kbd>{children}</kbd>;

// README.md and Tools/Windows/build.sh describe the public download.
export const requirements = windowsAndLinux
  ? `${currentRequirements} ${macHelp}`
  : "The download is for Windows only. There is no download for Mac, Linux, consoles or phones. You need a PC with 64-bit Windows 10 or 11, an up-to-date driver for a graphics card that supports Direct3D 12 (level 12.1) or Vulkan, and internet for the first download.";

// Runtime/SessionDisplay.cs (confirmNew) and Journey.cs (Start, Keep).
export const replaceSave =
  "You can’t delete a save in the game, but choosing New journey or Creative and then Replace & start keeps a backup and starts a new flight.";

function Install() {
  return (
    <section className="chart" id="install">
      <h2>Get the game</h2>
      <p className="mb-6">{requirements}</p>
      <a className="button" href={download}>
        Download for Windows
      </a>
      <ol className="steps grid md:grid-cols-2 gap-8">
        <li>
          <h3>{windowsAndLinux ? "Open the Windows installer" : "Open the file"}</h3>
          <p>
            Check your browser’s downloads for <b>HeliopauseSetup.exe</b> from{" "}
            <b>dl.playheliopause.com</b>. If both match, double-click the file in Downloads.
          </p>
          <p>
            If “Windows protected your PC” says the app is unrecognized, choose <b>More info</b>.
            The launcher is unsigned. Choose <b>Run anyway</b> only if you trust the download. If
            Windows reports a threat or blocks the app, stop and leave protection on.
          </p>
        </li>
        <li>
          <h3>Install and play</h3>
          <p>
            Check the download size and choose <b>Install</b>. At “Ready to play”, choose{" "}
            <b>Play</b> to fly as a guest. To use your reserved pilot name, choose <b>Sign in</b>{" "}
            before you play. The first start takes longer than later ones.
          </p>
          <p>
            Next time, open <b>Heliopause</b> from the Start menu to check for updates. Downloads
            pause while you play and resume when you quit. If you chose <b>Pause</b>, choose{" "}
            <b>Resume</b> in the launcher.
          </p>
          <p>
            Choose <b>Make a report</b> to save a ZIP on your desktop. Review it before sharing.
          </p>
        </li>
      </ol>
      <p className="mt-6">
        On the title screen choose <b>New journey</b>. It starts beside red iron rock with enough
        supplies for a first furnace. <b>Creative</b> lets you build and print for free. Open
        Inventory and choose <b>Creative items</b> to add tools and materials to your pack. The game
        saves by itself, and <b>Continue</b> brings you back.
      </p>
      <p className="mt-6" id="replace-save">
        {replaceSave}
      </p>
    </section>
  );
}

const ground = "M0 104Q40 98 80 103T160 101V120H0Z";
const trees = "M4 104V84L-2 86L6 76L16 86L8 84V104ZM144 104V86L136 88L146 76L156 88L148 86V104Z";
const Van = ({ x, y, legs = true }: { x: number; y: number; legs?: boolean }) => (
  <g transform={`translate(${x} ${y})`}>
    {legs && <path d="M-15 0L-18 11M15 0L18 11" stroke="#a9bec8" strokeWidth="3" />}
    <path d="M-24 -4Q-24 -18 -12 -19H9Q22 -18 25 -5L20 2H-20Z" fill="#e5cbb8" />
    <path d="M-24 -5H12L18 2H-20Z" fill="#1f4c49" />
    <path d="M10 -16Q20 -15 23 -5L14 -4Z" fill="#88dbdc" />
  </g>
);
const Arrow = ({ d }: { d: string }) => (
  <path d={d} stroke="#ffc47d" strokeWidth="3" fill="none" markerEnd="url(#tip)" />
);
const flight: { name: string; keys: string[]; does: string; sign: string; draw: ReactNode }[] = [
  {
    name: "Sit down",
    keys: ["E"],
    does: "Walk to the left chair in front, the one with the screens. Look at it and press E.",
    sign: "You see the screens and the valley.",
    draw: (
      <>
        <path d="M56 40H70V76H98V88H56Z" fill="#c8693e" />
        <path d="M60 88V104M94 88V104" stroke="#a9bec8" strokeWidth="4" />
        <path d="M104 74L118 60" stroke="#a9bec8" strokeWidth="3" />
        <path d="M112 44H138V62H112Z" fill="#88dbdc" />
      </>
    ),
  },
  {
    name: "Start the engines",
    keys: ["I"],
    does: "At ENGINE OFF, press I or D-pad left.",
    sign: "The screen changes to ENGINE RUNNING.",
    draw: (
      <>
        <Van x={80} y={90} />
        <path d="M58 106V114M80 106V116M102 106V114" stroke="#ffc47d" strokeWidth="3" />
      </>
    ),
  },
  {
    name: "Rise",
    keys: ["Space"],
    does: "Hold Space or the right trigger until you clear the trees, then let go.",
    sign: "The ship keeps rising until you brake or air slows it.",
    draw: (
      <>
        <Van x={80} y={44} />
        <Arrow d="M34 92V38" />
      </>
    ),
  },
  {
    name: "Fly",
    keys: ["W", "Mouse"],
    does: "Turn with the mouse. Hold W to fly toward the mark. Release W before braking.",
    sign: "Release W and the ship coasts.",
    draw: (
      <>
        <Van x={56} y={50} />
        <Arrow d="M92 44Q118 44 140 30" />
      </>
    ),
  },
  {
    name: "Stop over open ground",
    keys: ["X"],
    does: "At the brake cue, tap X once. If BRAKING already shows, wait.",
    sign: "Speed falls to zero and the ship holds position.",
    draw: (
      <>
        <Van x={84} y={46} />
        <path d="M84 60V96" stroke="#a9bec8" strokeDasharray="3 5" strokeWidth="2" />
        <path d="M58 101H110" stroke="#ffc47d" strokeWidth="4" />
      </>
    ),
  },
  {
    name: "Land",
    keys: ["L", "C"],
    does: "At GEAR UP, lower the legs with L when prompted. At GEAR 4/4, leave them down. Follow the visor to tap C or hold C to land.",
    sign: "The legs take the weight. You have landed.",
    draw: (
      <>
        <Van x={80} y={90} />
        <Arrow d="M34 36V88" />
      </>
    ),
  },
];

function Flight() {
  return (
    <section className="chart" id="flight">
      <h2>Up and down again</h2>
      <p className="mb-6">
        Press <Key>E</Key> to leave the bunk. Look with the mouse and walk with <Key>W</Key>{" "}
        <Key>A</Key> <Key>S</Key> <Key>D</Key>. To open a closed door, face it and tap <Key>E</Key>.
      </p>
      <svg width="0" height="0" className="absolute" aria-hidden="true">
        <marker
          id="tip"
          viewBox="0 0 10 10"
          refX="5"
          refY="5"
          markerWidth="4"
          markerHeight="4"
          orient="auto"
        >
          <path d="M0 0L10 5L0 10Z" fill="#ffc47d" />
        </marker>
      </svg>
      <ol className="steps grid sm:grid-cols-2 lg:grid-cols-3 gap-8">
        {flight.map((s, i) => (
          <li key={s.name}>
            <svg viewBox="0 14 160 104" aria-hidden="true">
              {i > 0 && <path d={trees} fill="#223c32" />}
              <path d={ground} fill={i ? "#2d4a36" : "#30424e"} />
              {s.draw}
            </svg>
            <h3>{s.name}</h3>
            <p className="mb-2">
              {s.keys.map((k) => (
                <Key key={k}>{k}</Key>
              ))}
            </p>
            <p>{s.does}</p>
            <p className="sign">{s.sign}</p>
          </li>
        ))}
      </ol>
      <p className="mt-6">
        You start with the legs down. <Key>L</Key> or D-pad up raises or lowers them. Fold them
        before flying fast in air. Wind can tear them off. With the legs up, the hull takes the
        landing. If the ship leans or tumbles, <Key>R</Key> levels it.
      </p>
    </section>
  );
}

const names = { vesper: "Vesper", ochre: "Ochre", lumen: "Lumen", rime: "Rime" } as const;
// OutsideAir.cs, Squall.cs, WorldAtmosphere.cs and docs/flight-guide.md, The visor. The two worlds with enough oxygen, and how high it lasts.
const open: Record<string, string> = {
  vesper: "Yes, up to about 4.6 km in clear weather",
  lumen: "Yes, up to about 1,800 m in fair weather",
  ochre: "No, and the rain is acid",
  rime: "No",
};
export const breathing = (system?.worlds ?? []).map(({ id }) => ({
  id,
  name: names[id as keyof typeof names],
  answer: open[id],
}));
export const suitRows = suits.map((s) => ({
  name: s.name,
  range: `${s.minutes} min, ${String(s.low).replace("-", "−")} to ${s.high} °C`,
}));
function Air() {
  return (
    <section className="chart" id="air">
      <h2>Where you can breathe</h2>
      <div className="grid md:grid-cols-2 gap-8 items-start">
        <table aria-label="Breathing without a visor">
          <tbody>
            {breathing.map((w) => (
              <tr key={w.id}>
                <th scope="row">
                  <a href={`/almanac/${w.id}/`}>{w.name}</a>
                </th>
                <td>{w.answer}</td>
              </tr>
            ))}
            <tr>
              <th scope="row">Space</th>
              <td>No</td>
            </tr>
          </tbody>
        </table>
        {suits.length > 0 && (
          <table aria-label="Suits">
            <tbody>
              {suitRows.map((s) => (
                <tr key={s.name}>
                  <th scope="row">{s.name}</th>
                  <td>{s.range}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </div>
      {limits && (
        <p className="mt-6">
          You start in the field suit. It refills in {limits.refill} seconds aboard with the doors
          shut, or in {limits.openRefill} minutes in good open air. Outside its range of warmth a
          suit uses air faster. In vacuum without a suit, you black out in about{" "}
          {`${limits.noAir} seconds`}.
        </p>
      )}
    </section>
  );
}

export const dangers = [
  [
    "Your air runs out",
    "You black out.",
    "Turn back while a third is left. Shut the door behind you.",
  ],
  [
    "Cold and heat",
    "Sight blurs, legs slow, you black out.",
    "Get into the ship. Shade helps on Ochre.",
  ],
  [
    "A hard landing",
    limits
      ? `Above ${limits.touch} m/s the ship can take damage: dents first, then legs, glass and the frame.`
      : "The ship can take damage.",
    "Brake early with X or H. Tap C for the last few metres.",
  ],
  [
    "A hole in the hull",
    "Air hisses out and your suit takes over.",
    "Hold O to find it. Close it with sealing foam.",
  ],
  [
    "The star",
    "Its heat eats the hull, up to the loss of the ship.",
    "Fly away from it at the first warning.",
  ],
];
function Dangers() {
  return (
    <section className="chart" id="dangers">
      <h2>What goes wrong, and what helps</h2>
      <p className="mb-6">
        Blacking out does not end your game. You wake up aboard or at home. If the ship itself is
        lost, press <Key>Enter</Key> and you are back at your last dry landing.
      </p>
      <div className="grid md:grid-cols-2 lg:grid-cols-3 gap-x-8">
        {dangers.map(([name, what, help]) => (
          <div key={name} className="border-t border-(--rule) py-4 text-[15px]">
            <h3>{name}</h3>
            <p>{what}</p>
            <p className="sign">{help}</p>
          </div>
        ))}
      </div>
      <p className="mt-6">
        Lost, or too far from the ship? Hold <Key>E</Key> outside if the screen offers it, and she
        picks you up.
      </p>
    </section>
  );
}

export const groups: [Place, string][] = [
  ["Helm", "At the helm"],
  ["Foot", "On foot"],
  ["Everywhere", "Everywhere"],
  ["Trike", "In a vehicle"],
];
function Keys() {
  if (!deeds.length) return null;
  return (
    <section className="chart" id="keys">
      <h2>All keys</h2>
      <p className="mb-6 legend">
        <span className="helm">At the helm</span> <span className="foot">On foot</span>{" "}
        <span className="everywhere">Everywhere</span>
      </p>
      <p className="mb-6">
        On foot, hold the backtick key <Key>{"`"}</Key> or D-pad down to choose a multi-tool mode.
        On a US keyboard, look just left of <Key>1</Key>, below <Key>Esc</Key>. Point right for Scan
        and release. In Dig mode, <Key>[</Key> narrows the cut and <Key>]</Key> widens it.
      </p>
      <div className="keyboard" aria-hidden="true">
        {keyboard.flatMap((row) =>
          row.map((k) => (
            <div
              key={k.key}
              style={{ gridColumn: `span ${k.width}` }}
              className={k.does.length || k.fixed ? "used" : ""}
            >
              <b>{k.name}</b>
              {k.does.map((d) => (
                <span key={d.id} className={d.place.toLowerCase()}>
                  {d.word}
                </span>
              ))}
              {k.fixed && <span className="everywhere">{k.fixed}</span>}
            </div>
          )),
        )}
      </div>
      <div className="mouse grid md:grid-cols-3 gap-6">
        <p>
          <b>Left button</b> uses what you look at or the tool in your hand
        </p>
        <p>
          <b>Right button</b> looks closer
        </p>
        <p>
          <b>Wheel</b> sets the top speed at the helm
        </p>
      </div>
      <div className="keys">
        {groups.map(([place, title]) => (
          <div key={place}>
            <h3>{title}</h3>
            <dl>
              {deeds
                .filter((d) => d.place === place)
                .map((d) => (
                  <div key={d.id}>
                    <dt>
                      <kbd>{label(d.key)}</kbd>
                    </dt>
                    <dd>{d.title}</dd>
                  </div>
                ))}
            </dl>
          </div>
        ))}
      </div>
      <p className="mt-6">
        <Key>Esc</Key> opens the menu. Under <b>Keys</b> you can move every key in these lists.
        {windowsAndLinux ? "" : " On a Mac, Alt is Option."} A PlayStation or Xbox controller works
        as soon as you press a button on it. You can leave it connected while you walk with the
        keyboard. Choose <b>Swap buttons on foot</b> and select two buttons in turn. The hints
        follow your layout. Select the same button twice to cancel.
      </p>
      <p>
        With a PlayStation controller, open the menu during flight. Select <b>Quit</b> and press
        Cross. Press Cross again on <b>End flight and quit</b> to confirm, or choose <b>Cancel</b>{" "}
        to stay.
      </p>
      <p>{refresh}</p>
      <div className="grid md:grid-cols-2 gap-8 mt-8">
        <div>
          <h3>Feel the ship</h3>
          <p>
            You feel a brief tap when the engines start and a jolt on a hard landing or hull strike.
            On the trike you feel hard landings and collisions. The harder the blow, the stronger
            the jolt. To turn it off, open the settings, page <b>Comfort</b>,{" "}
            <b>Controller vibration</b>.
          </p>
        </div>
        <div>
          <h3>Take a picture</h3>
          <p>{shotReview}</p>
        </div>
      </div>
    </section>
  );
}

// Runtime/CrewSession.cs (private addresses), CrewMenu.cs (Pilot name), ShipType.cs, CrewLimits.cs (Admits) and docs/flight-guide.md.
export const friends = {
  network:
    "Use the same game download. On the same home network you’re ready to play. In two homes, both install a private network tool. Create a network, invite your friend and check that both computers are online together. Ten players have flown together in tests, but how many can join depends on the host’s computer and upload speed.",
  host: "Choose Multiplayer and enter a name. In two homes, replace Your address with the number the tool shows for your computer. Read the number to your friend and choose Start hosting. You can change your pilot name, but you can’t rename your ship. Press F2, click Copy address and send it to your friends.",
  // Runtime/CrewParked.cs and CrewStay.cs.
  join: "Choose Multiplayer, then Join a session. Type the number with its dots in Host address and click Join flight. Each of you gets a ship nearby. You can see the host’s parked ships even after reconnecting. Everyone’s fuel cells keep their charge when the host resumes. Only Join mega server opens a browser for sign-in.",
};

function Friends() {
  return (
    <section className="chart" id="friends">
      <h2>Fly with friends</h2>
      <p className="mb-6">{friends.network} Hosting and joining friends need no sign-in.</p>
      <ol className="steps grid sm:grid-cols-2 lg:grid-cols-4 gap-8">
        <li>
          <h3>One of you hosts</h3>
          <p>{friends.host}</p>
        </li>
        <li>
          <h3>The others join</h3>
          <p>{friends.join}</p>
        </li>
        <li>
          <h3>Form a party</h3>
          <p>
            Press <Key>F2</Key> and click <b>Invite</b> beside a name. The other one clicks{" "}
            <b>Accept</b>.
          </p>
        </li>
        <li>
          <h3>Share a ship</h3>
          <p>
            Land both ships within 250 m. Press <Key>F2</Key> and click <b>Board</b>. The owner
            flies, you can walk about.
          </p>
        </li>
      </ol>
      <p className="mt-6">
        <Key>Enter</Key> opens the chat. Only play with people you trust.
      </p>
    </section>
  );
}

export function Guide({ children }: { children: ReactNode }) {
  return (
    <>
      <Install />
      <a className="text-(--gold)" href="/almanac/launch-help/">
        Trouble launching?
      </a>
      <Flight />
      {children}
      <Air />
      <Dangers />
      <Keys />
      <Friends />
    </>
  );
}
