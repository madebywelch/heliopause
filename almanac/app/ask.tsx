"use client";
import { useEffect, useRef, useState } from "react";
import { requestBody, turnLength, turns } from "../ask/conversation";
import { searchBook } from "../ask/search";
import { news, topic } from "./topics";

type Page = { id: string; name: string; kind: string; words: string };
type Result = { suggestions?: string[]; message: string; pages: Pick<Page, "id" | "name">[] };

function localSearch(index: Page[]) {
  // Reuse the search index, with one searchable section per entry.
  return searchBook({
    format: 1,
    entries: index.map(({ id, name, kind, words }) => ({
      id,
      name,
      kind,
      summary: words,
      facts: [],
      sections: [],
    })),
  });
}

export default function Ask({ index }: { index: Page[] }) {
  const input = useRef<HTMLInputElement>(null);
  const history = useRef<string[]>([]);
  const search = useRef<ReturnType<typeof localSearch> | null>(null);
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
      const pages = match.ids.flatMap((id) =>
        id === news.id ? [news] : index.filter((page) => page.id === id),
      );
      history.current = [...history.current, `${question}\n${match.message}`].slice(-turns);
      return setResult({ message: match.message, pages });
    }
    const request = new AbortController();
    active.current = request;
    if (index.length) search.current ??= localSearch(index);
    const pages = search.current?.(question) ?? [];
    setResult({ message: "Looking for an answer…", pages });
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
        return setResult({ message: "That was quick. Wait ten seconds and ask again.", pages });
      const { answer, entries, suggestions } = await response.json();
      if (active.current !== request) return;
      if (typeof answer !== "string" || !answer.trim() || !Array.isArray(entries))
        throw new Error("Invalid answer");
      const sources = [...new Set(entries)].flatMap((id) => index.filter((page) => page.id === id));
      const next =
        response.ok &&
        Array.isArray(suggestions) &&
        suggestions.length === 2 &&
        suggestions.every((q) => typeof q === "string" && q.length > 0 && q.length <= 80)
          ? suggestions
          : undefined;
      if (next && sources.length)
        history.current = [
          ...history.current,
          [...`${question}\n${answer}`].slice(0, turnLength).join(""),
        ].slice(-turns);
      setResult({ message: answer, suggestions: next, pages: sources.length ? sources : pages });
    } catch {
      if (active.current === request)
        setResult({
          message: pages.length
            ? "Answers are unavailable right now. Try these entries."
            : "Answers are unavailable and no entries matched. Try a different word.",
          pages,
        });
    } finally {
      clearTimeout(timer);
      if (active.current === request) active.current = null;
    }
  }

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
            <div className="flex flex-wrap gap-x-5">
              {result.pages.map(({ id, name }) => (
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
