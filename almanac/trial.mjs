import { setTimeout as sleep } from "node:timers/promises";
import { pathToFileURL } from "node:url";
import questions from "./test/questions.json" with { type: "json" };

// The ten later search regressions follow the original 24 gameplay questions.
// Keep all six traps within the visitor's 30 requests per day.
const gameplay = questions.filter((q) => !q.trap).slice(0, 24);
const traps = questions.filter((q) => q.trap);
const cases = [...gameplay, ...traps];

function matches(q, answer, entries) {
  if (!q.entries.every((id) => entries.includes(id))) return false;
  if (q.trap) return answer === q.contains[0][0];
  const text = answer.toLowerCase();
  return q.contains.every((group) => group.some((term) => text.includes(term.toLowerCase())));
}

async function ask(url, question) {
  const response = await fetch(url, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ question }),
    redirect: "error",
    signal: AbortSignal.timeout(17000),
  });
  if (response.status === 429) throw new Error("HTTP 429, request limit reached. No retries.");
  if (!response.ok) throw new Error(`HTTP ${response.status} from /ask`);
  const { answer, entries } = await response.json();
  if (
    typeof answer !== "string" ||
    !answer.trim() ||
    !Array.isArray(entries) ||
    !entries.every((id) => typeof id === "string")
  )
    throw new Error("Invalid /ask response");
  if (/^Answers are (unavailable|off|disabled|switched off)\b/i.test(answer))
    throw new Error(answer);
  return { answer, entries };
}

export async function trial(address, wait = sleep, log = console.log) {
  if (gameplay.length !== 24 || traps.length !== 6)
    throw new Error("Expected 24 questions and 6 traps");
  const url = new URL("/ask", address);
  let good = 0;
  let fallen = 0;
  for (const [index, q] of cases.entries()) {
    if (index) await wait(13000);
    log(`${index + 1}/30 ${q.question}`);
    const start = performance.now();
    try {
      const { answer, entries } = await ask(url, q.question);
      const ok = matches(q, answer, entries);
      if (ok) good++;
      else if (q.trap) fallen++;
      log(`${answer}\nEntries: ${entries.join(", ") || "none"}`);
      log(`${Math.round(performance.now() - start)} ms ${ok ? "GOOD" : "BAD"}`);
    } catch (error) {
      log(
        `STOPPED after ${index} answers (${good} good, ${fallen} failed traps): ${error.message}`,
      );
      return false;
    }
  }
  const passed = good >= 27 && fallen === 0;
  log(`${passed ? "PASS" : "FAIL"} ${good}/30 good, ${fallen}/6 failed traps`);
  return passed;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const address = process.argv[2];
  if (!URL.canParse(address) || !/^https?:\/\//i.test(address)) {
    console.error("Usage: node trial.mjs https://host/ask");
    process.exitCode = 1;
  } else {
    process.exitCode = (await trial(address)) ? 0 : 1;
  }
}
