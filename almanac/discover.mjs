import { readdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { pathToFileURL } from "node:url";

// Static imports keep Next and Vitest on the same module graph.
export function discover(root) {
  const imports = [];
  function modules(folder, pattern) {
    return readdirSync(join(root, folder), { recursive: true })
      .filter((file) => file.endsWith(folder === "content" ? ".ts" : ".tsx"))
      .sort()
      .map((file) => {
        const key = pattern.exec(file)?.[1];
        if (!key) throw Error(`Unexpected file: ${folder}/${file}`);
        const name = `module${imports.length}`;
        imports.push(`import ${name} from "../${folder}/${key}";`);
        return `  "${key}": ${name},`;
      });
  }
  const content = modules("content", /^([a-z0-9-]+\/[a-z0-9-]+)\.ts$/);
  const kinds = modules("app/kinds", /^([a-z0-9-]+)\.tsx$/);
  writeFileSync(
    join(root, "lib/discovered.ts"),
    [
      ...imports,
      "export const content = {",
      ...content,
      "};",
      "export const kinds = {",
      ...kinds,
      "};",
      "",
    ].join("\n"),
  );
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) discover(".");
