import { createHash } from "node:crypto";
import { readdirSync, readFileSync } from "node:fs";

export default {
  output: "export",
  trailingSlash: true,
  images: { unoptimized: true },
  devIndicators: false,
  // Next stamps this into every route. Content and generated indexes change independently.
  generateBuildId() {
    const hash = createHash("sha256");
    const files = ["next.config.ts", "pnpm-lock.yaml", "postcss.config.mjs"];
    for (const dir of ["app", "lib", "ask"]) {
      for (const file of readdirSync(dir, { recursive: true, encoding: "utf8" })) {
        if (/\.(tsx?|css)$/.test(file) && !file.endsWith(".test.ts") && file !== "discovered.ts")
          files.push(`${dir}/${file}`);
      }
    }
    for (const file of files.sort()) hash.update(file).update("\0").update(readFileSync(file));
    return hash.digest("hex").slice(0, 24);
  },
};
