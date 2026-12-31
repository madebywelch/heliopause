import { omitted, readGame, SourceError, text } from "./game";

const shape = readGame("building stock", () => text("HomeShape"));
const costs = shape?.split("int Kg(HomeKind kind) => kind switch")[1]?.split("};")[0];
function kg(part: string) {
  const value = costs?.match(
    new RegExp(`HomeKind\\.${part}(?: or HomeKind\\.\\w+)*\\s*=>\\s*(\\d+)(?=\\s*,)`),
  )?.[1];
  if (!value) throw new SourceError(`Missing stock cost for ${part} in HomeShape.Kg`);
  return Number(value);
}

// HomeCost.Of uses one block per kg for parts with no bars or frame.
export function blocks(part: string, label = "Cost") {
  return readGame(part, () => [label, String(kg(part)), "blocks"]) ?? omitted;
}

export function weight(label: string, parts: string[], base = 0) {
  return (
    readGame(label, () => [
      label,
      String(parts.reduce((sum, part) => sum + kg(part), base)),
      "kg",
    ]) ?? omitted
  );
}
// HomeCost.Of assigns bars first. The rest of a fitting's mass is blocks.
export function fittingCost(part: string) {
  const recipe = shape?.match(
    new RegExp(
      `^\\s*(?:HomeKind\\.\\w+ or )*HomeKind\\.${part}(?: or HomeKind\\.\\w+)*\\s*=>\\s*new\\(0,([^)]*)\\)`,
      "m",
    ),
  )?.[1];
  if (!recipe) throw new SourceError(`Missing bar cost for ${part} in HomeCost.Of`);
  const total = kg(part);
  let blocks = total;
  const bars = recipe.split(",").map((item): [string, number] => {
    const match = item.trim().match(/^(\w+):\s*(\d+)$/);
    if (!match) throw new SourceError(`Unknown material cost for ${part}: ${item}`);
    blocks -= Number(match[2]);
    return [match[1], Number(match[2])];
  });
  if (blocks < 0) throw new SourceError(`Bars exceed weight of ${part}`);
  return { total, blocks, bars };
}

export function fittingName(part: string) {
  const name = shape?.match(new RegExp(`HomeKind\\.${part}\\s*=>\\s*"([^"]+)"`))?.[1];
  if (!name) throw new SourceError(`Missing name for ${part} in HomeShape.Name`);
  return name;
}

export function fitting(part: string, label: string) {
  return (
    readGame(part, () => {
      const { total, blocks, bars } = fittingCost(part);
      const materials = bars.map(([what, count]) => `${count} ${what}`);
      if (blocks) materials.unshift(`${blocks} blocks`);
      return [label, materials.join(" + "), `(${total} kg)`];
    }) ?? omitted
  );
}
