import { createHash } from "node:crypto";
import { copyFileSync, existsSync, mkdirSync, readFileSync, renameSync } from "node:fs";
import { basename, join } from "node:path";
import sharp from "sharp";

// Keep the thumbnail recipe and cache keys used by farm/almanac.mjs.
const thumbnail = { width: 600, height: 292, quality: 82 };
const full = { fit: "original", multiple: 4, quality: 90 };

async function render(raw, recipe, cache, dest) {
  const key = createHash("sha256").update(JSON.stringify(recipe)).update(raw).digest("hex");
  const made = join(cache, `${key}.jpg`);
  if (!existsSync(made)) {
    const image = sharp(raw);
    if (recipe === thumbnail) {
      image.resize(recipe.width, recipe.height, { fit: "cover" });
    } else {
      // Unity block compression needs multiples of four. Trim at most three edge pixels.
      const { width, height } = await image.metadata();
      image.extract({
        left: 0,
        top: 0,
        width: width - (width % recipe.multiple),
        height: height - (height % recipe.multiple),
      });
    }
    await image.jpeg({ quality: recipe.quality }).toFile(`${made}.part`);
    renameSync(`${made}.part`, made);
  }
  copyFileSync(made, dest);
}

// Run in almanac/ before the farm serializes the game copy of the book.
export async function exportPictures(book, cache, out) {
  await import("./drawings.mjs");
  const folder = join(out, "pictures");
  mkdirSync(folder, { recursive: true });
  mkdirSync(cache, { recursive: true });
  const sources = new Set();
  for (const entry of book.entries) {
    for (const picture of [entry.hero, ...entry.sections.map((s) => s.picture)]) {
      if (!picture) continue;
      sources.add(picture.src);
      picture.large = `${basename(picture.src, ".webp")}-full.jpg`;
    }
  }

  // Bound concurrent decodes on a cold cache.
  const pending = sources.values();
  async function worker() {
    for (const src of pending) {
      const raw = readFileSync(join("public/almanac", src));
      const name = basename(src, ".webp");
      await render(raw, thumbnail, cache, join(folder, `${name}.jpg`));
      await render(raw, full, cache, join(folder, `${name}-full.jpg`));
    }
  }
  await Promise.all(Array.from({ length: 4 }, worker));
}
