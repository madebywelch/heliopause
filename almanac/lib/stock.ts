import { readFileSync } from "node:fs";
import { resolve } from "node:path";

const runtime = resolve(process.cwd(), "../Assets/Heliopause/Runtime");
const shape = readFileSync(resolve(runtime, "HomeShape.cs"), "utf8");
const costs = shape.split("int Kg(HomeKind kind) => kind switch")[1]?.split("};")[0];
export function kg(part: string) {
  const value = costs?.match(new RegExp(`HomeKind\\.${part}\\s*=>\\s*(\\d+)(?=\\s*,)`))?.[1];
  if (!value) throw Error(`Missing stock cost for ${part} in HomeShape.Kg`);
  return Number(value);
}
export const shell = kg("Deck") + kg("Roof") + 3 * kg("Wall") + kg("Door");
