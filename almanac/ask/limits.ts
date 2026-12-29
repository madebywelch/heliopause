import { defaultModel, maxTokens, type Tokens } from "./models";
import { ratelimits } from "./ratelimits.json";

type Limiter = { limit(options: { key: string }): Promise<{ success: boolean }> };
type Database = {
  prepare(sql: string): {
    bind(...values: (string | number)[]): {
      first<T>(): Promise<T | null>;
      run(): Promise<unknown>;
    };
  };
};
export type LimitsEnv = {
  ASK_DB?: Database;
  ASK_SECRET?: string;
  ASK_VISITOR?: Limiter;
  ASK_ALL?: Limiter;
  AI_MODEL?: string;
};

export const limits = {
  bytes: 2048,
  letters: 300,
  seconds: 15,
  visitor: 30,
  calls: 300,
  day: 330_000_000,
  month: 10_000_000_000,
  neurons: 8_000_000_000,
};

// Integer nanodollars for Gemini, microneurons for Workers AI.
// https://developers.cloudflare.com/workers-ai/platform/pricing/
function cost(paid: boolean, { input, output }: Tokens) {
  return paid
    ? { nanos: input * 300 + output * 2500, neurons: 0 }
    : { nanos: 0, neurons: input * 18182 + output * 27273 };
}

function network(address: string) {
  if (!address.includes(":")) return address;
  // URL canonicalizes embedded IPv4 and leading zeroes. Expand :: before taking /64.
  const [left, right] = new URL(`http://[${address}]/`).hostname.slice(1, -1).split("::");
  const high = left ? left.split(":") : [];
  const low = right ? right.split(":") : [];
  return [...high, ...Array(8 - high.length - low.length).fill("0"), ...low].slice(0, 4).join(":");
}

const encoder = new TextEncoder();
const dayOf = (time: number) => new Date(time).toISOString().slice(0, 10);
const dayMs = 86400000;

// A single writer statement checks both the first call of a month/day and all
// later calls. Visitor keys and question keys are separate, never paired.
const reserve = `
INSERT INTO ask_day(day,calls,nanos,microneurons,visitors,pending)
SELECT ?1, 1, ?2, ?3, json_set('{}', ?4, 1, ?5, ?6), json_set('{}', ?7, ?6)
WHERE ?2 <= ?8 AND ?3 <= ?9
  AND (SELECT coalesce(sum(nanos),0) FROM ask_day WHERE day BETWEEN ?10 AND ?1) + ?2 <= ?11
  AND NOT EXISTS (SELECT 1 FROM ask_day WHERE day = ?12 AND json_extract(visitors,?13) > ?14)
  AND NOT EXISTS (SELECT 1 FROM ask_cache WHERE day = ?1 AND digest = ?15)
ON CONFLICT(day) DO UPDATE SET
  calls = calls + 1, nanos = nanos + excluded.nanos,
  microneurons = microneurons + excluded.microneurons,
  visitors = json_set(visitors, ?4, coalesce(json_extract(visitors,?4),0)+1, ?5, ?6),
  pending = json_set(pending, ?7, ?6)
WHERE calls < ?16 AND nanos + excluded.nanos <= ?8
  AND microneurons + excluded.microneurons <= ?9
  AND coalesce(json_extract(visitors,?4),0) < ?17
  AND coalesce(json_extract(visitors,?5),0) <= ?14
  AND coalesce(json_extract(pending,?7),0) <= ?14
RETURNING calls`;

export type Reply = { answer: string; entries: string[] };

type Booking =
  | { retry: number }
  | { cached: Reply }
  | { expires: number; finish(tokens?: Tokens, reply?: Reply): Promise<void> };

export async function bookCall(
  env: LimitsEnv,
  address: string | null,
  system: string,
  question: string,
): Promise<Booking | undefined> {
  const {
    ASK_DB: db,
    ASK_SECRET: secret,
    ASK_VISITOR: visitor,
    ASK_ALL: all,
    AI_MODEL: model = defaultModel,
  } = env;
  if (!db || !secret || !address || !visitor || !all) return;
  const now = Date.now();
  const day = dayOf(now);
  const yesterday = dayOf(now - dayMs);
  const key = await crypto.subtle.importKey(
    "raw",
    encoder.encode(secret),
    { name: "HMAC", hash: "SHA-256" },
    false,
    ["sign"],
  );
  async function hash(value: string) {
    const bytes = await crypto.subtle.sign("HMAC", key, encoder.encode(value));
    return Array.from(new Uint8Array(bytes), (byte) => byte.toString(16).padStart(2, "0")).join("");
  }
  const ip = network(address);
  const id = await hash(`${day}:${ip}`);
  if (!(await visitor.limit({ key: id })).success || !(await all.limit({ key: "ask" })).success)
    return { retry: ratelimits[0].simple.period };

  const digest = await hash(JSON.stringify([day, model, system, question]));
  const readCache = () =>
    db
      .prepare("SELECT reply FROM ask_cache WHERE day=? AND digest=?")
      .bind(day, digest)
      .first<{ reply: string }>();
  const cached = await readCache();
  if (cached) return { cached: JSON.parse(cached.reply) as Reply };

  // Allow one token per UTF-8 byte plus framing for the two text messages.
  const paid = model === defaultModel;
  const held = cost(paid, {
    input: encoder.encode(system + question).length + 256,
    output: maxTokens,
  });
  const count = `$.n${id}`;
  const busy = `$.b${id}`;
  const pending = `$.q${digest}`;
  const expires = now + limits.seconds * 1000;
  const previous = `$.b${await hash(`${yesterday}:${ip}`)}`;
  const row = await db
    .prepare(reserve)
    .bind(
      day,
      held.nanos,
      held.neurons,
      count,
      busy,
      expires,
      pending,
      limits.day,
      limits.neurons,
      `${day.slice(0, 7)}-01`,
      limits.month,
      yesterday,
      previous,
      now,
      digest,
      limits.calls,
      limits.visitor,
    )
    .first();
  if (dayOf(Date.now()) !== day || Date.now() >= expires) return;
  if (!row) {
    const active = await db
      .prepare(`SELECT 1 FROM ask_day WHERE
      (day=? AND (json_extract(visitors,?)>? OR json_extract(pending,?)>?))
      OR (day=? AND json_extract(visitors,?)>?)`)
      .bind(day, busy, now, pending, now, yesterday, previous, now)
      .first();
    if (active) return { retry: limits.seconds };
    // The other writer may have filled the cache between the read and reservation.
    const filled = await readCache();
    if (filled) return { cached: JSON.parse(filled.reply) as Reply };
    return { retry: Math.ceil((dayMs - (now % dayMs)) / 1000) };
  }

  return {
    expires,
    async finish(tokens?: Tokens, reply?: Reply) {
      const actual = tokens ? cost(paid, tokens) : held;
      try {
        if (reply && dayOf(Date.now()) === day) {
          await db
            .prepare("INSERT OR IGNORE INTO ask_cache(day,digest,reply) VALUES(?,?,?)")
            .bind(day, digest, JSON.stringify(reply))
            .run();
        }
      } finally {
        // A late result must never release a newer request's lease.
        await db
          .prepare(`UPDATE ask_day SET nanos=nanos+?1, microneurons=microneurons+?2,
        visitors=CASE WHEN json_extract(visitors,?3)=?4 THEN json_remove(visitors,?3) ELSE visitors END,
        pending=CASE WHEN json_extract(pending,?5)=?4 THEN json_remove(pending,?5) ELSE pending END
        WHERE day=?6`)
          .bind(
            actual.nanos - held.nanos,
            actual.neurons - held.neurons,
            busy,
            expires,
            pending,
            day,
          )
          .run();
      }
    },
  };
}
