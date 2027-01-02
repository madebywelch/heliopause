"use client";
import { type ReactNode, useEffect, useState } from "react";
import type { index } from "../lib/entries";
import Ask from "./ask";
import { invite, Mark } from "./discord";
import Search, { type Destination } from "./search";

type Guide = { index: typeof index; destinations?: Destination[] };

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
      <div className="wrap guide-tools flex items-center justify-between gap-3 py-4">
        <Search destinations={guide?.destinations} index={guide?.index} failed={guide === null} />
        <a className="join" href={invite} aria-label="Join our Discord">
          <Mark size={20} />
          <span className="max-md:hidden">Join our Discord</span>
        </a>
      </div>
      <Ask index={guide?.index ?? []} />
      <main className="wrap">{children}</main>
    </>
  );
}
