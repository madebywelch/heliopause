import { copyFileSync, mkdirSync } from "node:fs";
import sharp from "sharp";

const dest = "public/almanac/brand";
mkdirSync(dest, { recursive: true });
for (const file of ["Mark.svg", "Name.svg"]) {
  copyFileSync(`../Tools/Mark/${file}`, `${dest}/${file}`);
}
for (const size of [16, 32, 48]) {
  copyFileSync(`../Assets/Heliopause/Art/Icon${size}.png`, `${dest}/${size}.png`);
}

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
