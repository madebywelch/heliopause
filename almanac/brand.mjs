import { copyFileSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import sharp from "sharp";

const dest = "public/almanac/brand";
mkdirSync(dest, { recursive: true });
for (const file of ["Mark.svg", "Name.svg"]) {
  copyFileSync(`../Tools/Mark/${file}`, `${dest}/${file}`);
}
// Use the game's 16 px drawing (Tools/Mark/draw.swift) in scalable tabs too.
const mark = readFileSync(`${dest}/Mark.svg`, "utf8");
const tab = mark
  .replace(/^.*id="inner".*\n/m, "")
  .replace(/<svg[^>]*>/, '$&\n  <rect width="64" height="64" rx="13" fill="#101c25"/>')
  .replace("<path", '<g transform="translate(4 4) scale(.875)">\n  <path')
  .replace("</svg>", "</g>\n</svg>");
writeFileSync("public/favicon.svg", tab);

// ICO directory followed by the game's PNG tiles, one per resolution.
const sizes = [16, 32, 48];
const directory = Buffer.alloc(6 + sizes.length * 16);
directory.writeUInt16LE(1, 2);
directory.writeUInt16LE(sizes.length, 4);
let offset = directory.length;
const tiles = sizes.map((size, index) => {
  const png = readFileSync(`../Assets/Heliopause/Art/Icon${size}.png`);
  writeFileSync(`${dest}/${size}.png`, png);
  const entry = 6 + index * 16;
  directory[entry] = size;
  directory[entry + 1] = size;
  directory.writeUInt16LE(1, entry + 4);
  directory.writeUInt16LE(32, entry + 6);
  directory.writeUInt32LE(png.length, entry + 8);
  directory.writeUInt32LE(offset, entry + 12);
  offset += png.length;
  return png;
});
writeFileSync("public/favicon.ico", Buffer.concat([directory, ...tiles]));

// Match the launcher's square tile in Tools/Mark/draw.swift. Phones apply their own mask.
for (const size of [180, 192, 512]) {
  const pad = Math.round(size * 0.17);
  const background = "#101c25";
  await sharp(`${dest}/Mark.svg`, { density: 576 })
    .resize(size - 2 * pad)
    .flatten({ background })
    .extend({ top: pad, right: pad, bottom: pad, left: pad, background })
    .toFile(`${dest}/${size}.png`);
}
