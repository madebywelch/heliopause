// Runtime/HomeLedger.cs (Kit), Inventory.cs (LoadBelt), HomeBuild.cs (Ready), HomeFrames.cs (Hints), HomePower.cs, Items.cs.
import { photos } from "../../lib/home";
// Runtime/HullSweep.cs, HomeField.cs, HomeLeaks.cs.
export default {
  name: "Folding shelter",
  keywords: ["tent", "portable base", "camping"],
  since: "0047",
  changed: "0416",
  hero: photos.shelter,
  summary: "A folding shelter is a portable room with a lamp and an air supply in its door.",
  action: "Outside, select the building crate with 3 in a new journey or 5 in Creative.",
  facts: [
    ["Building crate", "30", "kg"],
    ["Door reserve", "1.2", "kWh"],
    ["Door socket", "1", "fuel cell"],
  ],
  sections: [
    {
      heading: "Face the entrance",
      body: "Stand on the side where you want the door. Aim at open ground. “Click unfold” appears only where the shelter fits. If the ship is too close, aim farther away. Click to unfold the shelter, then wait for the last panel before pressing E at the door. Step inside and let it shut. The closed shell keeps out rain and snow. A crashing ship can tear a wall. If you hear a hiss, spray sealing foam at the centre of the panel from either side.",
      picture: {
        src: "/0416-door.webp",
        alt: "Inside the shelter, the air unit sits to the left of the double doors and the lamp hangs above them.",
      },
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
