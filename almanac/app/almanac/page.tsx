import { entries } from "../../lib/entries";
import { system } from "../../lib/source";
import Community from "../discord";
import { ReadableOrbits } from "../drawings";
import Fleet from "../fleet";
export const metadata = { alternates: { canonical: "/almanac/" } };
export default function Home() {
  return (
    <>
      <section className="cover relative">
        <img
          src="/almanac/orbit.webp"
          alt="Kestrel above the blue edge of Vesper."
          width="1680"
          height="945"
        />
        <div>
          <h1>Almanac</h1>
          <p>
            A field guide to the worlds, animals, plants, materials and ships of Heliopause, a
            first-person space exploration game.
          </p>
          <a className="button mt-6" href="/almanac/first-flight/">
            Start here: first flight
          </a>
        </div>
      </section>
      <Community />
      <Fleet entries={entries} />
      <div className="grid md:grid-cols-2 gap-8">
        {Object.entries(entries).map(([id, e]) => (
          <a key={id} href={`/almanac/${id}/`} className="story">
            <img src={`/almanac${e.hero.src}`} alt={e.hero.alt} width="1440" height="810" />
            <p className="label">{e.kind}</p>
            <h2 className="flex items-center justify-between">
              {e.name}
              <span aria-hidden="true">↗</span>
            </h2>
            <p>{e.summary}</p>
          </a>
        ))}
      </div>
      {system && (
        <figure className="system grid md:grid-cols-2 items-center gap-6">
          <figcaption>
            <p className="label">The solar system</p>
            <h2>From Ochre to Rime</h2>
            <p>
              Start on Vesper, orbited by Cinder. Head inward for the heat of Ochre or outward to
              the snowfields of Lumen and its frozen moon, Rime.
            </p>
            <p className="details mt-4">
              <a href="/almanac/system/#compare">Compare the four worlds ↗</a>
            </p>
          </figcaption>
          <ReadableOrbits />
        </figure>
      )}
    </>
  );
}
