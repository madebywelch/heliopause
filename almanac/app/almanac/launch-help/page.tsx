import { startupHelp } from "../../../content/guide/first-flight";
import { invite } from "../../discord";
import { requirements } from "../../guide";

import RevealHelp from "./reveal-help";
import { helpId, symptoms } from "./symptoms";

export const metadata = {
  title: "Launch help",
  description:
    "Match a Windows launcher message to the next step or get help before the game opens.",
  alternates: { canonical: "/almanac/launch-help/" },
};

export default function LaunchHelp() {
  return (
    <article className="mx-auto max-w-3xl py-8 md:py-14 [&_a]:text-(--gold) [&_a]:underline [&_a]:underline-offset-4">
      <RevealHelp />
      <h1 className="text-5xl md:text-7xl">Heliopause won’t start</h1>
      <p className="mt-5 mb-8">
        {requirements} <a href="/almanac/getting-started/#step-1">Installation steps</a>
      </p>
      <div className="divide-y divide-(--rule) border-y border-(--rule)">
        {symptoms.map(({ title, messages, advice }) => (
          <details key={title} id={helpId(title)} className="scroll-mt-4">
            <summary className="cursor-pointer py-4 font-semibold marker:text-(--gold) hover:text-(--gold)">
              {title}
            </summary>
            <div className="pb-6">
              {advice}
              {messages && (
                <dl className="grid gap-5">
                  {messages.map(([message, action]) => (
                    <div
                      key={message}
                      id={helpId(message)}
                      className="scroll-mt-4 target:text-(--gold)"
                    >
                      <dt>“{message}”</dt>
                      <dd className="mt-1 text-(--rain)">{action}</dd>
                    </div>
                  ))}
                </dl>
              )}
            </div>
          </details>
        ))}
        {startupHelp.map(({ heading, body, picture }) => (
          <details key={heading} id={helpId(heading)} className="scroll-mt-4">
            <summary className="cursor-pointer py-4 font-semibold marker:text-(--gold) hover:text-(--gold)">
              {heading}
            </summary>
            <p>{body}</p>
            <img
              className="my-5"
              src={`/almanac${picture.src}`}
              alt={picture.alt}
              width="1440"
              height="810"
            />
          </details>
        ))}
      </div>
      <section className="mt-10">
        <h2>Still stuck?</h2>
        <p>
          Even if the launcher won’t open, you can <a href={invite}>ask for help on Discord</a>.
          Tell us your Windows version, the last button you pressed and any message you saw.
        </p>
        <p className="mt-4">
          In the launcher, <b>Something is wrong</b>, <b>Make a report</b> and{" "}
          <b>Report a problem</b> save a ZIP on your desktop. Nothing is sent automatically. Keep
          the report private and ask where to send it.
        </p>
      </section>
    </article>
  );
}
