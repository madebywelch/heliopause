import { startupHelp } from "../../../content/guide/first-flight";
import { builds, latest } from "../../../lib/builds";
import { entries, index } from "../../../lib/entries";
import type { Destination } from "../../search";
import { helpId, symptoms } from "../launch-help/symptoms";

export const dynamic = "force-static";

function help(name: string, keywords: string[] = []): Destination {
  return { name, keywords, kind: "Launch help", href: `/almanac/launch-help/#${helpId(name)}` };
}

const destinations: Destination[] = [
  ...symptoms.flatMap(({ title, messages }) => [
    help(title),
    ...(messages ?? []).map(([message, , current]) => help(message, current ? [current] : [])),
  ]),
  ...startupHelp.map(({ heading, keywords }) => help(heading, keywords)),
  ...entries["getting-started"].sections.map(({ heading, keywords = [], body }, i) => ({
    name: heading,
    kind: `Step ${i + 1}`,
    href: `/almanac/getting-started/#step-${i + 1}`,
    // The visor calls out the socket before the guide has a keyword for it.
    keywords: body.includes("Follow “Shelter socket”") ? [...keywords, "Shelter socket"] : keywords,
  })),
];

// Keep the changing catalog out of every page's layout payload.
export function GET() {
  return Response.json({
    build: builds[0].number,
    index: index.map((e) => ({ ...e, words: `${e.words} ${latest(e.id)}` })),
    destinations,
  });
}
