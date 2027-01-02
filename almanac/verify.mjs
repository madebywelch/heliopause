import {
  copyFileSync,
  mkdirSync,
  readdirSync,
  readFileSync,
  statSync,
  writeFileSync,
} from "node:fs";
import { dirname, join } from "node:path";
import { checkControls } from "./controls.mjs";

const base = "https://playheliopause.com";
const downloads = {
  Windows: "https://dl.playheliopause.com/HeliopauseSetup.exe",
  Linux: "https://dl.playheliopause.com/linux/Heliopause-Linux.tar.zst",
};
const elsewhere = [
  "https://account.playheliopause.com/",
  "mailto:privacy@playheliopause.com",
  "https://x.com/madebywelch",
  "https://github.com/madebywelch/heliopause",
  ...Object.values(downloads),
  "https://discord.gg/VMpyR253W8",
];
const errors = new Set();
const pages = [];
// Article drawings use SVG on the site, so the HTML checks miss the game's WebP files.
const book = JSON.parse(readFileSync("out/almanac/almanac.json", "utf8"));
for (const entry of book.entries) {
  checkControls(entry.id, JSON.stringify(entry), errors);
  for (const { picture } of entry.sections) {
    if (picture && !statSync(join("out/almanac", picture.src), { throwIfNoEntry: false })?.size)
      errors.add(`${entry.id}: missing exported picture ${picture.src}`);
  }
}
// Next exports the error page under several names. Keep them all out of the sitemap.
const errors404 = new Set(["404.html", "404/index.html", "_not-found/index.html"]);
for (const file of errors404) {
  const target = join("out/almanac", file);
  mkdirSync(dirname(target), { recursive: true });
  copyFileSync(join("out", file), target);
}
for (const file of readdirSync("out", { recursive: true }).filter((f) => f.endsWith(".html"))) {
  const html = readFileSync(join("out", file), "utf8");
  checkControls(file, html, errors);
  if (file === "index.html" || file === "almanac/getting-started/index.html") {
    for (const [platform, href] of Object.entries(downloads)) {
      if (!html.includes(`href="${href}"`)) errors.add(`${file}: missing ${platform} download`);
    }
  }
  if (!errors404.has(file.replace(/^almanac\//, ""))) {
    const url = new URL(file.replace(/index\.html$/, ""), base).href;
    if (!html.includes(`rel="canonical" href="${url}"`))
      errors.add(`${file}: expected canonical ${url}`);
    if (
      file !== "index.html" &&
      file !== "privacy/index.html" &&
      (!file.startsWith("almanac/") || file.startsWith("almanac/build/"))
    )
      errors.add(`${file}: unexpected page location`);
    pages.push(url);
  }
  for (const [, ref] of html.matchAll(/\s(?:src|href|data-clip|data-clip-small)="([^"]+)"/g)) {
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
} else {
  const urls = pages.sort().map((url) => `  <url><loc>${url}</loc></url>`);
  writeFileSync(
    "out/sitemap.xml",
    [
      '<?xml version="1.0" encoding="UTF-8"?>',
      '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">',
      ...urls,
      "</urlset>",
      "",
    ].join("\n"),
  );
}
