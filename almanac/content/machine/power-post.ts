// Runtime/HomeShape.cs, HomeLedger.cs, HomeCable.cs, HomePower.cs, ShipType.cs (Swift.Side and Swift.Port).
import { flow, highPort, photos } from "../../lib/home";
import { blocks } from "../../lib/stock";
export default {
  name: "Power post",
  keywords: ["jump start", "dead ship", "power cable"],
  since: "0047",
  changed: "0549",
  hero: photos.post,
  summary: "A power post links a parked ship to a home in either direction.",
  action: "Craft one in your backpack and place it on Swift’s left, opposite the steps.",
  facts: [
    blocks("PowerPost"),
    ["Home cable to nearest deck", "40", "m"],
    ["Power cable", "30", "m"],
    ["Transfer limit", "90", "kW"],
    ["Home bank protected", "25", "%"],
  ],
  sections: [
    {
      // Runtime/Inventory.cs (DrawPackCraft), HomeFrames.cs (StopJets, PostShortfall), HomeShape.cs (Reach), HomeCraft.cs, HomeBuild.cs, HomeLedger.cs (Fit, Hose).
      heading: "Craft and place the post",
      body: "On foot, press Tab or D-pad up. Switch from Storage to Craft if needed. Select Power post, the second tile in the top row. Compare the cost with the available blocks. If Swift’s blocks are missing, land on dry ground within 60 m of home. If Craft asks you to stop the engines, return to the helm. Touch down first. Once Swift is resting on her gear, press I or hold D-pad left. Wait for Swift to settle, then reopen Craft. Choose Craft power post.\nMove the post to your belt if it went into your pack. Equip it and aim at clear ground between home and Swift’s left side. Keep the post within 40 m of a deck and 30 m of Swift’s socket. If the home cable falls short, the preview tells you how many metres closer to aim. Left-click or press R2 to place it. A home takes one post. The post takes over from the socket beside the shelter door.",
      picture: {
        src: "/0458-post.webp",
        alt: "Furnace is highlighted in gold. Power post is immediately to its right, before Locker.",
      },
    },
    {
      // Runtime/HomeYard.cs (Settled with an existing connection), QuestText.cs (Heat, ReturnHome), HomeYard.cs (CableReach).
      heading: "Plug in",
      body: "At a home without a shelter socket, “Power the furnace” guides you to the post. Wait for Swift to settle. If the visor warns that the 30 m cable can’t reach Swift, park with her left socket closer to the post. Look for the orange socket below the lever. Press E or Square at the post’s holster to take the power cable. If Quests says a crewmate has it, they can finish the connection.\nCarry the plug to Swift’s left side, opposite the steps. If Swift blocks the way, follow “Walk around Swift’s nose” or “Walk around Swift’s tail”. Step close and aim at the socket under the small cover. At “Connect the power cable”, press E or Square. Follow “Power post lever” back to the post if prompted. To power your home, press E or Square twice from off or once at “Let the ship charge your home”. If Swift is too far away or you need your hands free, follow the marker back to the power post. Aim at the holster and tap E or Square to stow the cable. If the cable won’t reach around Swift, park her left side closer to the post. Check Ship on the home panel. If you leave Swift plugged in, the cable stays connected while her landing gear settles on Continue.",
      picture: photos.port,
    },
    highPort,
    {
      heading: "Revive a flat ship",
      body: "Read the lever prompt before pressing E. Cycle from ship supply through off to home supply. The home keeps a quarter of its battery capacity. Takeoff drops the plug. To reconnect, follow the “Power cable” mark, free your hands and aim at the loose end up close. Press E or Square at “Take the power cable”.",
      picture: photos.board,
    },
  ],
  drawing: flow,
  related: ["home", "swift", "battery", "home-panel", "furnace"],
};
