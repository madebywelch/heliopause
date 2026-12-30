import { builds } from "../../../../lib/builds";
export const metadata = {
  alternates: { canonical: "/almanac/builds/gaps/" },
  title: "Changes without an entry",
};
export default function Gaps() {
  return (
    <>
      <a className="label" href="/almanac/builds/">
        ← Build history
      </a>
      <h1 className="my-10">Changes without an entry</h1>
      <p>These notes have no matching Almanac link. Some describe a subject without naming it.</p>
      {builds.map(({ number, changes }) => {
        const gaps = changes.filter((c) => !c.ids.length);
        return (
          gaps.length > 0 && (
            <details key={number} className="border-b border-(--rule) py-4">
              <summary className="cursor-pointer">
                Build {number} · {gaps.length}
              </summary>
              <ul className="my-4 list-disc pl-6">
                {gaps.map((c) => (
                  <li key={c.text}>{c.text}</li>
                ))}
              </ul>
              <a className="label" href={`/almanac/builds/${number}/`}>
                Full notes ↗
              </a>
            </details>
          )
        );
      })}
    </>
  );
}
