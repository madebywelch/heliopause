import { builds, entries } from "../../../lib/entries";
export const generateStaticParams = () => builds.map((number) => ({ number }));
export default async function Build({ params }: { params: Promise<{ number: string }> }) {
  const { number } = await params;
  return (
    <>
      <h1 className="my-12">Build {number}</h1>
      {Object.entries(entries)
        .filter(([, e]) => [e.since, e.changed].includes(number))
        .map(([id, e]) => (
          <a key={id} className="block py-6" href={`/${id}/`}>
            <p className="label">{e.since === number ? "Present since" : "Changed"}</p>
            <h2>{e.name} ↗</h2>
            {e.summary}
          </a>
        ))}
    </>
  );
}
