// Runtime/Substance.cs (Print.Table), Crafting.cs (Begin, Take), HomeCraft.cs (Destination).
// Runtime/HomeShape.cs, HomeSources.cs, HomeLedger.cs.
import { flow, photos } from "../../lib/home";
import { fitting } from "../../lib/stock";
export default {
  name: "Solar panel",
  keywords: ["solar power", "sunlight", "photovoltaic", "folding solar array"],
  since: "0047",
  // Runtime/HomeBuild.cs (Forecast), HomeSources.cs (DayOf).
  changed: "0549",
  hero: photos.solar,
  summary: "A solar panel turns daylight into power. Its deep blue cells track the sun.",
  action:
    "Print a Solar panel aboard Swift. Choose Take and equip it from your belt. Move the preview between sunny spots. Compare the kW average over one local day before placing it.",
  facts: [
    fitting("Solar", "Single panel"),
    ["Glass included", "6", "kg"],
    ["Aluminium included", "6", "kg"],
    ["Wire included", "4", "kg"],
    ["Collector", "4.5", "m²"],
    ["Ground cable", "40", "m"],
    ["Folds flat above", "30", "m/s"],
    fitting("SolarArray", "Folding array"),
  ],
  sections: [
    {
      heading: "Keep it clear",
      body: "Use open ground near a deck or a roof in direct sun. A shadow cuts the beam on the covered part. Clouds and a low sun also reduce output.",
      picture: photos.house,
    },
    {
      // Runtime/HomeWheel.cs, HomeBoard.cs and HomeSources.cs (Leaves).
      heading: "Twenty panels on one cable",
      body: "With the Builder, hold Q and choose Solar array on the Yard page. Place it on open ground. It opens to supply as much power as twenty single panels in the same sunlight. Stow the Builder and press E at the array to fold it. Press E again to unfold it.",
      picture: {
        src: "/home-array-yard.webp",
        alt: "A pilot stands beside a single panel and an open array on the snow of Rime.",
      },
    },
    {
      // Runtime/HomeBoard.cs, HomeField.cs (ShipNear), HomeLedger.cs (Hose), CargoSolar.cs, CrewHomes.cs and CrewCrane.cs (TransferArray).
      heading: "Pack the array onto Dray",
      body: "On a crew server, guests can pack and deploy arrays with their own Dray. Land within 60 m of the array. Open the stern ramp, clear it and raise the empty crane hook. Press E at the array to fold it, then F at Pack onto Dray ramp. The folded panels move onto the ramp.",
      picture: {
        src: "/solar-folded.webp",
        alt: "The folded array stands on its low pallet beside a pilot on Rime.",
      },
    },
    {
      // Runtime/HomeBuild.cs (FromRamp), Hands.cs, HomeFrames.cs, HomeLedger.cs (DeployArray).
      heading: "Build from the pallet",
      body: "Set the pallet down on the open ramp within 60 m of the new spot. With the Builder, hold Q and choose Solar array on the Yard page. Release Q and press T. Look for From Dray ramp. Click to place the array without spending parts. The array opens and the pallet leaves the ramp.",
      picture: {
        src: "/solar-haul.webp",
        alt: "Dray’s crane holds a stack of folded panels above the open stern ramp.",
      },
    },
    {
      heading: "Prepare for night",
      keywords: ["after sunset", "nighttime power"],
      body: "After sunset the panel produces nothing. Nights can last for days. Read the forecast before relying on a battery alone. Add wind or connect a ship for a longer stay.",
      picture: photos.battery,
    },
  ],
  drawing: flow,
  related: ["dray", "home", "wind-turbine", "battery", "power-post", "soil-press"],
};
