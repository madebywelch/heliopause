import { builds } from "../../../../lib/builds";
import { entries } from "../../../../lib/entries";
import { buildPicture } from "../../../../lib/updates";

type Props = { params: Promise<{ build: string }> };
export const generateStaticParams = () => builds.map(({ number }) => ({ build: number }));
export async function generateMetadata({ params }: Props) {
  const { build } = await params;
  return { title: `Build ${build}`, alternates: { canonical: `/almanac/builds/${build}/` } };
}
export default async function Page({ params }: Props) {
  const { build } = await params;
  const i = builds.findIndex((b) => b.number === build);
  const { date, changes } = builds[i];
  const picture = buildPicture(build);
  const older = builds[i + 1];
  const newer = builds[i - 1];
  return (
    <article className="mx-auto max-w-3xl">
      <a href="/almanac/builds/" className="label">
        ← Build history
      </a>
      <h1 className="mt-8 mb-3">Build {build}</h1>
      <p className="mb-8">{date ? <time dateTime={date}>{date}</time> : "Date unavailable"}</p>
      {!changes.length && <p>No release notes survive for this build.</p>}
      <ul>
        {changes.map(({ text, ids }) => (
          <li key={text} className="border-t border-(--rule) py-4">
            {text}
            {ids.length > 0 && (
              <div className="details flex flex-wrap gap-x-4">
                {ids.map((id) => (
                  <a key={id} href={`/almanac/${id}/`}>
                    {entries[id].name} ↗
                  </a>
                ))}
              </div>
            )}
          </li>
        ))}
      </ul>
      {picture && (
        <img
          className="w-full"
          width="1280"
          height="720"
          src={`/almanac${picture.src}`}
          alt={picture.alt}
        />
      )}
      <div className="details flex flex-wrap gap-4 my-6">
        {Object.entries(entries)
          .filter(
            ([id, e]) =>
              (e.since === build || e.changed === build) &&
              !changes.some((c) => c.ids.includes(id)),
          )
          .map(([id, e]) => (
            <a key={id} href={`/almanac/${id}/`}>
              {e.since === build ? "Introduced" : "Changed"} · {e.name} ↗
            </a>
          ))}
      </div>
      <nav className="details flex justify-between my-10">
        {older && <a href={`/almanac/builds/${older.number}/`}>← {older.number}</a>}
        {newer && (
          <a className="ml-auto" href={`/almanac/builds/${newer.number}/`}>
            {newer.number} →
          </a>
        )}
      </nav>
    </article>
  );
}
