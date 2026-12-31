import { entries } from "../../lib/entries";
import { system } from "../../lib/source";
import Community from "../discord";
import { ReadableOrbits } from "../drawings";
import Fleet from "../fleet";
export const metadata = { alternates: { canonical: "/almanac/" } };
const topics = Array.from(
  Map.groupBy(Object.entries(entries), ([, entry]) => entry.kind),
  ([kind, cards]) => ({
    id: `topic-${kind.toLowerCase()}`,
    title: kind === "System" ? "Solar system" : kind === "World" ? "Planets" : `${kind}s`,
    cards,
  }),
).sort((a, b) => a.title.localeCompare(b.title));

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
            A field guide to the planets, moons, animals, plants, materials and ships of Heliopause,
            a first-person space exploration game.
          </p>
          <a className="button mt-6" href="/almanac/first-flight/">
            Start here: first flight
          </a>
        </div>
      </section>
      <nav id="topics" aria-labelledby="browse" className="mb-8 scroll-mt-4">
        <h2 className="label font-sans" id="browse">
          Browse by topic
        </h2>
        <div className="grid grid-cols-3 md:grid-cols-6 gap-2">
          {topics.map(({ id, title }) => (
            <a
              key={id}
              href={`#${id}`}
              className="grid min-h-11 place-items-center border border-(--rule) bg-[#101c25] text-center text-sm md:text-base hover:border-current"
            >
              {title}
            </a>
          ))}
        </div>
      </nav>
      <Community />
      <Fleet entries={entries} />
      {topics.map(({ id, title, cards }) => (
        <section key={id} id={id} className="mb-8">
          <div className="sticky top-0 flex items-center justify-between bg-[#0a131a] py-2">
            <h2 className="label font-sans m-0">{title}</h2>
            <a href="#topics" className="flex items-center min-h-11 text-(--gold)">
              All topics ↑
            </a>
          </div>
          <div className="grid md:grid-cols-2 gap-8">
            {cards.map(([id, e]) => (
              <a key={id} href={`/almanac/${id}/`} className="story scroll-mt-16">
                <img src={`/almanac${e.hero.src}`} alt={e.hero.alt} width="1440" height="810" />
                <h3 className="flex items-center justify-between">
                  {e.name}
                  <span aria-hidden="true">↗</span>
                </h3>
                <p>{e.summary}</p>
              </a>
            ))}
          </div>
        </section>
      ))}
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
              <a href="/almanac/system/#compare">Compare the three planets and Rime ↗</a>
            </p>
          </figcaption>
          <ReadableOrbits />
        </figure>
      )}
    </>
  );
}
