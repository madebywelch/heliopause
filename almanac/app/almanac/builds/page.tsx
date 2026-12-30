import { builds } from "../../../lib/builds";
export const metadata = { alternates: { canonical: "/almanac/builds/" }, title: "Build history" };
export default function Archive() {
  return (
    <>
      <h1 className="my-12">Build history</h1>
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
