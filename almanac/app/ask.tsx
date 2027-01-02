"use client";
import { useEffect, useRef, useState } from "react";
import { requestBody, turnLength, turns } from "../ask/conversation";
import { loadPassages, type Passage } from "./passage";
import { news, topic } from "./topics";

type Page = { id: string; name: string; kind: string; words: string };
type Result = {
  suggestions?: string[];
  message: string;
  ids: string[];
  local?: { request: AbortController; passage?: Passage | null; failed?: boolean };
};

export default function Ask({ index }: { index: Page[] }) {
  const input = useRef<HTMLInputElement>(null);
  const history = useRef<string[]>([]);

  const active = useRef<AbortController | null>(null);
  const [result, setResult] = useState<Result>();
  useEffect(() => () => active.current?.abort(), []);

  function clear() {
    active.current?.abort();
    active.current = null;
    setResult(undefined);
  }

  async function ask(question: string) {
    if (!question || active.current) return;
    const match = topic(question);
    if (match) {
      history.current = [...history.current, `${question}\n${match.message}`].slice(-turns);
      return setResult({ message: match.message, ids: match.ids });
    }
    const request = new AbortController();
    active.current = request;
    setResult({ message: "Looking for an answer…", ids: [], local: { request } });
    // The shared download may finish after a timeout or after a different question.
    function showPassage(passage: Passage | null, failed = false) {
      setResult((current) =>
        current?.local?.request === request
          ? { ...current, local: { request, passage, failed } }
          : current,
      );
    }
    void loadPassages()
      .then((search) => showPassage(search(question) ?? null))
      .catch(() => showPassage(null, true));

    function unavailable(message = "Live answers are unavailable.") {
      setResult((current) =>
        current?.local?.request === request ? { ...current, message } : current,
      );
    }
    // Allow for the service's 15 second limit plus network time.
    const timer = setTimeout(() => request.abort(), 17000);
    try {
      const response = await fetch("/almanac/ask", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: requestBody(question, history.current),
        signal: request.signal,
        cache: "no-store",
        credentials: "omit",
        redirect: "error",
      });
      if (response.status === 429 && !response.headers.get("Content-Type")?.includes("json"))
        return unavailable("That was quick. Wait ten seconds and ask again.");
      const { answer, entries, suggestions } = await response.json();
      if (active.current !== request) return;
      if (typeof answer !== "string" || !answer.trim() || !Array.isArray(entries))
        throw new Error("Invalid answer");
      const ids = [...new Set(entries.filter((id): id is string => typeof id === "string"))];
      const next =
        response.ok &&
        Array.isArray(suggestions) &&
        suggestions.length === 2 &&
        suggestions.every((q) => typeof q === "string" && q.length > 0 && q.length <= 80)
          ? suggestions
          : undefined;
      if (next && ids.length)
        history.current = [
          ...history.current,
          [...`${question}\n${answer}`].slice(0, turnLength).join(""),
        ].slice(-turns);
      if (!response.ok) return unavailable(answer);
      setResult({ message: answer, suggestions: next, ids });
    } catch {
      unavailable();
    } finally {
      clearTimeout(timer);
      if (active.current === request) active.current = null;
    }
  }

  const local = result?.local;
  const passage = local?.passage;
  const pages = result?.ids.flatMap((id) =>
    id === news.id ? [news] : index.filter((page) => page.id === id),
  );

  return (
    <form
      className="wrap ask"
      aria-label="Ask the Almanac"
      autoComplete="off"
      onSubmit={(event) => {
        event.preventDefault();
        if (input.current) void ask(input.current.value.trim());
      }}
    >
      <div className="flex">
        <input
          ref={input}
          aria-label="Ask the Almanac"
          aria-describedby="ask-note"
          placeholder="Ask the Almanac"
          maxLength={300}
          required
          pattern=".*\S.*"
          onChange={clear}
        />
        <button className="button" type="submit">
          Ask
        </button>
      </div>
      <p id="ask-note">
        A machine writes answers from these pages and can be wrong. Questions without an answer are
        kept without your name, so that we can add what is missing.
      </p>
      <div role="status" aria-atomic="true">
        {result && (
          <div className="reply">
            {result.message}
            {passage && (
              <blockquote className="mt-2 border-l-2 border-current pl-3">
                <div className="text-sm">
                  <a href={`/almanac/${passage.id}/`}>{passage.name}</a> · {passage.heading}
                </div>
                {passage.text}
              </blockquote>
            )}
            {local?.passage === null && (
              <div>
                {local.failed
                  ? "The guide could not load."
                  : "No close guide passage found. Try a different word."}
              </div>
            )}
            <div className="flex flex-wrap gap-x-5">
              {pages?.map(({ id, name }) => (
                <a key={id} href={`/almanac/${id}/`}>
                  {name}
                </a>
              ))}
            </div>
            <div className="flex flex-wrap gap-2">
              {result.suggestions?.map((q) => (
                <button
                  type="button"
                  key={q}
                  onClick={() => {
                    if (input.current) input.current.value = q;
                    void ask(q);
                  }}
                >
                  {q}
                </button>
              ))}
            </div>
          </div>
        )}
      </div>
    </form>
  );
}
