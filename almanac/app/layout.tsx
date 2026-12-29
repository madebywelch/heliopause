import "./style.css";
import type { ReactNode } from "react";
import { index } from "../lib/entries";
import Search from "./search";
export const metadata = {
  icons: { icon: "/mark.svg" },
  title: { default: "Heliopause Almanac", template: "%s · Heliopause Almanac" },
  description: "A field guide to the worlds and ships of Heliopause.",
};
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
