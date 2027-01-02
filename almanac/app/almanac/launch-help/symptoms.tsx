import { invite } from "../../discord";

// Tools/Updater/src/trouble.rs (sentence, help), view.rs (visible actions),
// engine.rs (act, report), report.rs (make). Keep the launcher’s wording for matching.
export const symptoms = [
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
        "No internet connection.",
      ],
      [
        "This network does not let the launcher through. It may want you to log in first.",
        "Choose Open a web page. Sign in to the network, then choose Try again.",
        "This network may require sign-in.",
      ],
      [
        "The date or time of this computer is wrong, so no safe connection is possible.",
        "Choose Set the clock. Correct the date and time, then choose Try again.",
        "Incorrect date or time prevents a secure connection.",
      ],
      [
        "There is not enough room on the disk.",
        "Choose Make room. Free the extra space shown in the launcher, then choose Try again.",
        "Not enough disk space.",
      ],
    ],
  },
  {
    title: "The launcher says files are damaged or blocked",
    messages: [
      [
        "Some files of the game are damaged.",
        "Choose Repair. Wait for the launcher to check the files, then choose Play when it appears.",
        "Some game files are damaged.",
      ],
      [
        "The virus scanner of this computer blocked the game.",
        "Keep your protection on. Choose Repair. If the scanner blocks the game again, stop and ask for help below.",
        "Your antivirus blocked the game.",
      ],
      [
        "The update does not carry our signature, so it was not used.",
        "Leave the update alone. Choose Try again later. If the message returns, ask for help below.",
        "Update rejected. Signature could not be verified.",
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
        "Windows blocked the game because it is unrecognized.",
      ],
    ],
  },
  {
    title: "The game closes as soon as it opens",
    messages: [
      [
        "The game closed right after it started.",
        "Choose Make a report. If you see “Try the previous build”, you can choose Play beside the earlier build number.",
        "The game closed on startup.",
      ],
    ],
  },
];

export function helpId(title: string) {
  return title
    .toLowerCase()
    .replaceAll("’", "")
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/-$/, "");
}
