import "./style.css";
import type { ReactNode } from "react";

import { builds } from "../lib/builds";
import { invite } from "./discord";
import SiteLinks from "./site-links";

export const metadata = {
  metadataBase: new URL("https://playheliopause.com"),
  manifest: "/manifest.webmanifest",
  icons: {
    icon: [
      { url: "/favicon.ico", sizes: "16x16 32x32 48x48", type: "image/x-icon" },
      { url: "/favicon.svg", sizes: "any", type: "image/svg+xml" },
    ],
    apple: { url: "/almanac/brand/180.png", sizes: "180x180" },
  },
  title: "Heliopause",
  description: "Heliopause is a first-person space exploration game.",
};
export default function Layout({ children }: { children: ReactNode }) {
  return (
    <html lang="en">
      <body id="top" className="flex min-h-svh flex-col">
        <header className="wrap border-b border-(--rule)">
          <SiteLinks />
        </header>
        {children}
        <footer className="wrap mt-auto border-t border-(--rule)">
          <SiteLinks />
          <div className="flex flex-wrap justify-between gap-2 py-4">
            <a href={`/almanac/builds/${builds[0].number}/`}>Build {builds[0].number}</a>
            <a href="/almanac/launch-help/">Trouble launching?</a>
            <a href="https://github.com/madebywelch/heliopause">Source on GitHub</a>
            <a href={invite}>Join our Discord</a>
            <a href="#top">Back to top ↑</a>
          </div>
        </footer>
      </body>
    </html>
  );
}
