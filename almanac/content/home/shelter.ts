// Runtime/HomeLedger.cs (Kit), Inventory.cs (LoadBelt), HomeBuild.cs (Ready), HomeFrames.cs (Hints), HomePower.cs, Items.cs.
import { photos } from "../../lib/home";
// Runtime/HullSweep.cs, HomeField.cs, HomeLeaks.cs.
export default {
  name: "Folding shelter",
  keywords: ["tent", "portable base", "camping"],
  since: "0047",
  changed: "0553",
  hero: photos.shelter,
  summary: "A folding shelter is a portable room with a lamp and an air unit. Both need power.",
  action: "Outside, select the Building crate with 3 in a new journey or 5 in Creative.",
  facts: [
    ["Building crate", "30", "kg"],
    ["Power cable", "30", "m"],
    ["Door socket", "1", "fuel cell"],
  ],
  sections: [
    {
      heading: "Face the entrance",
      body: "Stand on the side where you want the door. Aim at open ground. “Click unfold” appears only where the shelter fits. If the ship is too close, aim farther away. Click once to place the whole shelter. Follow the two dark floor panels to the sand-coloured door with orange trim. Tap E or Square to open it. Step inside and close the door. The white light stays soft as the thermometer dims. Daylight still comes through its two windows. Rain taps on the roof, but the room stays dry. A crashing ship can tear a wall. If you hear a hiss, spray sealing foam at the centre of the panel from either side.",
      picture: {
        src: "/0416-door.webp",
        alt: "A pipe runs from the air unit into the wall to the left of the shelter’s double doors.",
      },
    },
    {
      // Runtime/HomeParts.cs (FieldSkirt), HomeSteel.cs, GroundJudge.cs, HomeLedger.cs (Undercuts).
      heading: "On uneven ground",
      body: "A fabric skirt reaches from the floor to the slope below. If the entrance sits high above the ground, take the stairs up to the door. The multi-tool stops you digging away the ground that supports the floor.",
      picture: {
        src: "/0521-skirt.webp",
        alt: "Stairs climb beside the pale fabric skirt that reaches from the shelter floor to the grass.",
      },
    },
    {
      // Runtime/HomeYard.cs (CableReach, Watch), QuestWindow.cs (WorkshopMark), JourneyQuests.cs (CheckRoom).
      // Runtime/HomeBoard.cs (PumpCableStow), HomeLedger.cs (CableAsk), HomeYard.cs (Spot).
      heading: "Plug the shelter into Swift",
      body: "Look to the right of the double doors. The round cap high on the wall covers the air pipe. Aim at the socket below it. The pickup key appears when your hands are free and the cable is ready. Press E or Square to take it. Follow “Ship socket” to Swift’s left side, opposite the steps. If Swift blocks the way, follow “Walk around Swift’s nose” or “Walk around Swift’s tail”. Step close and aim at the ship socket. The quest shows “Connect the power cable” only when the plug fits. Press E or Square then. The lamp above the door comes on and “Your first building” completes. The cable curves around the doorway and stays connected when your crew rejoins.\nAt “Swift is too far. Park closer.” or “Cable tight”, follow “Shelter socket” back to the door. The mark stays until you’re close enough to stow the plug. Aim at it and tap E or Square to stow the cable. Park Swift’s left socket within 30 m of the shelter socket. Takeoff drops the plug. If you lift off right after connecting, look where you last carried it. When the quest asks you to reconnect, follow “Power cable”. Free your hands, step close and aim at the loose end. When “Take the power cable” appears, press E or Square. Follow “Ship socket” to reconnect.\nAt “Oil pump connected”, use another free ship socket if offered. Otherwise, stow the cable at the shelter socket with E or Square. Go to the pump and press E or Square to unplug it. Return to the shelter for the cable.",
      picture: {
        src: "/0486-socket.webp",
        alt: "The Shelter socket marker points to the cable below the round rain cap. Swift is too far away.",
      },
    },
    {
      heading: "Save the charge",
      keywords: ["fold shelter", "remove fuel cell"],
      body: "Fit a charged fuel cell at the door for a longer stay. Remove it with E. Aim the Builder at an intact shelter panel. At “Hold X fold up”, hold X. If you see “Take down”, stop. That removes a single part. Shelters from older journeys keep their remaining door charge until it runs out. The cable cannot refill it.",
      picture: photos.dock,
    },
    {
      // Runtime/CrewHomes.cs (ServerWorld.Run), HomePower.cs (DrainCells, Keep), HomeSources.cs.
      heading: "Power on a local crew server",
      body: "The lamp and air unit can run from the ship or a charged cell in the door. If the room is lit but the large printer stalls, add a charged home battery or a solar panel in sunlight. Watch for the print to start growing again under the work light.",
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
