// Runtime/HomeFrames.cs, HomeWheel.cs, HomeShape.cs, HomeBuild.cs, HomeBoard.cs, HomeField.cs.
// Torn walls: HomeField.cs (Scour, Refresh, Seal), HomeLedger.cs (Machines).
import { flow, photos } from "../../lib/home";
import { fitting, weight } from "../../lib/stock";
// Runtime/HomeSteel.cs.
export default {
  name: "Room",
  keywords: ["walls", "floor", "ceiling", "construction"],
  since: "0067",
  changed: "0219",
  hero: photos.room,
  summary: "A room starts as a grid of steel frames up to four cells on a side.",
  action: "Hold Q with the Builder and choose Shell 1 to draw another room.",
  facts: [
    ["Bare frame", "5", "kg steel"],
    ["Door beyond the frame", "10", "kg steel"],
    ["Window beyond the frame", "10", "kg glass"],
    ...["Deck", "Wall", "Window", "Door", "Roof", "Steps"].map((part) => weight(part, [part])),
    ...["Lamp", "Locker", "Bunk", "Table", "Chair", "Shelf", "Closet"].map((part) =>
      fitting(part, part === "Closet" ? "Suit closet" : part),
    ),
  ],
  sections: [
    {
      heading: "Finish the shell",
      body: "The frame counts toward the finished price. Take it down with X held to get the steel back. Swap a wall frame for a window or door free. A finished wall costs only the difference to upgrade. Hold E to close frames before hanging anything on them.",
      picture: photos.builder,
    },
    {
      heading: "Close behind me",
      body: "Stow the Builder and face a finished door. E opens or shuts it. F switches between Stay open and Close behind me. With Close behind me on, step clear of the doorway and watch it shut.",
      picture: photos.yard,
    },
    {
      heading: "Keep air inside",
      body: "Build an airlock with a small room at the entrance and a second door. Close all frames, then shut one door before opening the other. On Ochre, a tornado can tear an outside wall. Air leaks through the split even without power. Spray sealing foam at the centre from either side for about a second to stop the leak.",
      picture: photos.shelter,
    },
    {
      heading: "Fit out the floor",
      body: "On Living, pick a locker for supplies or a suit closet. The closet stays open. Aim at a suit and press E to trade it for yours. Keep furniture clear of the doorway. Turn with the wheel, lift with F, copy with C or hold X to recover stock.",
      picture: photos.inside,
    },
  ],
  drawing: flow,
  related: ["home", "air-unit", "home-panel", "furnace", "robot", "sealing-foam", "ochre"],
};
