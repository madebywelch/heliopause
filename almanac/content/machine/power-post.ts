// Runtime/HomeShape.cs, HomeLedger.cs, HomeCable.cs, HomePower.cs.
import { flow, photos } from "../../lib/home";
import { weight } from "../../lib/stock";
export default {
  name: "Power post",
  keywords: ["jump start", "dead ship", "power cable"],
  since: "0047",
  changed: "0086",
  hero: photos.post,
  summary: "A power post links a parked ship to a home in either direction.",
  action: "Set Machines 5 near the ship’s right side and leave a clear walk to the boarding steps.",
  facts: [
    weight("Stock", ["PowerPost"]),
    ["Ship cable", "30", "m"],
    ["Transfer limit", "90", "kW"],
    ["Home bank protected", "25", "%"],
  ],
  sections: [
    {
      heading: "Plug in",
      body: "Wait for the ship to settle. Press E at the post’s holster. Carry the plug to the small cover beside the steps and press E again. Check Ship on the home panel.",
      picture: photos.port,
    },
    {
      heading: "Revive a flat ship",
      body: "Read the lever prompt before pressing E. Cycle from ship supply through off to home supply. The home keeps a quarter of its battery capacity. The cable releases on takeoff.",
      picture: photos.board,
    },
  ],
  drawing: flow,
  related: ["home", "swift", "battery", "home-panel", "furnace"],
};
