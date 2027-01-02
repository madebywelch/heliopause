import { file, find, number, omitted, readGame, SourceError, text } from "./game";
export const order = ["vesper", "ochre", "lumen", "rime", "cinder"] as const;
export type WorldId = (typeof order)[number];

export const round = (x: number, digits = 0) =>
  x
    .toLocaleString("en-US", { minimumFractionDigits: digits, maximumFractionDigits: digits })
    .replace("-", "\u2212");
type Fact = [string, string, string];
export const system = readGame("world tables", () => {
  const shape = text("WorldShape");
  const ocean = text("OceanWorld");
  const solar = text("SolarSystem");
  const climate = text("WorldClimate");
  const binary = text("BinarySystem");
  const squall = text("Squall");
  const air = text("WorldAtmosphere");
  const suits = text("Outfit");
  const elements = text("Elements");

  // SolarSystem.cs: the star, and the distance that counts as full light.
  const starRadius = number(find(solar, /Radius=([\d_]+)/)[0]) / 1000;
  const starMu = number(find(solar, /Mu=([\d.e]+)/)[0]);
  const vesperDistance = number(find(solar, /Distance=([\d_]+)/)[0]);
  // BinarySystem.cs: mean distances from the star, the last row of Mean.
  const means = find(binary, /\{ ([^}]+) \}\s*\};/)[0]
    .split(",")
    .map((s) => number(s.trim()));
  const month = (i: number) => number(find(binary, new RegExp(`Month[^;]*\\b${i}=>([\\d_]+)`))[0]);
  const months = { rime: month(3) / 3600, cinder: month(4) / 3600 };
  const pole = find(binary, /Pole=math\.normalize\(new double3\(([^)]+)\)/)[0]
    .split(",")
    .map(number);

  // BinarySystem.GravityAt for a new journey at sea level. ExtraGravity's
  // fade and radius factors are both one here. Orbits still use catalogue mu.
  const revision = find(binary, /\bDefaultGravity\s*=\s*(CurrentGravity|\d+)\s*;/)[0];
  const local =
    revision === "CurrentGravity" ? find(binary, /\bCurrentGravity\s*=\s*(\d+)/)[0] : revision;
  const extraGravity =
    number(local) === 0
      ? 0
      : number(
          find(binary, /return\s+([\d.]+)\s*\*\s*\(1-t\)\*\(1-t\)\*\(1\+2\*t\)\*scale\*scale;/)[0],
        );

  // OceanWorld.cs: seed and pull of each world. WorldShape.cs: radius and what lives there.
  const ochreRadius = number(find(shape, /OchreRadius = ([\d_]+)/)[0]);
  const bodies = [...shape.matchAll(/new\(\) \{ Radius = (\w+)([^}]*)\}/g)];
  if (bodies.length !== order.length) throw new SourceError("The number of worlds has changed");
  if (means.length !== order.length || pole.length !== 3)
    throw new SourceError("BinarySystem orbit table changed");
  const days = find(
    solar,
    /DayOf\(int world\) => world switch \{ 1=>([\d_]+), 2 or 3=>([\d_]+), _=>Period/,
  );
  const period = number(find(solar, /Period=([\d_]+)/)[0]);
  const table = [...climate.matchAll(/^\s*\(([\d.f,]+)\),?\s*\/\//gm)].map((m) =>
    m[1].split(",").map(number),
  );
  if (table.length !== order.length || table.some((row) => row.length < 6))
    throw new SourceError("The climate table has changed");

  function scramble(h: number) {
    h = Math.imul(h ^ (h >>> 16), 0x7feb352d);
    h = Math.imul(h ^ (h >>> 15), 0x846ca68b);
    return (h ^ (h >>> 16)) >>> 0;
  }
  const clamp = (x: number) => Math.min(1, Math.max(0, x));
  const fade = (a: number, b: number, x: number) => {
    const t = clamp((x - a) / (b - a));
    return t * t * (3 - 2 * t);
  };

  // WorldClimate.cs, Follow: what each hour adds where the sun passes overhead, from noon on.
  const Turn = 128;
  function follow(row: number[], day: number) {
    const w: number[] = Array(Turn).fill(0);
    for (const [swing, lag] of [
      [row[2], row[3]],
      [row[4], row[5]],
    ]) {
      if (swing <= 0) continue;
      const fine = 16;
      const slow = (lag * 3600 * 2 * Math.PI) / day;
      const step = (2 * Math.PI) / (Turn * fine);
      let h = 1 / Math.PI;
      for (let n = 0; n < 12 * Turn * fine; n++) {
        if (n % fine === 0 && n >= 11 * Turn * fine)
          w[(n / fine) % Turn] += swing * (Math.PI * h - 1);
        h += (Math.max(0, Math.cos((n + 0.5) * step)) - h) * (1 - Math.exp(-step / slow));
      }
    }
    return w;
  }

  // OceanWorld.cs, Catalog. ThermalZone.cs: degrees from the warm belt to a pole.
  const polar = 80 * number(find(text("ThermalZone"), /Polar=([\d.]+f)/)[0]);
  const pressure = number(find(air, /return (\d+) \* Squall\.DensityFor/)[0]);
  const [thin, rich] = find(air, /OxygenPercent = Mathf\.Lerp\(([\d.]+)f, (\d+)/).map(number);
  const [least, mostColumn] = [0.72, 1];
  find(squall, /Mathf\.Lerp\(\.72f, 1, Fade\(\.06f, \.84f, Channel\(world, 2, -2\)\)\)/);
  find(air, /SiteSeed\(world, 2, -3\)/);

  const worlds = order.slice(0, 4).map((id, i) => {
    const [seed, mu] = find(
      ocean,
      new RegExp(`\\("${id.toUpperCase()}", \\d, (0x[0-9a-f]+)u, ([\\d.e]+)`),
    ).map(Number);
    const site = (x: number, z: number) =>
      scramble((seed + Math.imul(1597334677, x) + Math.imul(2798796415, z)) >>> 0) / 4294967296;
    const radius = bodies[i][1] === "OchreRadius" ? ochreRadius : number(bodies[i][1]);
    const day = i === 1 ? number(days[0]) : i === 0 ? period : number(days[1]);
    const row = table[i];
    const light = (vesperDistance / means[i]) ** 2;
    const mean = 278.6 * (light * (1 - row[0])) ** 0.25 + row[1] - 273.15;
    const hours = follow(row, day);
    const tilt = i === 0 ? pole[0] / Math.hypot(...pole) : 1;
    const column = least + (mostColumn - least) * fade(0.06, 0.84, site(2, -2));
    const ground = pressure * column;
    return {
      id,
      diameter: (radius * 2) / 1000,
      gravity: mu / radius ** 2 + (id === "vesper" ? extraGravity : 0),
      day: day / 3600,
      distance: means[i] / 1000,
      pressure: ground,
      oxygen: (ground * (thin + (rich - thin) * site(2, -3))) / 100,
      alive: /Flora = true/.test(bodies[i][2]),
      // Sea level, along the line that crosses the equator where the sun passes overhead.
      // Latitude is counted from the cold poles, which on Vesper are not those of the sun.
      celsius: (latitude: number, turn: number) => {
        const s = Math.sin((latitude * Math.PI) / 180);
        const x = (((turn % 1) + 1) % 1) * Turn;
        const a = hours[Math.floor(x)];
        const b = hours[(Math.floor(x) + 1) % Turn];
        return mean - polar * s * s + Math.sqrt(1 - (tilt * s) ** 2) * (a + (b - a) * (x % 1));
      },
      high: mean + Math.max(...hours),
      low: mean + Math.min(...hours),
    };
  });
  const world = (id: string) => {
    const w = worlds.find((x) => x.id === id);
    if (!w) throw new SourceError(`No world ${id}`);
    return w;
  };

  // Outfit.cs: what the field suit copes with. OutsideAir.cs: the least oxygen without a visor.
  const suit = (() => {
    const [low, high] = find(suits, /new\("field suit",\d+,(-?\d+),(\d+)/).map(number);
    return { low, high };
  })();
  const outsideAir = text("OutsideAir");
  function breathLimit(id: string) {
    const [sea, share] = find(outsideAir, /SeaLevel=([\d.]+)f, Least=(\d+)/).map(number);
    const [offworld] = find(outsideAir, /OffworldLeast=(\d+)/).map(number);
    return (sea * (id === "vesper" ? share : offworld)) / 100;
  }
  // Elements.cs: seconds from well to fainting in the field suit, in the open.
  function endurance(celsius: number) {
    const [heater, limit] = find(elements, /Heater=(\d+), Limit=([\d.]+)f/).map(number);
    const [a, b] = find(elements, /Rate=1f\/\(([\d.]+)f\*(\d+)\)/).map(number);
    const beyond = Math.max(suit.low - celsius, celsius - suit.high, 0);
    const push = Math.min(3, beyond / heater) - limit;
    return push > 0 ? (a * b) / push : Number.POSITIVE_INFINITY;
  }

  // The same rows for every world, so that two pages can be laid side by side.
  function facts(id: string): Fact[] {
    const breath = breathLimit(id);
    const w = world(id);
    return [
      ["Diameter", round(w.diameter), "km"],
      ["Gravity", round(w.gravity, 2), "m/s²"],
      ["Mean distance from the star", round(w.distance), "km"],
      ["One day and night", round(w.day), "h"],
      ["Hottest hour, equator", round(w.high), "°C"],
      ["Coldest hour, equator", round(w.low), "°C"],
      ["Air pressure at sea level", round(w.pressure), "kPa"],
      ["Oxygen at sea level", round(w.oxygen), "kPa"],
      [
        "Without a visor",
        w.oxygen >= breath ? "Yes" : "No",
        w.oxygen >= breath ? "(near sea level)" : "(at any height)",
      ],
      // FloraField.ShowDawnflush, LifeGarden and LifeHemling.Hunt run outside WorldShape's general flora flag.
      w.alive
        ? ["Life", "Plants and animals", "on land"]
        : id === "ochre"
          ? ["Life", "Dawnflush, Dewnecks", "and Cellarers"]
          : ["Life", "Menders, Hemlings and Longhands", "under the ice"],
    ];
  }

  // The table of the game holds every place and speed once in Span seconds, planets and moons
  // only. Ephemeris.cs integrates between them, and so does this, with the same law.
  const orbits = readGame("orbital paths", () => {
    const span = number(find(text("Ephemeris"), /Span=(\d+)/)[0]);
    const bytes = file("Shore/Resources/Ephemeris.bytes");
    if (bytes.length < 480 || bytes.length % 240)
      throw new SourceError("Incomplete Ephemeris.bytes");
    const mus = [
      ...order.map((id) =>
        Number(find(ocean, new RegExp(`\\("${id.toUpperCase()}", \\d, \\w+, ([\\d.e]+)`))[0]),
      ),
      starMu,
    ];
    function entry(k: number) {
      const at = (n: number) => {
        const value = bytes.readDoubleLE((k * 30 + n) * 8);
        if (!Number.isFinite(value)) throw new SourceError("Invalid Ephemeris coordinates");
        return value;
      };
      const three = (i: number) => [at(i), at(i + 1), at(i + 2)];
      const x = order.map((_, i) => three(i * 6));
      const v = order.map((_, i) => three(i * 6 + 3));
      // The common centre of mass is the origin.
      const rest = (p: number[][]) =>
        [0, 1, 2].map((c) => -p.reduce((s, q, i) => s + q[c] * mus[i], 0) / starMu);
      x.push(rest(x));
      v.push(rest(v));
      return { x, v };
    }
    function travel(rows: number, visit: (seconds: number, x: number[][]) => void, step = 512) {
      const { x, v } = entry(0);
      const pull = () => {
        const a = x.map(() => [0, 0, 0]);
        for (let i = 0; i < 6; i++)
          for (let j = i + 1; j < 6; j++) {
            const d = [0, 1, 2].map((c) => x[j][c] - x[i][c]);
            const q = 1 / Math.hypot(...d) ** 3;
            for (let c = 0; c < 3; c++) {
              a[i][c] += d[c] * mus[j] * q;
              a[j][c] -= d[c] * mus[i] * q;
            }
          }
        return a;
      };
      let a = pull();
      for (let n = 0; n <= (rows * span) / step; n++) {
        visit(n * step, x);
        for (let i = 0; i < 6; i++)
          for (let c = 0; c < 3; c++) {
            v[i][c] += (a[i][c] * step) / 2;
            x[i][c] += v[i][c] * step;
          }
        a = pull();
        for (let i = 0; i < 6; i++) for (let c = 0; c < 3; c++) v[i][c] += (a[i][c] * step) / 2;
      }
    }

    // Seen from straight above the ring, in thousands of kilometres.
    const length = Math.hypot(...pole);
    const z = pole.map((p) => p / length);
    const cross = (a: number[], b: number[]) => [
      a[1] * b[2] - a[2] * b[1],
      a[2] * b[0] - a[0] * b[2],
      a[0] * b[1] - a[1] * b[0],
    ];
    const flat = cross(z, [0, 0, 1]);
    const e1 = flat.map((q) => q / Math.hypot(...flat));
    const e2 = cross(z, e1);
    const dot = (a: number[], b: number[]) => a.reduce((s, q, i) => s + q * b[i], 0);

    // One turn of each planet, one of each moon, and how far things stray in 50 table rows.
    const paths = (() => {
      const lines: [number, number][][] = order.map(() => []);
      const turn = [period, number(days[0]), number(days[1]), number(days[1]), period];
      const near = order.map(() => Number.POSITIVE_INFINITY);
      const far = order.map(() => 0);
      let sway = 0;
      let first: [number, number][] = [];
      travel(50, (t, x) => {
        const at = x.map((p) => [dot(p, e1) / 1e6, dot(p, e2) / 1e6] as [number, number]);
        if (t === 0) first = at;
        order.forEach((_, i) => {
          if (t <= turn[i] + 4096 && t % 2048 === 0) lines[i].push(at[i]);
          const host = i === 3 ? 2 : i === 4 ? 0 : 5;
          const r = Math.hypot(...x[i].map((q, c) => q - x[host][c])) / 1000;
          near[i] = Math.min(near[i], r);
          far[i] = Math.max(far[i], r);
        });
        sway = Math.max(sway, Math.hypot(...x[5]) / 1000);
      });
      return { lines, first, near, far, sway, days: (50 * span) / 86400 };
    })();

    return { paths, travel, entry };
  });
  return { worlds, world, extraGravity, months, starRadius, suit, orbits, facts, endurance };
});
export const facts = (id: string) => (system ? system.facts(id) : [omitted]);
