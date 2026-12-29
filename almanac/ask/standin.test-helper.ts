import { readFileSync } from "node:fs";
import { DatabaseSync } from "node:sqlite";
import { vi } from "vitest";
import { ratelimits } from "./ratelimits.json";

export const headers = { "Content-Type": "application/json", "CF-Connecting-IP": "192.0.2.1" };
export function standin(run: () => Promise<unknown>) {
  const sql = new DatabaseSync(":memory:");
  sql.exec(readFileSync(new URL("./schema.sql", import.meta.url), "utf8"));
  function limiter(name: string) {
    const config = ratelimits.find((r) => r.name === name)?.simple;
    if (!config) throw new Error(name);
    const hits = new Map<string, number>();
    return {
      limit: vi.fn(async ({ key }: { key: string }) => {
        const slot = `${key}:${Math.floor(Date.now() / 1000 / config.period)}`;
        const n = (hits.get(slot) ?? 0) + 1;
        hits.set(slot, n);
        return { success: n <= config.limit };
      }),
    };
  }
  return {
    sql,
    AI: { run },
    AI_GATEWAY_ID: "test",
    ASK_SECRET: "test-secret",
    ASK_VISITOR: limiter("ASK_VISITOR"),
    ASK_ALL: limiter("ASK_ALL"),
    ASK_DB: {
      prepare: (query: string) => ({
        bind: (...values: (string | number)[]) => ({
          first: async <T>() => (sql.prepare(query).get(...values) as T) ?? null,
          run: async () => sql.prepare(query).run(...values),
        }),
      }),
    },
  };
}
