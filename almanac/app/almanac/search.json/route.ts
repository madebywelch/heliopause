import { builds, latest } from "../../../lib/builds";
import { index } from "../../../lib/entries";

export const dynamic = "force-static";

// Keep the changing catalog and release number out of every page's layout payload.
export function GET() {
  return Response.json({
    build: builds[0].number,
    index: index.map((e) => ({ ...e, words: `${e.words} ${latest(e.id)}` })),
  });
}
