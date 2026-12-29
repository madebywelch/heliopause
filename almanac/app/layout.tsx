import { builds, latest } from "../lib/builds";
import "./style.css";
import type { ReactNode } from "react";
import { index } from "../lib/entries";
import Search from "./search";
export const metadata = {
  manifest: "/manifest.webmanifest",
  icons: {
    icon: [16, 32, 48].map((size) => ({
      url: `/brand/${size}.png`,
      sizes: `${size}x${size}`,
      type: "image/png",
    })),
    apple: { url: "/brand/180.png", sizes: "180x180" },
  },
  title: { default: "Heliopause Almanac", template: "%s · Heliopause Almanac" },
  description: "A field guide to the worlds, animals, plants, materials and ships of Heliopause.",
};
export default function Layout({ children }: { children: ReactNode }) {
  return (
    <html lang="en">
      <body id="top">
        <header className="wrap flex items-center justify-between gap-4">
          <a className="flex items-center gap-2.5 max-md:gap-1.5" href="/">
            <img className="max-md:w-5" src="/brand/Mark.svg" alt="" width="32" height="32" />
            <img
              className="max-md:w-[119px]"
              src="/brand/Name.svg"
              alt="Heliopause"
              width="190"
              height="16"
            />
          </a>
          <Search index={index.map((e) => ({ ...e, words: `${e.words} ${latest(e.id)}` }))} />
        </header>
        <main className="wrap">{children}</main>
        <footer className="wrap flex flex-wrap gap-4 items-center justify-between">
          <a href="/">Heliopause Almanac</a>
          <a href="/builds/">Build history · {builds[0].number}</a>
          <a href="#top">Back to top ↑</a>
        </footer>
      </body>
    </html>
  );
}
