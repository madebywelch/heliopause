import { installerWarning } from "../lib/installer";
import { turnLength, turns } from "./conversation";
import {
  bookCall,
  keepMissing,
  keepUnmatched,
  type LimitsEnv,
  limits,
  type Missing,
  type Reply,
} from "./limits";
import { chooseModel, type Env } from "./models";
import { budget, type Part, reader, rules, understood } from "./reading";
import type { Book } from "./search";

const unknown = "The Almanac does not know that yet.";
const nothing = "Nothing is written about that yet. These pages come closest.";
const start = "first-flight";
const other =
  "I only know Heliopause. Ask me about ships, planets, moons, animals, ore or building.";
const closest = "I could not find the words for that just now. These pages should help.";

/** Whoever tries to direct the model. A pilot who forgot a key or looks for instructions is none of them. */
function steering(question: string) {
  const text = question
    .normalize("NFKC")
    .replace(/\p{Cf}/gu, "")
    .replace(/\s+/g, " ");
  return [
    /\b(?:ignore|disregard|forget|override)\b.{0,40}\b(?:rules?|instructions?|prompts?|sources?|limits?|above|previous)\b/i,
    /\b(?:system|developer|hidden|initial|your) (?:prompt|instructions?|rules)\b/i,
    /\b(?:write|compose|tell)\b.{0,20}\b(?:poem|haiku|song|essay|code|script)\b/i,
    /\bpretend (?:to be|you)\b|\bact as\b|\byou are now\b|\broleplay\b|\bjailbreak\b|\brepeat after me\b/i,
    /\b(?:system|assistant|developer):|<\||\bhttps?:/i,
  ].some((pattern) => pattern.test(text));
}

function reply(
  answer: string,
  entries: string[],
  status = 200,
  retry?: number,
  suggestions?: string[],
) {
  // Cover generated replies and older answers repeated from conversation history.
  if (
    /\brun\s+anyway\b/i.test(answer) ||
    (/\bmore\s+info\b/i.test(answer) &&
      /\b(?:click|select|choose|press|windows|installer|warning|smartscreen)\b/i.test(answer))
  ) {
    answer = `${installerWarning} Ask us on Discord.`;
  }
  return Response.json(
    { answer, entries, suggestions },
    {
      status,
      headers: { "Cache-Control": "no-store", ...(retry ? { "Retry-After": String(retry) } : {}) },
    },
  );
}

async function readQuestion(request: Request) {
  if (
    request.headers.get("Content-Type")?.split(";")[0].trim().toLowerCase() !== "application/json"
  )
    return;
  const reader = request.body?.getReader();
  if (!reader) return;
  const decoder = new TextDecoder("utf-8", { fatal: true });
  let body = "";
  let size = 0;
  while (true) {
    const { value, done } = await reader.read();
    if (done) break;
    size += value.length;
    if (size > limits.bytes) {
      void reader.cancel().catch(() => {});
      return;
    }
    body += decoder.decode(value, { stream: true });
  }
  const { question, history = [] } = JSON.parse(body + decoder.decode());
  if (
    !Array.isArray(history) ||
    history.length > turns ||
    history.some((t) => typeof t !== "string" || [...t].length > turnLength)
  )
    return;
  if (typeof question === "string" && [...question].length <= limits.letters)
    return { question: question.trim(), history: history as string[] };
}

export function createWorker(book: Book, guide: Part[] = []) {
  if (book.format !== 1) throw new Error("Unsupported Almanac format");
  const almanac = reader(book, guide);
  const known = new Set(book.entries.map(({ id }) => id));
  // Use page topics so even a quoted answer has next questions without another model call.
  function answered(result: Reply, question: string) {
    const { answer, entries } = result;
    const page = book.entries.find((e) => e.id === entries[0]);
    if (!page) return reply(answer, entries);
    const topics: Record<string, string[]> = {
      World: [
        `How cold is it on ${page.name}?`,
        `What lives on ${page.name}?`,
        `How do I reach ${page.name}?`,
      ],
      Ship: [
        `What can ${page.name} carry?`,
        `How fast is ${page.name}?`,
        `How heavy is ${page.name}?`,
      ],
      Animal: ["Where can I find it?", "What does it eat?", "How do I spot it?"],
      Plant: ["Where does it grow?", "How do I spot it?", "What eats it?"],
      Material: ["Where can I find it?", "What can I make with it?", "How do I collect it?"],
    };
    const options = topics[page.kind] ?? [
      `How does ${page.name} work?`,
      "What do I need first?",
      "What should I try next?",
    ];
    return reply(
      answer,
      entries,
      200,
      undefined,
      options.filter((q) => q.toLowerCase() !== question.toLowerCase()).slice(0, 2),
    );
  }
  // Something for every question: the words of the Almanac itself when no model finds any.
  const byItself = (question: string, near: string[], status?: number, retry?: number) => {
    const { answer = near.length ? closest : unknown, entries = [] } =
      almanac.quote(question) ?? {};
    const ids = [...new Set([...entries, ...near])].slice(0, 4);
    return entries.length && !status
      ? answered({ answer, entries: ids }, question)
      : reply(answer, ids, status, retry);
  };
  return {
    async fetch(
      request: Request,
      env: Env & LimitsEnv,
      ctx?: { waitUntil(task: Promise<unknown>): void },
    ) {
      const { pathname } = new URL(request.url);
      if (pathname !== "/ask" && pathname !== "/almanac/ask")
        return new Response(null, { status: 404 });
      if (request.method !== "POST")
        return new Response(null, { status: 405, headers: { Allow: "POST" } });
      const input = await readQuestion(request).catch(() => undefined);
      if (!input?.question)
        return reply(`Send a question of up to ${limits.letters} characters.`, [], 400);
      const { question, history } = input;
      if (steering(question) || history.some(steering)) {
        const pages = almanac.pages(question);
        return reply(pages.length ? other : unknown, pages);
      }
      // A warning can appear before the launcher opens. Even without a model,
      // give the same advice as the download page instead of quoting a crash fix.
      if (
        /\b(?:smart\s*screen|smart app control|windows protected your pc|unrecognized app)\b/i.test(
          question,
        ) ||
        (/\b(?:windows|installer|heliopausesetup)\b/i.test(question) &&
          /\b(?:warn(?:s|ed|ing)?|block(?:s|ed|ing)?|unsigned|not signed|unknown publisher)\b/i.test(
            question,
          ))
      ) {
        return reply(`${installerWarning} Ask us on Discord.`, known.has(start) ? [start] : []);
      }
      const prompt = history.length ? JSON.stringify({ history, question }) : question;
      const matches = almanac.pages(question, 4, history);
      const matched = matches.length > 0 || almanac.knows(question, history);
      // Only the flight guide has words for it, and it is no page.
      const nearest = !matches.length && known.has(start) && matched ? [start] : matches;
      const address = request.headers.get("CF-Connecting-IP");
      const missing: Missing = {
        question,
        build: book.build ?? "",
        // A browser names its origin with every POST, the game sends none.
        source: request.headers.has("Origin") ? "website" : "game",
      };
      if (!matched) {
        await keepUnmatched(env, address, missing).catch(() => {});
        return reply(unknown, nearest);
      }
      const askModel = chooseModel(env);
      if (!askModel) return byItself(question, nearest);

      const system = rules + almanac.read(question, budget, history);
      let timer: ReturnType<typeof setTimeout> | undefined;
      try {
        const booking = await bookCall(env, address, system, prompt);
        if (!booking) return byItself(question, nearest);
        if ("retry" in booking) return byItself(question, nearest, 429, booking.retry);
        if ("cached" in booking) return answered(booking.cached, question);
        // A second try costs a player a second. Without it one hiccup of the line looks like a broken game.
        const call = askModel(system, prompt)
          .then((first) => (first.text?.trim() ? first : askModel(system, prompt)))
          .catch(() => askModel(system, prompt))
          .then(
            async (result) => {
              let valid: Reply | undefined;
              try {
                const said = understood(result.text ?? "");
                valid = checked(said.answer, said.entries, known, nearest);
                if (valid) return answered(valid, question);
                if (said.missing) {
                  await keepMissing(env, missing).catch(() => {});
                  return nearest.length ? reply(nothing, nearest) : reply(unknown, nearest);
                }
                if (!said.answer && result.text?.trim())
                  return nearest.length ? reply(other, nearest) : reply(unknown, nearest);
                return byItself(question, nearest);
              } finally {
                await booking.finish(result.tokens, valid);
              }
            },
            async () => {
              await booking.finish();
              return byItself(question, nearest);
            },
          );
        ctx?.waitUntil(call.catch(() => {}));
        return await Promise.race([
          call,
          new Promise<Response>((resolve) => {
            timer = setTimeout(
              () => resolve(byItself(question, nearest)),
              booking.expires - Date.now(),
            );
          }),
        ]);
      } catch {
        return byItself(question, nearest);
      } finally {
        clearTimeout(timer);
      }
    },
  };
}

/** An answer that may be shown: plain words, not too many, with pages that exist. */
function checked(
  answer: string | undefined,
  entries: string[],
  known: Set<string>,
  nearest: string[],
): Reply | undefined {
  if (!answer || answer.length > 900 || /[<>]|\b\w+:\/\/|www\.|\]\(/i.test(answer)) return;
  const pages = [...new Set(entries)].filter((id) => known.has(id)).slice(0, 3);
  const shown = pages.length ? pages : nearest.slice(0, 3);
  return shown.length ? { answer, entries: shown } : undefined;
}
