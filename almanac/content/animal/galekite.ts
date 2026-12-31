// Runtime/LifeSurvey.cs selects cliffs. KiteField.cs sets colony size, shelter,
// carcass range and flight thresholds. ColonyField.cs handles the Stonepip alarm.
// Tools/Blender/fauna/galekite.py places each wingtip 2.25 m out at full scale.
// Runtime/BubbleHelmet.cs sets the pilot’s crown at 1.538 + .2135 m.
export default {
  name: "Galekite",
  keywords: ["bird", "vulture"],
  since: "0061",
  changed: "0389",
  related: ["vesper", "creative", "stonepip"],
  summary: "The Galekite is a cliff-dwelling scavenger on Vesper.",
  action:
    "Watch for one bird to break out of a circle and drop toward a carcass, then follow its descent.",
  facts: [
    ["Cliff colony", "6 to 39", "birds"],
    ["Adult wingspan", "about 4.5", "m"],
    ["Spots carrion within", "7", "km"],
    ["Flight trigger", "25", "m from the carcass"],
  ],
  hero: {
    src: "/galekite.webp",
    alt: "Sunlight shines through a banking Galekite’s rust-colored wings.",
  },
  sections: [
    {
      // Runtime/CreativePlacement.cs and FaunaPlacement.cs (RoostSite, RemoveRoost), LifeSurvey.cs (Cliff), LifeLand.cs (Slope).
      heading: "Place a colony in Creative",
      body: "On Vesper, press F4 and choose Animals, then Galekite colony. Select Aim to place. Look for open rock at least 8 m above the water with a slope of 45° or more. Leave 260 m between colonies. When the warning about roaming appears, click to place the whole colony. Press Z to undo it, or aim at the roost and press X to remove it later.",
      picture: {
        src: "/ledgehorn-slope.webp",
        alt: "Ledgehorns cross a steep slope of bare rock on Vesper.",
      },
    },
    {
      heading: "Riding the ridge",
      body: "By day, look above slopes facing the wind or sun. Two long fingers hold each wing of bare skin open. A low pass sends Stonepips underground. At night or as a storm approaches, the birds return to their ledges.",
      picture: {
        src: "/galekite-ground.webp",
        alt: "A Galekite stands on its feet and the wrists of its folded wings.",
      },
    },
    {
      heading: "At a kill",
      body: "Forward-facing eyes help the bird judge its landing. It walks on its wrists and feet, tearing at meat with a hooked bill. Approach the carcass and the birds take off in waves. A nearby Riftstalker can scatter them too. Stay at least 60 m from the carcass to avoid interrupting a meal.",
      picture: { src: "/galekite-face.webp", alt: "The Galekite’s bare face and hooked bill." },
    },
  ],
  drawing: {
    src: "/vesper-size.svg",
    alt: "A Stonepip on all fours reaches the ankle of a pilot about 1.75 m tall. A Galekite spans 4.5 m.",
    caption: "A Galekite’s open wings span about two and a half times your height.",
  },
};
