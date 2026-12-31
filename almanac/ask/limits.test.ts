import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { limits } from "./limits";
import { headers, standin } from "./standin.test-helper";
import { createWorker } from "./worker";

const worker = createWorker({
  format: 1,
  entries: [
    { id: "dray", name: "Dray", kind: "Ship", summary: "Hauls cargo.", facts: [], sections: [] },
  ],
});
const text = JSON.stringify({ answer: "Hauls cargo.", entries: ["dray"] });
const result = {
  candidates: [{ content: { parts: [{ text }] } }],
  usageMetadata: { promptTokenCount: 1000, totalTokenCount: 1110 },
};
const run = vi.fn(async (): Promise<unknown> => result);
let env: ReturnType<typeof standin> & { AI_MODEL?: string };
beforeEach(() => {
  vi.useFakeTimers({ now: Date.parse("2026-12-31T12:00:00Z") });
  run.mockReset().mockResolvedValue(result);
  env = standin(run);
});
afterEach(() => {
  env.sql.close();
  vi.useRealTimers();
});
const day = () => env.sql.prepare("SELECT * FROM ask_day ORDER BY day DESC LIMIT 1").get();
function ask(
  i: number,
  ip = "192.0.2.1",
  body = JSON.stringify({ question: `Dray ${i}` }),
  type = "application/json",
) {
  return worker.fetch(
    new Request("https://example.org/ask", {
      method: "POST",
      headers: { ...headers, "CF-Connecting-IP": ip, "Content-Type": type },
      body,
    }),
    env,
  );
}
async function blocked(response: Response, seconds: number) {
  expect(response.status).toBe(429);
  expect(response.headers.get("Retry-After")).toBe(String(seconds));
  expect((await response.json()).entries).toEqual(["dray"]);
}

it("bounds JSON before any binding", async () => {
  const body = JSON.stringify({ question: "Dray" });
  expect((await ask(0, undefined, body, "text/plain")).status).toBe(400);
  expect((await ask(0, undefined, body.padEnd(2049))).status).toBe(400);
  expect(env.ASK_VISITOR.limit).not.toHaveBeenCalled();
  expect((await ask(0, undefined, body.padEnd(2048))).status).toBe(200);
  expect(run).toHaveBeenCalledOnce();
});

it("fails closed on D1 failure, absent identity or missing secret", async () => {
  env.ASK_SECRET = "";
  expect((await (await ask(0)).json()).entries).toEqual(["dray"]);
  env.ASK_SECRET = "secret";
  await ask(1, "");
  env.sql.exec("DROP TABLE ask_day");
  expect((await (await ask(2)).json()).entries).toEqual(["dray"]);
  expect(run).not.toHaveBeenCalled();
});

it("groups IPv6 /64 for a minute and a day, resets at UTC midnight", async () => {
  const ip = "2001:db8::1";
  for (let i = 0; i < limits.visitor; i++) {
    if (i && i % 10 === 0) {
      await blocked(await ask(i, "2001:0db8:0:0:1::2"), 60);
      vi.advanceTimersByTime(60000);
    }
    expect((await ask(i, ip)).status).toBe(200);
  }
  vi.advanceTimersByTime(60000);
  await blocked(await ask(61, "2001:db8::ffff"), 43200 - 360);
  expect(run).toHaveBeenCalledTimes(60);
  expect(day()?.visitors).not.toContain("2001:");
  const key = env.ASK_VISITOR.limit.mock.calls[0][0].key;
  vi.setSystemTime(new Date("2027-01-01T00:00:00Z"));
  expect((await ask(0, ip)).status).toBe(200);
  expect(env.ASK_VISITOR.limit.mock.calls.at(-1)?.[0].key).not.toBe(key);
  expect(run).toHaveBeenCalledTimes(61);
  expect(day()?.calls).toBe(1);
});

it("shares a day's validated answer without another booking", async () => {
  const first = await (await ask(0)).text();
  expect(await (await ask(0, "192.0.2.2")).text()).toBe(first);
  expect(run).toHaveBeenCalledOnce();
  expect(day()).toMatchObject({ calls: 1, nanos: 575000 });
  expect(JSON.stringify(day())).not.toContain("192.0.2");
});

it("holds one lease per visitor and repeated question, corrects late usage", async () => {
  const late = Promise.withResolvers<unknown>();
  run.mockReturnValueOnce(late.promise);
  const pending = ask(0);
  await vi.waitFor(() => expect(run).toHaveBeenCalledOnce());
  await blocked(await ask(1), 15);
  await blocked(await ask(0, "192.0.2.2"), 15);
  await vi.advanceTimersByTimeAsync(15000);
  expect((await (await pending).json()).entries).toEqual(["dray"]);
  expect(day()?.nanos).toBeGreaterThan(1000000);
  late.resolve(result);
  await vi.waitFor(() => expect(day()?.nanos).toBe(575000));
});

it("keeps failed and unreported bookings in full", async () => {
  // Each question is tried twice.
  for (let i = 0; i < 2; i++) run.mockRejectedValueOnce(new Error());
  for (let i = 0; i < 2; i++) run.mockResolvedValueOnce({});
  await ask(1);
  const held = Number(day()?.nanos);
  expect(held).toBeGreaterThan(1000000);
  await ask(2);
  expect(day()?.nanos).toBe(2 * held);
});

it("checks daily spend and the whole month even on a new day", async () => {
  await ask(0);
  env.sql.exec(`UPDATE ask_day SET nanos=${limits.day - 1}`);
  await blocked(await ask(1), 43200);
  env.sql.exec("DELETE FROM ask_day");
  const seed = env.sql.prepare("INSERT INTO ask_day VALUES(?,300,?,0,'{}','{}')");
  for (let d = 1; d <= 30; d++) seed.run(`2026-12-${String(d).padStart(2, "0")}`, 330_000_000);
  await ask(2);
  env.sql.exec("UPDATE ask_day SET nanos=99999999 WHERE day='2026-12-31'");
  await blocked(await ask(3), 43200);
  expect(run).toHaveBeenCalledTimes(2);
  vi.setSystemTime(new Date("2027-01-01T00:00:00Z"));
  await ask(3);
  expect(run).toHaveBeenCalledTimes(3);
});

it("charges the free model in neurons and stops before the cap", async () => {
  env.AI_MODEL = "@cf/openai/gpt-oss-20b";
  run.mockResolvedValue({ response: text, usage: { prompt_tokens: 1000, total_tokens: 1110 } });
  await ask(0);
  expect(day()).toMatchObject({ nanos: 0, microneurons: 21182030 });
  env.sql.exec(`UPDATE ask_day SET microneurons=${limits.neurons - 1}`);
  await blocked(await ask(1), 43200);
  expect(run).toHaveBeenCalledOnce();
});

const burst = (length = 1000) =>
  Promise.all(Array.from({ length }, (_, i) => ask(i, `10.0.${Math.floor(i / 256)}.${i % 256}`)));
it("admits 60 of 1000 simultaneous questions at one location", async () => {
  const responses = await burst();
  expect(responses.filter((r) => r.status === 429)).toHaveLength(940);
  expect(run).toHaveBeenCalledTimes(60);
});

it("holds the daily count across locations even when burst limits let everything through", async () => {
  env.ASK_ALL.limit.mockResolvedValue({ success: true });
  const responses = await burst(limits.calls + 50);
  expect(responses.filter((r) => r.status === 429)).toHaveLength(50);
  expect(run).toHaveBeenCalledTimes(limits.calls);
  expect(day()?.calls).toBe(limits.calls);
}, 30_000); // Every request reaches SQLite, even on a busy build machine.

it("reserves the last affordable call before competing calls start", async () => {
  // Without usage metadata the full reservation stays booked. Dray 0 and Dray 1 cost the same.
  run.mockResolvedValueOnce({ candidates: result.candidates });
  await ask(0);
  const reservation = Number(day()?.nanos);
  expect(reservation).toBeGreaterThan(0);
  env.sql.exec(`UPDATE ask_day SET nanos=${limits.day - reservation}`);
  const started = Promise.withResolvers<void>();
  const answer = Promise.withResolvers<unknown>();
  run.mockImplementationOnce(() => {
    started.resolve();
    return answer.promise;
  });
  const pending = ask(1);
  const early = await Promise.race([started.promise, pending]);
  expect(early?.status, "Ask returned before starting the model").toBeUndefined();
  expect(day()?.nanos).toBe(limits.day);
  await blocked(await ask(2, "192.0.2.2"), 43200);
  answer.resolve(result);
  expect((await pending).status).toBe(200);
  await blocked(await ask(3, "192.0.2.3"), 43200);
  expect(run).toHaveBeenCalledTimes(2);
  expect(day()?.nanos).toBeLessThanOrEqual(limits.day);
});

it("keeps a visitor busy across midnight and charges the original day", async () => {
  vi.setSystemTime(new Date("2026-12-31T23:59:58Z"));
  const late = Promise.withResolvers<unknown>();
  run.mockReturnValueOnce(late.promise);
  const pending = ask(0);
  await vi.waitFor(() => expect(run).toHaveBeenCalledOnce());
  vi.advanceTimersByTime(2000);
  await blocked(await ask(1), 15);
  late.resolve(result);
  await pending;
  expect(day()).toMatchObject({ day: "2026-12-31", nanos: 575000 });
  await ask(0);
  expect(day()).toMatchObject({ day: "2027-01-01", calls: 1 });
  expect(run).toHaveBeenCalledTimes(2);
});
