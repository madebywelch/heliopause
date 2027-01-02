import { windowsAndLinux } from "../lib/platforms.mjs";
import { download } from "./guide";

export default function SiteLinks() {
  return (
    <nav aria-label="Site" className="site-links">
      <a className="flex items-center gap-2.5" href="/">
        <img src="/almanac/brand/Mark.svg" alt="" width="32" height="32" />
        <img
          className="max-sm:w-[140px]"
          src="/almanac/brand/Name.svg"
          alt="Heliopause"
          width="190"
          height="16"
        />
      </a>
      <div className="destinations">
        <a href="/almanac/getting-started/">Getting started</a>
        <a href="/almanac/">Almanac</a>
        <a href="/almanac/builds/">What’s new</a>
        {process.env.HELIOPAUSE_ACCOUNTS === "1" && (
          <a href="https://account.playheliopause.com/">Sign in</a>
        )}
        <a className="button" href={download} aria-label="Download for Windows">
          {windowsAndLinux ? "Windows download" : "Download"}
        </a>
      </div>
      <div className="flex">
        <a className="grid size-11 place-items-center" href="https://x.com/madebywelch">
          <span className="sr-only">Made by Welch on X</span>
          <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="currentColor">
            <path d="M18.901 1.153h3.68l-8.04 9.19L24 22.846h-7.406l-5.8-7.584-6.638 7.584H.474l8.6-9.83L0 1.154h7.594l5.243 6.932zM17.61 20.644h2.039L6.486 3.24H4.298z" />
          </svg>
        </a>
      </div>
    </nav>
  );
}
