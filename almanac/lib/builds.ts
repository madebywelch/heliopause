import { spawnSync } from "node:child_process";
import { readFileSync } from "node:fs";
import { entries } from "./entries";
import { history } from "./history";

const notes = readFileSync("../Assets/Heliopause/Shore/Resources/Changes.txt", "utf8");
const log = spawnSync("git", ["log", "--format=%cs %s"], { encoding: "utf8" });
const today = new Date().toLocaleDateString("sv-SE");
export const builds = history(notes, log.stdout ?? "", entries, today);
export const latest = (id: string) =>
  builds.find((b) => b.changes.some((c) => c.ids.includes(id)) && b.number > entries[id].changed)
    ?.number ?? entries[id].changed;
