import { spawn } from "node:child_process";
import { createRequire } from "node:module";

const next = createRequire(import.meta.url).resolve("next/dist/bin/next");
const build = spawn(process.execPath, [next, "build"], { stdio: ["inherit", "inherit", "pipe"] });

// Next repeats the same error for many routes, then drops its cause from the
// final message. Keep the first cause visible even in a short release log.
let errors = "";
build.stderr.setEncoding("utf8");
build.stderr.on("data", (chunk) => {
  process.stderr.write(chunk);
  if (errors.length < 65536) errors += chunk;
});
build.on("close", (code) => {
  process.exitCode = code ?? 1;
  if (code === 0) return;
  const cause = errors.match(/\[cause\]:\s*([\s\S]+?)(?=\n\s*at |$)/)?.[1];
  if (cause) console.error("[Almanac]", cause.replace(/\s+/g, " ").slice(0, 800));
});
