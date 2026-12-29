import { readdirSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";

const base = "https://almanac.invalid";
for (const file of readdirSync("out", { recursive: true }).filter((f) => f.endsWith(".html"))) {
  const html = readFileSync(join("out", file), "utf8");
  for (const [, ref] of html.matchAll(/\s(?:src|href)="([^"]+)"/g)) {
    const url = new URL(ref, `${base}/${file}`);
    const target = join(
      "out",
      decodeURIComponent(url.pathname),
      url.pathname.endsWith("/") ? "index.html" : "",
    );
    const stat = statSync(target, { throwIfNoEntry: false });
    if (url.origin !== base || !stat?.isFile() || !stat.size)
      throw Error(`${file}: missing or external resource ${ref}`);
    if (url.hash && !readFileSync(target, "utf8").includes(`id="${url.hash.slice(1)}"`))
      throw Error(`${file}: missing anchor ${ref}`);
  }
}
