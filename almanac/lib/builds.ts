import { spawnSync } from "node:child_process";
import { entries } from "./entries";
import { file, readGame } from "./game";
import { history } from "./history";

const log = spawnSync("git", ["log", "--format=%cs %s"], { encoding: "utf8" });
const today = new Date().toLocaleDateString("sv-SE");
export const builds =
  readGame("release notes", () =>
    history(file("Shore/Resources/Changes.txt").toString("utf8"), log.stdout ?? "", entries, today),
  ) ??
  Array.from(new Set(Object.values(entries).flatMap((e) => [e.since, e.changed])))
    .sort()
    .reverse()
    .map((number) => ({ number, date: undefined, changes: [] }));
export const latest = (id: string) =>
  builds.find((b) => b.changes.some((c) => c.ids.includes(id)) && b.number > entries[id].changed)
    ?.number ?? entries[id].changed;
