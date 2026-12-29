import { lumenLife } from "../../lib/lumen-life";

// Runtime/HearthRange.cs (site), HearthRangeClock.cs (doors, heat and eclipse),
// HearthField.cs (Nearest, Warn, Lit and activities), LifeDetector.cs (identification).
// KeeperArt.cs and KeeperArtSculpt.cs put the sitting skull at 375 mm plus fur and ears.
// The carried Peat mesh is called moss on the detector. No feeding or hunting in Keeper().
export default {
  name: "Hearthkeeper",
  keywords: ["mound keeper", "warm nest"],
  since: "0128",
  changed: "0162",
  related: ["lumen", "lowmane", "rime"],
  summary: "The Hearthkeeper is a small brown animal that tends a warm peat mound on Lumen.",
  action:
    "Follow worn paths across sheltered mossy ground and scan a worker to see what it’s doing.",
  facts: [
    ["Mean habitat temperature", "−3 to 10", "°C"],
    ["Sitting height", "about 40", "cm"],
    ["Scanner identification", "up to 64", "m"],
    ["Stops for a pilot on foot", "under 25", "m"],
    ["Flees a pilot on foot", "under 10", "m"],
  ],
  hero: {
    src: "/hearthkeeper.webp",
    alt: "A dark brown Hearthkeeper stretches long comb-like claws across a patch of moss.",
  },
  sections: [
    {
      heading: "Three strokes and a hop",
      body: "Watch the front paws. A worker rakes three times, hops a step and starts again. It carries a ball of moss and peat home against its chest. The scanner reads “Carrying moss”. No animal hunts Hearthkeepers, and you won’t see them feed.",
      picture: {
        src: "/hearthkeeper-carry.webp",
        alt: "A pointed snout and tiny round ears peek over a bundle held in both paws.",
      },
    },
    {
      heading: "A pause on the trail",
      body: "Workers sense you from any direction. Get too close and they drop their loads and run home. A ship under thrust or moving faster than 1 m/s doubles both distances. A trike or Drover headlight can also freeze a worker in place. Turn the beam away and back off beyond 27 m on foot.",
      picture: {
        src: "/lumen-hearth.webp",
        alt: "Worn trails lead to the entrances of a steaming mound.",
      },
    },
    {
      heading: "Vent watch",
      body: "The family opens eight entrances one by one after dawn and seals them at dusk. At 10 °C workers stay near the doors. When Rime eclipses the sun, the whole trail falls still and workers sit up. At night look for a head above a glowing vent.",
      picture: {
        src: "/hearthkeeper-watch.webp",
        alt: "A Hearthkeeper sits upright in the green glow of a vent at night.",
      },
    },
  ],
  drawing: lumenLife,
};
