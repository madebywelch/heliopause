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

// HomeCost.Of assigns bars first. The rest of a fitting's mass is blocks.
export function fitting(part: string, label: string) {
  const recipe = shape.match(
    new RegExp(
      `^\\s*(?:HomeKind\\.\\w+ or )*HomeKind\\.${part}(?: or HomeKind\\.\\w+)*\\s*=>\\s*new\\(0,([^)]*)\\)`,
      "m",
    ),
  )?.[1];
  if (!recipe) throw Error(`Missing bar cost for ${part} in HomeCost.Of`);
  const total = kg(part);
  let blocks = total;
  const materials = recipe.split(",").map((item) => {
    const match = item.trim().match(/^(\w+):\s*(\d+)$/);
    if (!match) throw Error(`Unknown material cost for ${part}: ${item}`);
    blocks -= Number(match[2]);
    return `${match[2]} ${match[1]}`;
  });
  if (blocks < 0) throw Error(`Bars exceed weight of ${part}`);
  if (blocks) materials.unshift(`${blocks} blocks`);
  return [label, materials.join(" + "), `(${total} kg)`];
}
