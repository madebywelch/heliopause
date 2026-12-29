// Runtime/HomeFrames.cs, HomeShape.cs, HomeWheel.cs, HomeLedger.cs, JourneyStart.cs.
import { flow, photos } from "../../lib/home";
import { kg, shell } from "../../lib/stock";
// Runtime/Substance.cs (Bars), CrewHomes.cs.
export default {
  name: "First home",
  since: "0047",
  changed: "0179",
  summary: "A home is a room you build from stock in your ship or pack.",
  action: "Choose Free flight, step outside Swift on Vesper and press 4 for the Builder.",
  hero: photos.house,
  facts: [
    ["Free flight", "1,200", "kg blocks"],
    ["Free flight, steel, glass, aluminium and wire", "50", "kg each"],
    ["Free flight, carbon, cells, circuits and hard alloy", "50", "kg each"],
    ["New journey", "180", "kg blocks"],
    ["Ship supply range", "60", "m"],
    ["One cell with a door", String(shell), "kg"],
    [
      "With air, lamp, panel and battery",
      String(shell + kg("AirUnit") + kg("Lamp") + kg("Panel") + kg("Battery")),
      "kg",
    ],
    [
      "With a solar panel too",
      String(shell + kg("AirUnit") + kg("Lamp") + kg("Panel") + kg("Battery") + kg("Solar")),
      "kg",
    ],
  ],
  sections: [
    {
      heading: "Draw one square",
      body: "Choose flat ground near the ship. If you have another part selected, hold Q and choose Shell 1. Hold the left mouse button and move until the card reads 1 × 1 cells. Release to raise six frames. As a guest, bring the bars for your parts in your own pack. Z undoes the last placement.",
      picture: photos.yard,
    },
    {
      heading: "Leave a way in",
      body: "Hold Q. Click to change pages until you see Shell. Press 5 for Door, release Q and click a wall frame. Hold E to close the panels. If you run short, read the missing materials on the card. Bring the blocks or bars and hold E again.",
      picture: photos.builder,
    },
    {
      heading: "Bring the room to life",
      body: "Press 4 to stow the Builder, then E to open the door. Inside, press 4 again. Hold Q and turn to Machines. Check the blocks and bars beside each part. Furniture needs steel too. Choose 1 for the air unit, release Q and click a clear patch of floor. Repeat with 2 for the battery and 8 for a home panel on the wall. Add a lamp from Living 1.",
      picture: photos.inside,
    },
    {
      heading: "Check the supply",
      body: "In daylight place Machines 3 outside in full sun. At night connect Swift through a power post (Machines 5). Press 4 to stow the Builder. At the home panel, read supply on the left and demand on the right. Press E to check each source. A rising battery reading means you have power to spare.",
      picture: photos.board,
    },
  ],
  drawing: flow,
  related: [
    "room",
    "shelter",
    "air-unit",
    "home-panel",
    "solar-panel",
    "wind-turbine",
    "battery",
    "power-post",
    "robot",
    "swift",
    "vesper",
  ],
};
