"use client";
import { type ReactNode, useEffect, useState } from "react";
import type { index } from "../lib/entries";
import Ask from "./ask";
import { invite, Mark } from "./discord";
import Search from "./search";

type Guide = { build: string; index: typeof index };

export default function Navigation({ children }: { children: ReactNode }) {
  const [guide, setGuide] = useState<Guide | null>();
  useEffect(() => {
    const controller = new AbortController();
    fetch("/almanac/search.json", { cache: "no-cache", signal: controller.signal })
      .then(async (response) => {
        if (!response.ok) throw new Error(response.statusText);
        const data = await response.json();
        if (!Array.isArray(data.index)) throw new Error("Invalid search index");
        setGuide(data);
      })
      .catch(() => {
        if (!controller.signal.aborted) setGuide(null);
      });
    return () => controller.abort();
  }, []);
  return (
    <>
      <header className="wrap flex items-center justify-between gap-4">
        <a className="flex items-center gap-2.5 max-md:gap-1.5" href="/">
          <img className="max-md:w-5" src="/almanac/brand/Mark.svg" alt="" width="32" height="32" />
          <img
            className="max-md:w-[119px]"
            src="/almanac/brand/Name.svg"
            alt="Heliopause"
            width="190"
            height="16"
          />
        </a>
        <div className="flex items-center gap-5 max-md:gap-3">
          <Search index={guide?.index} failed={guide === null} />
          <a className="join" href={invite} aria-label="Join our Discord">
            <Mark size={20} />
            <span className="max-md:hidden">Join our Discord</span>
          </a>
        </div>
      </header>
      <Ask index={guide?.index ?? []} />
      <main className="wrap">{children}</main>
      <footer className="wrap flex flex-wrap gap-4 items-center justify-between">
        <a href="/almanac/">Heliopause Almanac</a>
        <a href="/almanac/builds/">Build history{guide && ` · ${guide.build}`}</a>
        <a href={invite}>Join our Discord</a>
        <a href="#top">Back to top ↑</a>
      </footer>
    </>
  );
}
