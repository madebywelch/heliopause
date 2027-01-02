import type { Entry } from "../lib/catalog";
import { download } from "./guide";
import GuidePicture from "./guide-picture";

const path = "/almanac/getting-started/";

export function FirstHour({ guide }: { guide: Entry }) {
  return (
    <section className="first-hour grid sm:grid-cols-2 lg:grid-cols-4 gap-x-5 gap-y-3 mb-9">
      <div className="self-center">
        <p className="label">Your first hour</p>
        <h1>
          <a href={path}>{guide.name}</a>
        </h1>
        <a className="text-(--gold)" href={path}>
          Read the whole guide →
        </a>
      </div>
      {guide.sections.map(({ heading, picture }, i) => (
        <a
          key={heading}
          href={`${path}#step-${i + 1}`}
          className="group flex items-center sm:block"
        >
          <img
            src={`/almanac${picture.src}`}
            alt={picture.alt}
            width="1440"
            height="810"
            className="w-[34%] sm:w-full"
          />
          <span className="flex items-baseline gap-2 py-2 pl-3 sm:pl-0 font-semibold group-hover:text-(--gold)">
            <span className="label">{String(i + 1).padStart(2, "0")}</span>
            {heading}
          </span>
        </a>
      ))}
    </section>
  );
}

export function Walkthrough({ guide }: { guide: Entry }) {
  return (
    <div className="first-hour mb-9">
      <a className="label" href="/almanac/">
        ← Almanac
      </a>
      <h1>{guide.name}</h1>
      <p>
        {guide.summary} {guide.action}
      </p>
      <p className="text-sm mt-2">
        Default controls for keyboard and mouse or a PlayStation controller.
      </p>
      {guide.sections.map(({ heading, picture, body }, i) => (
        <section
          key={heading}
          id={`step-${i + 1}`}
          className="border-t border-(--rule) mt-7 pt-6 grid md:grid-cols-2 items-start gap-5 md:gap-10 scroll-mt-3"
        >
          <GuidePicture picture={picture} />
          <div className="details">
            <span className="label">
              Step {i + 1} of {guide.sections.length}
            </span>
            <h2>{heading}</h2>
            {body.split("\n").map((line) => (
              <p key={line} className="mb-3 text-base">
                {line}
              </p>
            ))}
            {i === 0 && (
              <div className="flex flex-wrap gap-x-5">
                <a href={download}>Download for Windows ↗</a>
                <a href="/almanac/launch-help/">Trouble launching?</a>
              </div>
            )}
            {heading === "Find graphite" && <a href="/almanac/ores/">Read the ore scanner ↗</a>}
            {heading === "Copper by air" && (
              <a href="/almanac/freight/">Ore boxes and Swift’s slings ↗</a>
            )}
            {heading === "Oil at home" && (
              <a href="/almanac/liquids/#print-an-oil-pump-aboard-swift">Print an oil pump ↗</a>
            )}
          </div>
        </section>
      ))}
    </div>
  );
}
