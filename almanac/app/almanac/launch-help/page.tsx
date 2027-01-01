import { startupHelp } from "../../../content/guide/first-flight";
import { invite } from "../../discord";
import { requirements } from "../../guide";

export const metadata = {
  title: "Launch help",
  description:
    "Match a Windows launcher message to the next step or get help before the game opens.",
  alternates: { canonical: "/almanac/launch-help/" },
};

// Tools/Updater/src/trouble.rs (sentence, help), view.rs (visible actions),
// engine.rs (act, report), report.rs (make). Keep the launcher’s wording for matching.
const symptoms = [
  {
    title: "Windows blocks the installer",
    advice: (
      <p>
        Leave protection on and <a href={invite}>ask for help on Discord</a>.
      </p>
    ),
  },
  {
    title: "The download won’t start or stops",
    messages: [
      [
        "There is no internet connection right now.",
        "Reconnect to the internet. If the download doesn’t resume, choose Try again when available.",
      ],
      [
        "This network does not let the launcher through. It may want you to log in first.",
        "Choose Open a web page. Sign in to the network, then choose Try again.",
      ],
      [
        "The date or time of this computer is wrong, so no safe connection is possible.",
        "Choose Set the clock. Correct the date and time, then choose Try again.",
      ],
      [
        "There is not enough room on the disk.",
        "Choose Make room. Free the extra space shown in the launcher, then choose Try again.",
      ],
    ],
  },
  {
    title: "The launcher says files are damaged or blocked",
    messages: [
      [
        "Some files of the game are damaged.",
        "Choose Repair. Wait for the launcher to check the files, then choose Play when it appears.",
      ],
      [
        "The virus scanner of this computer blocked the game.",
        "Keep your protection on. Choose Repair. If the scanner blocks the game again, stop and ask for help below.",
      ],
      [
        "The update does not carry our signature, so it was not used.",
        "Leave the update alone. Choose Try again later. If the message returns, ask for help below.",
      ],
    ],
  },
  {
    title: "I pressed Play but can’t see the game",
    messages: [
      ["Heliopause is already open.", "Choose Show the game to bring it back into view."],
      [
        "Windows does not let the game start, because it does not know it yet.",
        "Leave Windows protection on. Choose Make a report and follow the steps below.",
      ],
    ],
  },
  {
    title: "The game closes as soon as it opens",
    messages: [
      [
        "The game closed right after it started.",
        "Choose Make a report. If you see “Try the previous build”, you can choose Play beside the earlier build number.",
      ],
    ],
  },
];

export default function LaunchHelp() {
  return (
    <article className="mx-auto max-w-3xl py-8 md:py-14 [&_a]:text-(--gold) [&_a]:underline [&_a]:underline-offset-4">
      <h1 className="text-5xl md:text-7xl">Heliopause won’t start</h1>
      <p className="mt-5 mb-8">
        {requirements} <a href="/almanac/getting-started/#step-1">Installation steps</a>
      </p>
      <div className="divide-y divide-(--rule) border-y border-(--rule)">
        {symptoms.map(({ title, messages, advice }) => (
          <details key={title}>
            <summary className="cursor-pointer py-4 font-semibold marker:text-(--gold) hover:text-(--gold)">
              {title}
            </summary>
            <div className="pb-6">
              {advice}
              {messages && (
                <dl className="grid gap-5">
                  {messages.map(([message, action]) => (
                    <div key={message}>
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
          <details key={heading}>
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
