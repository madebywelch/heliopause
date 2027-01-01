import { readFileSync } from "node:fs";

const runtime = (name) => readFileSync(`../Assets/Heliopause/Runtime/${name}.cs`, "utf8");
const hands = runtime("Hands");
const keyMap = runtime("KeyMap");
const defaults = new Map();
for (const [, id, key] of keyMap.matchAll(/new\(Place\.\w+,"([\w.]+)","[^"]+",Key\.(\w+)\)/g))
  defaults.set(id, key);

const keys = new Set(defaults.values());
// Escape, chat, menus and belt slots are outside the rebindable table.
for (const [, key] of hands.matchAll(
  /Key\.(Escape|Enter|Backspace|LeftBracket|RightBracket|\w+Arrow)\b/g,
))
  keys.add(key);
const slots = Number(runtime("Inventory").match(/const int BeltSize=(\d+)/)?.[1]);
if (!defaults.size || !slots || !hands.includes("Key.Digit1+i")) throw Error("Missing game keys");
for (let i = 1; i <= slots; i++) keys.add(String(i % 10));

const buttons = new Set();
const actions = new Set();
for (const [, action, button] of hands.matchAll(/new\(Act\.(\w+),[^,]+,Btn\.(\w+),/g)) {
  buttons.add(button);
  actions.add(`${action}:${button}`);
}
if (!buttons.size) throw Error("Missing game buttons");

// A key can still exist at the helm after disappearing on foot. Check the
// defaults used together in the walkthrough as well as individual names.
for (const [id, key, action, button] of [
  ["foot.tools", "Backquote", "Tools", "Down"],
  ["foot.pack", "Tab", "Pack", "Up"],
  ["foot.use", "E", "Use", "Square"],
  ["foot.parts", "Q", "Parts", "L1"],
  ["ship.engine", "I", "Engine", "Left"],
  ["ship.rise", "Space", "Rise", "R2"],
  ["ship.brake", "X", "Brake", "Circle"],
  ["ship.gear", "L", "Gear", "Up"],
  ["ship.sink", "C", "Sink", "L2"],
  ["ship.stand", "F", "Leave", "Triangle"],
  ["all.almanac", "F1", "Almanac", "Touch"],
]) {
  if (defaults.get(id) !== key || !actions.has(`${action}:${button}`))
    throw Error(`Review Almanac instructions for ${id}: expected ${key} / ${button}`);
}

const aliases = new Map(
  Object.entries({
    "[": "LeftBracket",
    "]": "RightBracket",
    Esc: "Escape",
    Shift: "LeftShift",
    Ctrl: "LeftCtrl",
    Alt: "LeftAlt",
    Option: "LeftAlt",
    "`": "Backquote",
    backtick: "Backquote",
    backquote: "Backquote",
    Right: "RightArrow",
    Left: "LeftArrow",
    Up: "UpArrow",
    Down: "DownArrow",
    Touchpad: "Touch",
    touchpad: "Touch",
    RT: "R2",
    LT: "L2",
    RB: "R1",
    LB: "L1",
    "right trigger": "R2",
    "left trigger": "L2",
    "right stick": "RS",
    "left stick": "LS",
  }),
);

export function checkControls(page, source, errors) {
  function check(name) {
    const key = aliases.get(name) ?? name;
    if (name.startsWith("D-pad ")) {
      const direction = name.slice(6);
      if (buttons.has(direction[0].toUpperCase() + direction.slice(1))) return;
    } else if (keys.has(key) || buttons.has(key) || name === "Mouse") return;
    errors.add(`${page}: unknown default control ${name}`);
  }

  // Ignore Next's serialized data and the unassigned physical keycaps on the diagram.
  const html = source
    .replace(/<script\b[^>]*>[\s\S]*?<\/script>/g, "")
    .replace(/<div class="keyboard"[\s\S]*?(?=<div class="mouse )/g, "");
  for (const [, name] of html.matchAll(/<kbd\b[^>]*>([^<]+)<\/kbd>/g)) check(name);
  const prose = html
    .replace(/<[^>]*>/g, (tag) => ` ${tag.match(/\balt="([^"]*)"/)?.[1] ?? ""} `)
    .replace(/\s+/g, " ");
  if (/\bWASD\b/.test(prose)) for (const key of "WASD") check(key);
  for (const [name] of prose.matchAll(
    /\b(?:F\d+|[LR]\d+|RT|LT|RB|LB|D-pad (?:up|down|left|right)|Circle|Cross|Square|Triangle|[Tt]ouchpad|[Bb]acktick|[Bb]ackquote|Backspace|Esc(?:ape)?|Ctrl|Shift|Alt|Tab|(?:left|right) (?:trigger|stick))\b/g,
  ))
    check(name.replace(/^Back(tick|quote)$/, "back$1"));
  for (const [, name] of prose.matchAll(
    /\b(?:with|or|then|and) ([A-Z]|Space|Enter|Option|Right|Left|Up|Down|Create|Options)\b/g,
  ))
    check(name);
  for (const [, name] of prose.matchAll(
    /\b(?:[Pp]ress(?:ing)?|[Tt]ap|[Hh]old(?:ing)?|[Rr]elease|[Hh]it) (?:only )?([A-Z]|[0-9]|Space|Enter|Option|Right|Left|Up|Down|Create|Options|Delete|Home|End|Insert|Caps Lock|Page Up|Page Down)\b/g,
  ))
    check(name);
}
