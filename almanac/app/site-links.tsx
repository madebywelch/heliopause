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
          Download
        </a>
      </div>
      <div className="flex">
        <a className="grid size-11 place-items-center" href="https://x.com/madebywelch">
          <span className="sr-only">Made by Welch on X</span>
          <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="currentColor">
            <path d="M18.901 1.153h3.68l-8.04 9.19L24 22.846h-7.406l-5.8-7.584-6.638 7.584H.474l8.6-9.83L0 1.154h7.594l5.243 6.932zM17.61 20.644h2.039L6.486 3.24H4.298z" />
          </svg>
        </a>
        <a
          className="grid size-11 place-items-center"
          href="https://github.com/madebywelch/heliopause"
        >
          <span className="sr-only">Heliopause on GitHub</span>
          <svg aria-hidden="true" width="21" height="21" viewBox="0 0 16 16" fill="currentColor">
            <path d="M8 0C3.58 0 0 3.58 0 8c0 3.54 2.29 6.53 5.47 7.59.4.07.55-.17.55-.38 0-.19-.01-.82-.01-1.49-2.01.37-2.53-.49-2.69-.94-.09-.23-.48-.94-.82-1.13-.28-.15-.68-.52-.01-.53.63-.01 1.08.58 1.23.82.72 1.21 1.87.87 2.33.66.07-.52.28-.87.51-1.07-1.78-.2-3.64-.89-3.64-3.95 0-.87.31-1.59.82-2.15-.08-.2-.36-1.02.08-2.12 0 0 .67-.21 2.2.82A7.65 7.65 0 0 1 8 3.86c.68 0 1.36.09 2 .27 1.53-1.04 2.2-.82 2.2-.82.44 1.1.16 1.92.08 2.12.51.56.82 1.27.82 2.15 0 3.07-1.87 3.75-3.65 3.95.29.25.54.73.54 1.48 0 1.07-.01 1.93-.01 2.2 0 .21.15.46.55.38A8.013 8.013 0 0 0 16 8c0-4.42-3.58-8-8-8Z" />
          </svg>
        </a>
      </div>
    </nav>
  );
}
