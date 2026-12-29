import { builds, entries } from "../../../lib/entries";

type Props = { params: Promise<{ build: string }> };
export const generateStaticParams = () => builds.map((build) => ({ build }));
export async function generateMetadata({ params }: Props) {
  return { title: `Build ${(await params).build}` };
}
export default async function Page({ params }: Props) {
  const { build } = await params;
  return (
    <>
      <h1 className="my-12">Build {build}</h1>
      {Object.entries(entries)
        .filter(([, e]) => e.since === build || e.changed === build)
        .map(([id, e]) => (
          <a key={id} className="block py-6" href={`/${id}/`}>
            <p className="label">{e.since === build ? "Present since" : "Changed"}</p>
            <h2>{e.name} ↗</h2>
            {e.summary}
          </a>
        ))}
    </>
  );
}
