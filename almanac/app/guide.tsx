import type { ReactNode } from "react";
import { currentRequirements, macHelp, windowsAndLinux } from "../lib/platforms.mjs";
import { system } from "../lib/source";
import { deeds, keyboard, label, limits, type Place, suits } from "../lib/start";

import { Flight } from "./flight-chart";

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
