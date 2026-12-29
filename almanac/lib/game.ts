import { readFileSync } from "node:fs";
import { join } from "node:path";

export class SourceError extends Error {}

const exporting = process.env.ALMANAC_EXPORT === "1";
export function changed(message: string) {
  if (!exporting) throw new SourceError(message);
  console.warn(`[Almanac] ${message}`);
}

// Only failures identified by a game reader can be omitted. Page errors still propagate.
export function readGame<T>(table: string, read: () => T): T | null {
  try {
    return read();
  } catch (error) {
    if (!(error instanceof SourceError) || !exporting) throw error;
    console.warn(`[Almanac] Omitting ${table}: ${error.message}`);
    return null;
  }
}

export function file(path: string) {
  try {
    return readFileSync(join(process.cwd(), "../Assets/Heliopause", path));
  } catch (error) {
    throw new SourceError(String(error));
  }
}
export const text = (name: string) => file(`Runtime/${name}.cs`).toString("utf8");
export function number(s: string) {
  const value = Number(s.replaceAll("_", "").replace(/f$/, ""));
  if (!s.trim() || !Number.isFinite(value)) throw new SourceError(`Invalid number: ${s}`);
  return value;
}
export function find(source: string, pattern: RegExp) {
  const hit = source.match(pattern);
  if (!hit) throw new SourceError(`The game no longer says ${pattern}`);
  return hit.slice(1);
}

export const omitted = Symbol("unavailable game fact");
