// Shore/Basalt.shader, Shore/Regional.hlsl (WindScour), Shaders/CloudRay.hlsl (CloudGlow).
import { facts } from "../../lib/source";
// Facts: lib/source.ts names the file of the game behind each. JourneyStart.cs (stock).
// Glades: Habitat.cs (glade, youth). Cloud banks near the first landing: Synoptic.cs, some 45 km wide.
// Visor: OutsideAir.cs and docs/flight-guide.md. Cold: WorldClimate.cs.
// Vesper predates numbered releases. 0008 is the first numbered Standalone build in git.
// Storm sound on foot: StormAudio.cs (Walk).
// Shore/Regional.hlsl (WindCrust), Runtime/SnowField.cs, FloraBacksilver.cs, Backsilver.cs.
export default {
  name: "Vesper",
  keywords: ["starting planet", "first world"],
  order: 2,
  since: "0008",
  changed: "0240",
  related: ["liquids", "system", "ochre", "lumen", "rime"],
  summary: "Vesper is the green planet where a new journey begins.",
  action: "Follow the red stones across the valley to find iron for your first steel.",
  // Runtime/OceanWorld.cs (CINDER) and WorldShape.cs (Parent 0). 5.60e10 / 400,000².
  facts: [...facts("vesper"), ["Surface gravity on Vesper’s moon Cinder", "0.35", "m/s²"]],
  hero: {
    src: "/ridge.webp",
    alt: "Sunlight breaks through the clouds over a valley of drooping trees on Vesper.",
  },
  sections: [
    {
      heading: "The iron trail",
      body: "On a new flight, look across the landing clearing for a herd within walking distance. Look ahead of Swift for rust-red rocks. Pick up a piece and the unknown deposits of the same ore get a name on your map. Your starting 180 kg of supplies will cover a furnace and the post that feeds it power.",
      picture: {
        src: "/reef.webp",
        alt: "Red rock breaks through the soil in a line between the trees.",
      },
    },
    {
      // Runtime/Drilling.cs (Starter, Seep), Shore/Lodes.hlsl.
      heading: "Black bubbles beside the ship",
      body: "A bubbling oil seep marks the edge of a bed of light oil beneath your first landing site. The captain can fill an oil canister at the seep. Turnstone can drill into the bed.",
      picture: {
        src: "/oil-seep.webp",
        alt: "Black oil pools beside a landing leg at the edge of the grass.",
      },
    },
    {
      // Runtime/FaunaDung.cs (Eaten, AimDung, Weather), Wares.cs (GrazerDung).
      heading: "Collect dung before it rains",
      body: "Where Reedharts, Frostbacks, Ledgehorns or Ferndivers rest after feeding, look for a ragged brown pat flecked with chewed sedge. Aim at it with empty hands. The prompt shows its weight and whether it’s fresh or dry. Press E to pick it up. Sunshine dries it and rain washes it away.",
      picture: {
        src: "/pasture-rest-2.webp",
        alt: "Pale strands of sedge stick out of a brown pat on bare soil between green blades of grass.",
      },
    },
    {
      // Shore/Resources/DuneRocks.shader.
      heading: "Woodland and marshes",
      body: "The woods are broken by sunny openings, more of them on slopes. Young Tidewillows line the edges. On bare soil, look for the short shadows of loose basalt stones. Up close, flecks of mineral colour break up the dark surface. In marsh water 15 to 50 cm deep, look behind rocks for crescents of Backsilver. Waves turn the green ribbons over in a flash of silver.",
      picture: {
        src: "/vesper-glade.webp",
        alt: "Ferns, grass and orange-budded plants cover an open glade ringed by drooping Tidewillows below a bare ridge.",
      },
    },
    {
      heading: "Above the trees",
      body: "As you climb into colder air, trees give way to ferns, then grass. Dark bands of rock cross the snowy slopes where wind strips the snow away. On flat valley floors, look for broad streaks of light and dark snow running with the wind.",
      picture: {
        src: "/basin.webp",
        alt: "A band of woodland thins out on the hills above a coastal valley.",
      },
    },
    {
      // Shaders/FarLand.hlsl (FarGround, HighlandRadiance).
      heading: "Above the ridges",
      body: "Fly below the cloud banks to see distant ridges with one slope in sunlight and the other in shade. Along the coast, bright cloud banks with dark edges stretch about 45 km across near the first landing.",
      picture: {
        src: "/vesper-ridges.webp",
        alt: "Pale ridges run inland from Vesper’s blue coast beneath a break in the clouds.",
      },
    },
    {
      // Runtime/Weather.cs and StormAudio.cs.
      heading: "Breaks in a storm",
      body: "Look for sunlit ridges through gaps in the clouds. In a dry patch the slopes can catch the sun while the valleys stay hazy. On foot, rain drowns out the wind. Thunder masks your footsteps until the roll fades. You can still hear a suit alarm over both.",
      picture: {
        src: "/vesper-storm.webp",
        alt: "From the cockpit, pale ridges stand out above the haze with streaks of rain to the right.",
      },
    },
    {
      heading: "What can hurt you",
      body: "Vesper is the mild one. You breathe without a visor up to about 700 m, or 330 m in the worst storm. Near the poles the cold is more than a field suit likes, and the sea carries ice that will not hold you.",
      picture: {
        src: "/orbit.webp",
        alt: "Kestrel above the blue edge of Vesper, with white cloud far below.",
      },
    },
  ],
  // Depths: Runtime/MarineField.cs, Room plus Draft. How many: Fed.
  drawing: {
    src: "/vesper-sea.svg",
    alt: "The sea floor falls away from the beach. Glassfins live in water from 1.8 m deep, Veilrays from 4.1 m, Ridgewhales from 8.9 m.",
    caption:
      "How deep the sea is decides who lives there. Deep water can hold all three animals, but it feeds far fewer of them. They filter their food from the water, do not hunt one another, and no animal on land hunts them.",
  },
};
