import { builds } from "../../../lib/builds";
import { updates } from "../../../lib/updates";
export const metadata = { alternates: { canonical: "/almanac/builds/" }, title: "What’s new" };
export default function Archive() {
  return (
    <>
      <h1 className="mt-8 mb-4">What’s new</h1>
      <a className="details" href="#archive">
        All builds ↓
      </a>
      {updates.map(({ date, title, picks }) => (
        <section key={title} className="my-10">
          <h2 className="mb-5">
            <time dateTime={date}>{title}</time>
          </h2>
          <ul className="grid gap-6 sm:grid-cols-2 lg:grid-cols-3">
            {picks.map(({ number, text, id, picture }) => (
              <li key={number + text}>
                {picture && (
                  <a href={`/almanac/${id}/`}>
                    <img
                      className="w-full mb-3"
                      width="1440"
                      height="810"
                      src={`/almanac${picture.src}`}
                      alt={picture.alt}
                      loading="lazy"
                    />
                  </a>
                )}
                {text}{" "}
                <a className="details whitespace-nowrap" href={`/almanac/builds/${number}/`}>
                  Build {number} ↗
                </a>
              </li>
            ))}
          </ul>
        </section>
      ))}
      <h2 id="archive">Build history</h2>
      <div className="details mb-8">
        <a href="/almanac/builds/gaps/">Changes without an Almanac entry ↗</a>
      </div>
      <ol className="grid gap-x-8 sm:grid-cols-2 lg:grid-cols-3">
        {builds.map(({ number, date, changes }) => (
          <li key={number}>
            <a className="block border-t border-(--rule) py-4" href={`/almanac/builds/${number}/`}>
              <span className="label">Build {number}</span>
              <p>
                {date ?? "Date unavailable"} ·{" "}
                {changes.length
                  ? `${changes.length} change${changes.length === 1 ? "" : "s"}`
                  : "Before release notes"}
              </p>
            </a>
          </li>
        ))}
      </ol>
    </>
  );
}
