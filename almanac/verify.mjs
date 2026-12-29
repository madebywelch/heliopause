import { readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";

const base = "https://almanac.invalid";
// The download of the game and our Discord are the only addresses elsewhere.
const elsewhere = [
  "https://heliopause-dl.madebywelch.com/HeliopauseSetup.exe",
  "https://discord.gg/VMpyR253W8",
];
const errors = new Set();
for (const file of readdirSync("out", { recursive: true }).filter((f) => f.endsWith(".html"))) {
  if (/^build\/[^/]+\/index\.html$/.test(file))
    errors.add(`${file}: build pages belong under builds/ only`);
  const html = readFileSync(join("out", file), "utf8");
  for (const [, ref] of html.matchAll(/\s(?:src|href)="([^"]+)"/g)) {
    if (elsewhere.includes(ref)) continue;
    const url = new URL(ref, `${base}/${file}`);
    const target = join(
      "out",
      decodeURIComponent(url.pathname),
      url.pathname.endsWith("/") ? "index.html" : "",
    );
    const stat = statSync(target, { throwIfNoEntry: false });
    if (url.origin !== base || !stat?.isFile() || !stat.size)
      errors.add(`${file}: missing or external resource ${ref}`);
    else if (url.hash && !readFileSync(target, "utf8").includes(`id="${url.hash.slice(1)}"`))
      errors.add(`${file}: missing anchor ${ref}`);
  }
}
if (errors.size) {
  console.error([...errors].join("\n"));
  process.exitCode = 1;
}
