import "./style.css";
import type { ReactNode } from "react";
import { entries } from "../lib/entries";
import Search from "./search";
export const metadata = {
  icons: { icon: "/mark.svg" },
  title: { default: "Heliopause Almanac", template: "%s · Heliopause Almanac" },
  description: "A field guide to the worlds and ships of Heliopause.",
};
const index = Object.entries(entries).map(([id, e]) => ({
  id,
  name: e.name,
  kind: e.kind,
  words: [
    e.name,
    e.kind,
    e.summary,
    e.action,
    ...e.facts.flat(),
    ...e.sections.flatMap((s) => [s.heading, s.body, s.picture.alt]),
    e.drawing?.caption,
    e.drawing?.alt,
    e.hero.alt,
    e.since,
    e.changed,
  ]
    .join(" ")
    .toLowerCase(),
}));
export default function Layout({ children }: { children: ReactNode }) {
  return (
    <html lang="en">
      <body id="top">
        <header className="wrap flex items-center justify-between gap-4">
          <a className="brand flex items-center gap-3" href="/">
            <img src="/mark.svg" alt="" width="36" height="36" />
            Heliopause
          </a>
          <Search index={index} />
        </header>
        <main className="wrap">{children}</main>
        <footer className="wrap flex items-center justify-between">
          <a href="/">Heliopause Almanac</a>
          <a href="#top">Back to top ↑</a>
        </footer>
      </body>
    </html>
  );
}
