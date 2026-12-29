import type { Entry } from "../../lib/catalog";
import Fleet, { Scale } from "../fleet";

// The entries come in as a prop: importing them here would close a circle with lib/discovered.
export default function Ship({ entry, entries }: { entry: Entry; entries: Record<string, Entry> }) {
  return (
    <>
      <Scale ship={entry} />
      <Fleet entries={entries} />
    </>
  );
}
