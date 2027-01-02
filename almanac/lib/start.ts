import { changed, find, number, readGame, SourceError, text } from "./game";

const one = (file: string, pattern: RegExp) => number(find(text(file), pattern)[0]);

// Dressing.cs, OutsideAir.cs, Expedition.cs, HullDamage.cs and FlightHint in Instruments.cs.
export const limits = readGame("flight limits", () => ({
  noAir: one("Dressing", /submerged\?\d+:(\d+)/),
  refill: one("Expedition", /RefillTime=(\d+)/),
  openRefill: one("Expedition", /OpenRefill=(\d+)/) / 60,
  touch: one("HullDamage", /GearLimit=(\d+)/),
}));

// Outfit.cs: seconds of air, and the range of warmth a suit copes with by itself.
export const suits =
  readGame("suits", () => {
    const suits = [...text("Outfit").matchAll(/new\("(\w[\w ]* suit)",(\d+),(-?\d+),(\d+)/g)].map(
      ([, name, tank, low, high]) => ({
        name: name[0].toUpperCase() + name.slice(1),
        minutes: number(tank) / 60,
        low: number(low),
        high: number(high),
      }),
    );
    if (suits.length !== 3) changed("The number of suits has changed");
    return suits;
  }) ?? [];

// KeyMap.cs: everything a key does before the player moves it.
export type Place = "Foot" | "Helm" | "Trike" | "Everywhere";
export const deeds =
  readGame("keyboard actions", () => {
    const deeds = [
      ...text("KeyMap").matchAll(/new\(Place\.(\w+),"([\w.]+)","([^"]+)",Key\.(\w+)\)/g),
    ].map(([, place, id, title, key]) => ({ place: place as Place, id, title, key }));

    if (!deeds.length) throw new SourceError("Missing KeyMap table");
    return deeds;
  }) ?? [];

// Inventory.cs limits the numbered belt shortcuts read by Hands.Digit.
const beltSize = one("Inventory", /const int BeltSize=(\d+)/);

// ProximityFlight.cs (LevelApproachDistance), QuestText.cs (SurfaceFlight, ReleaseThrust), Avionics.cs, VesselAudio.cs (BrakeWarning), Hands.cs and Expedition.cs (Leveling).
export const flightCues = [
  {
    heading: "When Swift says BRAKE NOW",
    keywords: [
      "terrain warning",
      "falling",
      "braking",
      "ore quest",
      "overshoot",
      "passed the mark",
    ],
    body: "On the way to ore or home, the faster you fly, the sooner the quest tells you to brake. At “Get ready to brake”, release thrust and coast through the countdown. On cruise or a low pass, the quest can skip straight to “Tap”. Listen for Swift’s warning and tap X or Circle once when prompted.\nA brake warning takes priority over climb and landing cues. At BRAKE or BRAKE NOW, release thrust, including climb or descent. Tap X or Circle once.\nIf Swift already says BRAKING, leave the controls alone. A second tap on Circle releases the brake. Wait for HOLD. If the distance to Home or the ore keeps growing as you fly, brake and turn toward the mark before pressing W again.",
    picture: {
      src: "/drawing-0491-brake.webp",
      alt: "At BRAKE NOW, release thrust and tap X or Circle once. At BRAKING, wait.",
    },
  },
  {
    heading: "When Swift is upside down",
    keywords: ["inverted", "roll", "level out", "turn cue"],
    body: "In flight, watch for “Level Swift” in place of a turn. Press R once. On a controller, press D-pad down and choose More → Level the ship.\nWhile the quest says “Wait for Swift to level out”, keep the mouse or right stick still. Steering or pressing R again cancels the manoeuvre. Once level, follow the next flight or landing cue.",
    picture: {
      src: "/drawing-0491-level.webp",
      alt: "An inverted horizon turns upright. Press R once and wait for the ground to settle below the sky.",
    },
  },
  {
    // QuestText.cs (LandingStep, BrakeStep). The braking height depends on descent speed and load.
    heading: "Land over the mark",
    keywords: ["gear down", "lower the landing gear", "coast down", "slow descent"],
    body: "Once you’re over the ore or home marker, check the flight panel. If it reads GEAR 4/4, leave the legs down. Swift can descend at landing speed even from a high hover.\nIf it reads GEAR UP, hold C or L2 when prompted to descend. Release when the visor says to coast. Brake on cue, then press L or D-pad up at “Lower the landing gear”.\nWith the legs down, follow any brake or level cue. Hold only C or L2 to land on flat, dry ground.",
    picture: {
      src: "/drawing-0505-gear.webp",
      alt: "GEAR UP means lower the legs on cue. At GEAR 4/4 leave them down. Hold C or L2 to land.",
    },
  },
];

// GroundGrid.cs, Weather.Sight, ShipRadar.shader, KeyMap.cs and Hands.cs.
// Swift uses the default ranges in ShipType.cs and LifeDetector.cs.
export const terrainRadar = [
  {
    heading: "Land with the ground grid",
    keywords: ["night landing", "can’t see the ground", "terrain radar", "scan pulse"],
    body: "At the helm, press Tab or choose More > Scan pulse on a controller. A grid follows the scan ring across the ground. It stays for about 15 seconds, then fades. Fly within scan range first. On Swift, Wildlife reaches 200 m and Ore reaches 1.5 km.\nAim for pale lines on gentle ground. Amber marks slopes too steep to land on and outlines nearby homes. Broken teal lines mark water.\nBelow about 1 km, the grid appears on its own when darkness, heavy storms or fog hide the ground, even under a full moon. It fades when you can see again or land.",
    picture: {
      src: "/ground-grid.webp",
      alt: "Through Swift’s windscreen at night, a pale grid follows the ground around a home with lit windows.",
    },
  },
];

// What fits on a key cap.
const short: Record<string, string> = {
  "foot.ahead": "Walk",
  "foot.back": "Back",
  "foot.left": "Left",
  "foot.right": "Right",
  "foot.run": "Run",
  "foot.crouch": "Crouch",
  "foot.jump": "Jump, climb, swim up",
  "foot.use": "Use",
  "foot.mount": "Ride",
  "foot.hose": "Refill",
  "foot.pack": "Pack",
  "foot.tools": "Mode",
  "foot.parts": "Parts",
  "foot.drop": "Drop",
  "foot.next": "Next",
  "foot.takeBack": "Undo",
  "foot.undo": "Remove",
  "foot.copy": "Copy",
  "foot.lash": "Lash",
  "foot.plant": "Case",
  "foot.pair": "Name",
  "foot.kind": "Send",
  "ship.ahead": "Go",
  "ship.back": "Reverse",
  "ship.left": "Left",
  "ship.right": "Right",
  "ship.rise": "Rise",
  "ship.sink": "Sink",
  "ship.boost": "Boost",
  "ship.rollLeft": "Roll",
  "ship.rollRight": "Roll",
  "ship.brake": "Brake and hold",
  "ship.cruise": "Cruise",
  "ship.engine": "Engines",
  "ship.hover": "Brake / release",
  "ship.gear": "Gear",
  "ship.ramp": "Ramp",
  "ship.level": "Level",
  "ship.warp": "Warp",
  "ship.time": "Time",
  "ship.stand": "Stand",
  "ship.pulse": "Scan",
  "ship.scanMode": "Life, ore",
  "ship.point": "Pointer",
  "all.map": "Map",
  "all.mark": "Mark",
  "all.scan": "Damage",
  "all.outside": "Outside",
  "all.steps": "Steps",
  "all.numbers": "Numbers",
  "all.almanac": "Almanac",
  "all.quests": "Quests",
  "all.news": "News",
  "all.shot": "Picture",
  "all.crew": "Crew",
  "all.weather": "Creative",
};
const cap = (d: (typeof deeds)[number]) => {
  if (d.place !== "Trike" && !short[d.id]) changed(`No short word for ${d.id}`);
  return { id: d.id, place: d.place, word: short[d.id] ?? d.title };
};
const printed: Record<string, string> = {
  Period: ".",
  Backquote: "`",
  LeftShift: "Shift",
  LeftCtrl: "Ctrl",
  LeftAlt: "Alt",
};
export const label = (key: string) => printed[key] ?? key;

// A keyboard of 15 units, four columns to a unit. Keys that cannot be moved are named here.
const fixed: Record<string, string> = {
  Escape: "Menu",
  Enter: "Chat",
};
const rows: (string | [string, number])[][] = [
  [
    ["Escape", 6],
    ..."F1 F2 F3 F4 F5 F6 F7 F8 F9".split(" ").map((k) => [k, 6] as [string, number]),
  ],
  ["Backquote", ..."1234567890-=", ["Back", 8]],
  [["Tab", 6], ..."QWERTYUIOP[]", ["\\", 6]],
  [["Caps", 7], ..."ASDFGHJKL;'", ["Enter", 9]],
  [["LeftShift", 9], ..."ZXCVBNM,", "Period", "/", ["Shift ", 11]],
  [
    ["LeftCtrl", 7],
    ["LeftAlt", 7],
    ["Space", 32],
    ["Alt ", 7],
    ["Ctrl ", 7],
  ],
];
export const keyboard = rows.map((row) =>
  row.map((k) => {
    const [key, width] = typeof k === "string" ? ([k, 4] as const) : k;
    const does = deeds.filter((d) => d.key === key && d.place !== "Trike").map(cap);
    // Hands.cs and GroundHand.Settings use fixed bracket keys in Dig mode.
    if (key === "[" || key === "]")
      does.push({
        id: key === "[" ? "dig.narrow" : "dig.widen",
        place: "Foot",
        word: key === "[" ? "Narrow" : "Widen",
      });
    return {
      key,
      width,
      name: key === "Escape" ? "Esc" : label(key).trim(),
      does,
      fixed: Number(key) >= 1 && Number(key) <= beltSize ? "Belt" : fixed[key],
    };
  }),
);
const drawn = new Set(keyboard.flat().map((k) => k.key));
for (const d of deeds) if (!drawn.has(d.key)) changed(`${d.key} is not on the keyboard`);
