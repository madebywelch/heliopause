// Runtime/HomeLedger.cs (Kit), HomeBuild.cs, HomePower.cs, Items.cs.
import { photos } from "../../lib/home";
// Runtime/HullSweep.cs, HomeField.cs, HomeLeaks.cs.
export default {
  name: "Folding shelter",
  keywords: ["tent", "portable base", "camping"],
  since: "0047",
  changed: "0399",
  hero: photos.shelter,
  summary: "A folding shelter is a portable room with a lamp and an air supply in its door.",
  action: "In Creative, press 5 outside with a building crate in your pack and click open ground.",
  facts: [
    ["Building crate", "30", "kg"],
    ["Door reserve", "1.2", "kWh"],
    ["Door socket", "1", "fuel cell"],
  ],
  sections: [
    {
      heading: "Face the entrance",
      body: "Stand on the side where you want the door. Wait until the last panel unfolds. Only then can you press E at the door. Step inside and let it shut. The closed shell keeps out rain and snow. A crashing ship can tear a wall. If you hear a hiss, spray sealing foam at the centre of the panel from either side.",
      picture: photos.yard,
    },
    {
      heading: "Save the charge",
      keywords: ["fold shelter", "remove fuel cell"],
      body: "Fit a charged fuel cell at the door for a longer stay. Remove it with E before folding the shelter with X held down. Unfolding it again gives you only the charge you packed away.",
      picture: photos.dock,
    },
    {
      // Runtime/CrewHomes.cs (ServerWorld.Run), HomePower.cs (DrainCells, Keep), HomeSources.cs.
      heading: "Power on a local crew server",
      body: "The lamp and air supply draw charge from the cell in the door. If the room is lit but the large printer stalls, add a charged home battery or a solar panel in sunlight. Watch the progress bar above the printer window.",
      picture: photos.suit,
    },
  ],
  drawing: {
    src: "/shelter-power.svg",
    alt: "The door cell supplies air and light. A home battery can also power the printer until it reaches 25% charge.",
    caption: "The last quarter of the battery stays available for the room.",
  },
  related: ["home", "room", "air-unit", "cell-dock", "battery", "furnace", "sealing-foam"],
};
