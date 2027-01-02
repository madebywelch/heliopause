// Cuts docs/flight-guide.md into the parts that the answering service reads beside the Almanac. Writes ask/guide.json.
import { readFileSync, writeFileSync } from "node:fs";
import { pathToFileURL } from "node:url";
import { windowsAndLinux } from "../lib/platforms.mjs";

const most = 1600;

/** Every cell with the name of its column, so that a row still says what it means when it stands alone. */
function table(rows) {
  const [head, , ...body] = rows
    .trim()
    .split("\n")
    .map((row) =>
      row
        .slice(1, -1)
        .split("|")
        .map((cell) => cell.trim()),
    );
  const line = ([first, ...cells]) => {
    const said = cells.flatMap((cell, i) => {
      if (!cell) return [];
      return [cells.length > 1 ? `${head[i + 1]}: ${cell}` : cell];
    });
    return `${first}: ${said.join(". ")}`;
  };
  return `${body.map(line).join("\n")}\n`;
}

function plain(text) {
  return text
    .replace(/<[^>]+>|!\[[^\]]*\]\([^)]*\)/g, "")
    .replace(/\[([^\]]*)\]\([^)]*\)/g, "$1")
    .replace(/\*\*|`/g, "")
    .replace(/(?:^\|.*\|$\n?)+/gm, table)
    .replace(/\n{3,}/g, "\n\n")
    .trim();
}

/** Sounder is retired. Whoever asks must not be sent to her. */
function current(line) {
  if (windowsAndLinux) {
    line = line
      .replace("Option + E (Mac), Alt + E (Windows)", "Alt + E")
      .replace(/\b(?:Either )?Option(?: on Mac or Alt on Windows| or Alt)?\b/g, "Alt")
      .split(/(?<=[.!?]) /)
      .filter((sentence) => !/\b(?:macOS|Mac|M5 Max)\b/.test(sentence))
      .join(" ");
  }
  if (!line.includes("Sounder")) return line;
  return line
    .split(/(?<=[.!?]) /)
    .filter((sentence) => !sentence.includes("Sounder"))
    .join(" ");
}

export function cut(markdown) {
  const parts = [];
  const pieces = markdown.split(/^(#{1,4}) (.*)$/m);
  let chapter = "";
  for (let i = 1; i < pieces.length; i += 3) {
    const level = pieces[i].length;
    const name = plain(pieces[i + 1]);
    if (windowsAndLinux && name === "Mac local builds") continue;
    if (level <= 2) chapter = name;
    const heading = level <= 2 || !chapter ? name : `${chapter}, ${name}`;
    let text = "";
    for (const line of plain(pieces[i + 2])
      .split("\n")
      .map(current)) {
      if (text.length + line.length > most && text.trim()) {
        parts.push({ heading, text: text.trim() });
        text = "";
      }
      text += `${line}\n`;
    }
    if (text.trim()) parts.push({ heading, text: text.trim() });
  }
  return parts;
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? "").href) {
  const guide = new URL("../../docs/flight-guide.md", import.meta.url);
  const parts = cut(readFileSync(guide, "utf8"));
  if (parts.length < 40) throw Error(`Only ${parts.length} parts in the flight guide`);
  writeFileSync(new URL("./guide.json", import.meta.url), JSON.stringify(parts));
}
