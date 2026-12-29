// Limits, suits and keys: lib/start.ts. Steps: FlightHint in Instruments.cs, SessionDisplay.cs,
// JourneyStart.cs, docs/flight-guide.md. Waking up: Dressing.cs. Friends: CrewMenu.cs. Controller: HandsDisplay.cs,
// Rumble.cs, HandsFeel.cs, TrikeAudio.cs and SettingsTable.cs (Comfort). Pictures: Snapshots.cs, HandsPad.cs, ShotReview.cs.
import { omitted } from "../../lib/game";
import { deeds, limits, suits } from "../../lib/start";

const field = suits.find((s) => s.name === "Field suit");
export default {
  name: "First flight",
  keywords: [
    "Almanac F1 touchpad scanner jump uphill",
    "Mac macOS Windows requirements take off lift off launch",
    "fullscreen windowed Alt+Enter Ctrl+Cmd+F",
    "download install controls keys keyboard controller swap buttons multiplayer friends host join land",
    "rumble vibration vibrate gamepad playstation PS5 DualSense red light bar xbox screenshot picture photo shot note review",
    "breathe oxygen air cold heat die death crash lost",
    ...deeds.map((d) => d.title),
    ...suits.map((s) => s.name),
  ],
  since: "0008",
  changed: "0216",
  related: ["swift", "vesper"],
  summary: "Your first flight starts in Swift on Vesper.",
  action:
    "To take off, press I to start the engines. When you see Lift off, hold Space to rise above the trees.",
  facts: [
    ["Needs", "Windows 10 or 11", "(64-bit)"],
    // Runtime/FlightOptions.cs, KeyMap.cs and SettingsMenu.cs (ToggleScreen).
    ["Toggle full screen", "Alt+Enter", "on Windows"],
    field ? ["Air in your suit", String(field.minutes), "minutes"] : omitted,
    limits ? ["Safe touchdown on land", `under ${limits.touch}`, "m/s"] : omitted,
  ],
  hero: {
    src: "/start-hover.webp",
    alt: "Swift hovers low over the grass beside a line of trees.",
  },
  // Runtime/HandsFeel.cs (Feel, Calm), Expedition.cs (AirWarning, RefillingSuit).
  drawing: {
    src: "/suit-air.svg",
    alt: "PS5 DualSense light bars on either side of the touchpad",
    caption:
      "When your suit runs low on air, the PS5 controller lights turn red even with rumble off. Return to the ship and shut the door. Watch the air time rise on the lower left of your screen. The lights turn blue when the warning clears or you pause.",
  },
  sections: [
    {
      // Runtime/FaunaMind.cs, FaunaShy.cs and FaunaHunt.cs govern wild animals.
      heading: "Take a walk",
      body: "Press F to leave the chair. Walk back from the helm: the side door is on your left. Look at it and press E. It opens and the steps fold down. On Vesper’s low ground you can breathe, so your visor slides up by itself. You can watch wild animals, but you can’t tame them or keep them as pets. Red rock near the ship is iron. Hold Shift to run uphill and press Space to jump without losing speed or changing direction.",
      picture: {
        src: "/start-door.webp",
        alt: "Swift stands in the grass with the side door open and two steps folded down.",
      },
    },
    {
      // Runtime/Expedition.cs (UnderSight), Almanac.cs (Follow, Input), Hands.cs.
      heading: "Open the Almanac",
      body: "Point at a ship or a machine in your home. Press F1 or hold the touchpad to read its entry. A current scan takes priority. With nothing in sight, you get your last matching scan. On the search screen, type a name or press R1 for the on-screen keyboard.",
      picture: {
        src: "/ores-field.webp",
        alt: "A ship stands on rust-stained ground over a copper field on Vesper.",
      },
    },
    {
      // Runtime/Almanac.cs (Input, Back) and AlmanacAsk.cs (Ask, PollAnswer).
      heading: "Ask the Almanac",
      keywords: ["question answer sources citations offline search"],
      body: "On the search screen, type a question and click Ask or press Right then Enter. Only Ask sends your question online. The answer appears on the right. Choose a source on the left and press Enter to read it. Press Esc to return to the answer. Offline, search by name instead.",
      picture: {
        src: "/almanac-answer.webp",
        alt: "The Almanac lists Dray beside an answer about what its crane can lift.",
      },
    },
    {
      heading: "Your suit",
      keywords: ["refill suit air", "recharge oxygen"],
      body: "It brings its own air wherever there is none to breathe. The panel at the lower left shows how much time is left. Go back inside, shut the door and it fills up again. To change suits, look at one on the rail by the bunk and press E. There’s no hunger or thirst, so you never need to eat or drink.",
      picture: {
        src: "/start-suit.webp",
        alt: "A pilot in a field suit stands in the grass with the clear visor open.",
      },
    },
  ],
};
