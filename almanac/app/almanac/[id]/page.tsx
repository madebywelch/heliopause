import type { Metadata } from "next";
import type { ComponentType } from "react";
import { startupHelp } from "../../../content/guide/first-flight";
import { builds, latest } from "../../../lib/builds";
import type { Entry } from "../../../lib/catalog";
import { kinds } from "../../../lib/discovered";
import { entries, label } from "../../../lib/entries";
import { Walkthrough } from "../../first-hour";
import { Guide } from "../../guide";

const drawings = new Map<
  string,
  ComponentType<{ id: string; entry: Entry; entries: Record<string, Entry> }>
>(Object.entries(kinds));

type Props = { params: Promise<{ id: string }> };
export const generateStaticParams = () => Object.keys(entries).map((id) => ({ id }));
export async function generateMetadata({ params }: Props): Promise<Metadata> {
  const { id } = await params;
  const e = entries[id];
  const canonical = `/almanac/${id}/`;
  const card = {
    title: e.name,
    description: e.summary,
    images: [{ url: `/almanac${e.hero.src}`, alt: e.hero.alt }],
  };
  return {
    alternates: { canonical },
    title: e.name,
    description: e.summary,
    openGraph: { ...card, type: "article", siteName: "Heliopause Almanac", url: canonical },
    twitter: { ...card, card: "summary_large_image" },
  };
}
export default async function Page({ params }: Props) {
  const { id } = await params;
  const e = entries[id];
  const changed = latest(id);
  const Drawing = drawings.get(e.kind.toLowerCase());
  const sections = e.sections
    .filter((s) => id !== "first-flight" || !startupHelp.some((help) => help.heading === s.heading))
    .map((s) => (
      <section
        key={s.heading}
        id={s.heading.toLowerCase().replaceAll(" ", "-")}
        className="chapter grid md:grid-cols-2 gap-6 items-center"
      >
        <img
          loading="lazy"
          src={`/almanac${s.picture.src}`}
          alt={s.picture.alt}
          width="1440"
          height="810"
        />
        <div>
          <h2>{s.heading}</h2>
          {s.body.split("\n").map((line) => (
            <p key={line} className="mb-3 last:mb-0">
              {line}
            </p>
          ))}
        </div>
      </section>
    ));
  return (
    <article>
      {id === "getting-started" ? (
        <Walkthrough guide={e} />
      ) : (
        <>
          <div className="hero relative">
            <img src={`/almanac${e.hero.src}`} alt={e.hero.alt} width="1440" height="810" />
            <div>
              <p className="label">
                <a href="/almanac/">Almanac</a>　/　{label(id)}
              </p>
              <h1>{e.name}</h1>
            </div>
          </div>
          <div className="intro grid md:grid-cols-2 items-start gap-8">
            <p>
              {e.summary} {e.action}
            </p>
            {e.facts.length > 0 && (
              <table aria-label={`${e.name} facts`}>
                <tbody>
                  {e.facts.map(([label, value, unit]) => (
                    <tr key={label}>
                      <th scope="row">{label}</th>
                      <td>
                        {value} {unit}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
          {id === "first-flight" ? <Guide>{sections}</Guide> : sections}
        </>
      )}
      {Drawing && <Drawing id={id} entry={e} entries={entries} />}
      {e.drawing && (
        <figure className="system grid md:grid-cols-2 gap-6 items-center">
          <img src={`/almanac${e.drawing.src}`} alt={e.drawing.alt} loading="lazy" />
          <figcaption>{e.drawing.caption}</figcaption>
        </figure>
      )}
      <div className="flex flex-wrap gap-4 justify-between details">
        <div>
          Related{" "}
          {e.related.map((id) => (
            <a className="ml-2" key={id} href={`/almanac/${id}/`}>
              {entries[id].name} ↗
            </a>
          ))}
        </div>
        <div>
          Since build <a href={`/almanac/builds/${e.since}/`}>{e.since}</a> · Last changed{" "}
          <a href={`/almanac/builds/${changed}/`}>{changed}</a>
        </div>
      </div>
      <details className="mt-6">
        <summary className="cursor-pointer label">Build history</summary>
        {builds.map(({ number, date, changes }) => {
          // Keep notes about the retired ship on the build pages only.
          const lines = changes.filter((c) => c.ids.includes(id) && !/\bSounder\b/i.test(c.text));
          if (!lines.length && e.since !== number && e.changed !== number) return null;
          return (
            <div key={number} className="border-t border-(--rule) py-4">
              <a className="label" href={`/almanac/builds/${number}/`}>
                Build {number} ↗
              </a>{" "}
              {date}
              {e.since === number && <p>First appearance</p>}
              <ul className="list-disc pl-6">
                {lines.map((c) => (
                  <li key={c.text}>{c.text}</li>
                ))}
              </ul>
            </div>
          );
        })}
      </details>
    </article>
  );
}
