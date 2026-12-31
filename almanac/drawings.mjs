import { readdirSync } from "node:fs";
import sharp from "sharp";

// The game reads the same WebP picture format for drawings and photographs.
const folder = "public/almanac";
for (const file of readdirSync(folder).filter((name) => name.endsWith(".svg"))) {
  const dest = `${folder}/drawing-${file.slice(0, -4)}.webp`;
  const { size } = await sharp(`${folder}/${file}`, { density: 288 })
    .resize({ width: 1080 })
    .flatten({ background: "#10212b" })
    .webp({ lossless: true })
    .toFile(dest);
  if (size > 250000) throw Error(`${dest} exceeds 250 KB`);
}
