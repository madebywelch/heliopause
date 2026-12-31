import type { Metadata } from "next";
import { builds } from "../lib/builds";
import { entries } from "../lib/entries";
import Clip from "./clip";
import { invite, Mark } from "./discord";
import { download } from "./guide";

const title = "Heliopause: see it from orbit, walk on it";
const description =
  "A first-person space game. Fly a small ship down to four worlds, meet what lives there and build a home. Download for Windows.";
const card = {
  url: "/front/card.jpg",
  width: 1200,
  height: 630,
  alt: "Swift stands on orange sand below a cliff in low sun.",
};

export const metadata: Metadata = {
  title,
  description,
  alternates: { canonical: "/" },
  openGraph: {
    title,
    description,
    url: "/",
    siteName: "Heliopause",
    type: "website",
    images: [card],
  },
  twitter: { card: "summary_large_image", title, description, images: [card] },
};

const worlds = [
  { id: "vesper", picture: "vesper", line: "Green and wet. You start here." },
  { id: "lumen", picture: "lumen", line: "Snow, and herds that cross it." },
  { id: "rime", picture: "rime", line: "A frozen moon with lakes under the ice." },
];
const animals = [
  { id: "veilray", src: "veilray", line: "Glides low over the seabed." },
  { id: "reedhart", src: "reedhart", line: "Grazes the plains on six legs." },
  { id: "thimbleback", src: "thimbleback", line: "Nests under the marsh ferns." },
];

function Get({ children = "Download for Windows" }: { children?: string }) {
  return (
    <a className="button" href={download}>
      {children}
    </a>
  );
}

function Features() {
  const latest = builds.find((b) => b.changes.length) ?? builds[0];
  const change = latest.changes[0]?.text;
  const columns = [
    [
      {
        href: "/almanac/swift/",
        src: "/front/flight.webp",
        alt: "Swift parked in tall grass.",
        title: "Fly Swift",
        line: "Hold Space to lift off from the valley floor.",
        height: 0.66,
      },
      {
        href: "/almanac/veilray/",
        src: "/almanac/veilray.webp",
        alt: "A Veilray glides above the seabed.",
        title: "Dive with Veilrays",
        line: "Swim down to the sand in Vesper’s sea.",
        height: 0.91,
      },
      {
        href: "/almanac/first-flight/#friends",
        src: "/front/crew.webp",
        alt: "Two pilots with a case in the meadow.",
        title: "Fly with friends",
        line: "Host a flight on your home network or VPN.",
        height: 0.62,
      },
    ],
    [
      {
        href: "/almanac/vesper/",
        src: "/front/start.webp",
        alt: "A green valley stretches out behind Swift.",
        title: "Start on Vesper",
        line: "Follow the red stones across the valley to find iron.",
        height: 1.06,
      },
      {
        href: "/almanac/trike/",
        src: "/almanac/trike.webp",
        alt: "A three-wheeled carrier on orange sand.",
        title: "Ride the cargo trike",
        line: "Bring a case back up Dray’s ramp.",
        height: 0.57,
      },
      {
        href: "/almanac/thimbleback/",
        src: "/almanac/thimbleback.webp",
        alt: "Two round shells under broad leaves.",
        title: "Find a Thimbleback",
        line: "Check under the ferns in Vesper’s marshes.",
        height: 0.56,
      },
    ],
    [
      {
        href: "/almanac/tuftling/",
        src: "/almanac/0364-herd.webp",
        alt: "A Tuftling rides a shaggy Lowmane through snow.",
        title: "Follow the herd",
        line: "On Lumen, look for a Tuftling riding on a Lowmane.",
        height: 0.56,
      },
      {
        href: "/almanac/robot/",
        src: "/almanac/home-robots-weld.webp",
        alt: "A tracked robot welds a steel panel.",
        title: "Draw a room",
        line: "Builder robots haul the steel and weld the panels.",
        height: 0.94,
        objectPosition: "76% center",
      },
      {
        href: "/almanac/",
        src: "/almanac/reedhart.webp",
        alt: "A six-legged Reedhart on the plain.",
        title: "Open the Almanac",
        line: "Look up a ship, a world or an animal you’ve seen.",
        height: 0.69,
      },
    ],
    [
      {
        href: "/almanac/rime/",
        src: "/front/moon.webp",
        alt: "Lumen rises above the ice on Rime.",
        title: "Land on Rime",
        line: "Look for ice towers above a buried lake.",
        height: 0.84,
      },
      {
        href: "/almanac/tripod-drill/",
        src: "/front/ore.webp",
        alt: "A pilot stands by a tripod drill near Swift.",
        title: "Drill for ore",
        line: "Run a tripod drill on power from your ship.",
        height: 0.61,
      },
      {
        href: `/almanac/builds/${latest.number}/`,
        src: "/front/news.webp",
        alt: "The valley seen over Swift’s instrument panel.",
        title: "New in the game",
        line: change
          ? change.replace(/([^.!?])$/, "$1.")
          : `See what changed in build ${latest.number}.`,
        height: 0.74,
      },
    ],
  ];
  return (
    <section className="wall" aria-label="Explore Heliopause">
      {columns.map((column) => (
        <div key={column[0].href}>
          {column.map((tile) => (
            <a key={tile.href} href={tile.href}>
              <img
                src={tile.src}
                alt={tile.alt}
                loading="lazy"
                style={{ aspectRatio: `1 / ${tile.height}`, objectPosition: tile.objectPosition }}
              />
              <h2>{tile.title}</h2>
              <p>{tile.line}</p>
            </a>
          ))}
        </div>
      ))}
    </section>
  );
}

function PhoneFeatures() {
  const kinds = Object.values(entries).filter((e) => e.kind === "Animal").length;
  const news = builds.filter((b) => b.changes.length).slice(0, 3);
  return (
    <div className="phone-features">
      <section className="scene low">
        <Clip name="ochre" alt="Swift lifts off from rippled orange sand below a banded cliff." />
        <div className="wrap words">
          <h2>Space is about a minute up.</h2>
          <p>
            <a href="/almanac/swift/">Swift</a> is your first ship. Start the engines, hold Space
            and keep climbing. Then pick somewhere else to land.
          </p>
        </div>
      </section>

      <section className="wrap part">
        <h2>Four worlds. Set down where you like.</h2>
        <p>
          The one above is <a href="/almanac/ochre/">Ochre</a>, the hot one. Land after sunset.
        </p>
        <div className="trio">
          {worlds.map((w) => (
            <a key={w.id} href={`/almanac/${w.id}/`}>
              <img
                src={`/front/${w.picture}.webp`}
                alt=""
                width="960"
                height="1200"
                loading="lazy"
              />
              <h3>{entries[w.id].name}</h3>
              <p>{w.line}</p>
            </a>
          ))}
        </div>
      </section>

      <section className="scene low">
        <div className="clip">
          <img
            src="/almanac/0364-herd.webp"
            alt="A woolly Tuftling rides on the back of a shaggy Lowmane in the snow."
            width="1280"
            height="720"
            loading="lazy"
          />
        </div>
        <div className="wrap words">
          <h2>Somebody already lives here.</h2>
          <p>
            {kinds} kinds of animals eat, sleep, hunt and raise young. This{" "}
            <a href="/almanac/tuftling/">Tuftling</a> rides on a{" "}
            <a href="/almanac/lowmane/">Lowmane</a>.
          </p>
        </div>
      </section>
      <div className="wrap trio wide">
        {animals.map((a) => (
          <a key={a.id} href={`/almanac/${a.id}/`}>
            <img src={`/almanac/${a.src}.webp`} alt="" width="1600" height="900" loading="lazy" />
            <h3>{entries[a.id].name}</h3>
            <p>{a.line}</p>
          </a>
        ))}
      </div>

      <section className="scene low">
        <Clip
          name="robots"
          alt="A tracked robot lifts a wall panel into the frame of a small house while a pilot watches."
        />
        <div className="wrap words">
          <h2>Draw a room. Robots build it.</h2>
          <p>
            Dig iron, melt it into steel and mark out a <a href="/almanac/home/">home</a>.{" "}
            <a href="/almanac/robot/">Builder robots</a> haul the panels and weld them shut.
          </p>
        </div>
      </section>

      <section className="wrap part pair">
        <div>
          <h2>Bring friends.</h2>
          <p>
            One of you hosts, the others join on the same home network or VPN. Everybody gets a
            ship.
          </p>
          <p>
            <a href="/almanac/first-flight/#friends">How to fly together</a>
          </p>
        </div>
        <div>
          <h2>Look anything up.</h2>
          <p>
            The Almanac covers every world, ship, animal and machine, with pictures and numbers from
            the game.
          </p>
          <p>
            <a href="/almanac/">Open the Almanac</a>
          </p>
        </div>
      </section>

      <section className="wrap part">
        <h2>New in the game</h2>
        <ol className="news">
          {news.map((b) => (
            <li key={b.number}>
              <a href={`/almanac/builds/${b.number}/`}>Build {b.number}</a>
              <ul>
                {b.changes.slice(0, 3).map((c) => (
                  <li key={c.text}>{c.text}</li>
                ))}
              </ul>
            </li>
          ))}
        </ol>
        <p>
          <a href="/almanac/builds/">Every build so far</a>
        </p>
      </section>
    </div>
  );
}

export default function Home() {
  return (
    <main className="front">
      <section className="scene first">
        <Clip
          priority
          name="orbit"
          alt="The sun rises over the curved edge of Lumen, seen from orbit."
        />
        <div className="wrap words">
          <h1>
            See it from orbit. <span>Walk on it.</span>
          </h1>
          <p>
            A first-person space game with four worlds, a small ship and a home you build yourself.
          </p>
          <Get />
          <small>64-bit Windows 10 or 11</small>
        </div>
      </section>

      <Features />
      <PhoneFeatures />

      <section className="scene low get" id="download">
        <div className="desktop-ending">
          <Clip name="waiting" alt="Swift in a Vesper meadow at dusk." />
        </div>
        <div className="phone-ending">
          <Clip name="dusk" alt="Swift lifts off from a Vesper meadow at dusk, its cabin lit." />
        </div>
        <div className="wrap words">
          <h2>Your ship is waiting.</h2>
          <Get />
          <p>
            <b>Windows will probably warn you.</b> The game is new and the installer is not signed.
            In the blue window click <b>More info</b>, check that it says <b>HeliopauseSetup.exe</b>
            , then click <b>Run anyway</b>. No such button? Then Smart App Control is on and this PC
            can’t run the game yet. Leave your protection on.
          </p>
          <p>
            You need 64-bit Windows 10 or 11, a graphics card with Direct3D 12 (level 12.1) or
            Vulkan and an up-to-date driver, and internet for the first download.
          </p>
          <a className="join" href={invite}>
            <Mark size={20} /> Join our Discord
          </a>
        </div>
      </section>
    </main>
  );
}
