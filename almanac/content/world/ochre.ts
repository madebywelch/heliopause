import { facts } from "../../lib/source";
// Facts: lib/source.ts names the file of the game behind each. Heat: Elements.cs, 128 seconds from well
// to fainting at 143 °C, and Outfit.cs for the suit. Storms: OchreStorms.cs, HurricaneCount, radius
// 157 to 236 km, three funnels each, funnel wind 74 to 108 m/s. Belt: DebrisField.cs. Brine: WellPanel.cs.
// Runtime/HomeField.cs (Scour), GroundChange.cs (Slides).
// Map warning: StarMap.cs and WorldClimate.cs (DeadlyHeat, UntilDeadly, UntilSafe).
// Fog: WorldDamp.cs, Dew: sun down, cloud under 25%, wind under 3 m/s. Brine holds 75.5% damp and clear nights cool the
// ground by 4 °C, so a pan fogs only in air below about 4 °C. AerialPerspective.hlsl, PanColumn: 5 m. WeatherFog.cs: lamp.
export default {
  name: "Ochre",
  keywords: ["worlds", "planets", "sand planet", "hottest planet", "Panewort", "Cellarer chimney"],
  order: 1,
  since: "0008",
  changed: "0549",
  related: ["home", "cellarer", "soil-hose", "ores", "system", "vesper", "lumen", "rime"],
  summary: "Ochre is the hot desert planet closest to the star.",
  action: "Land after sunset, when a suit can take the heat, and drill for lithium brine.",
  facts: facts("ochre"),
  hero: {
    src: "/ochre-dunes.webp",
    alt: "A white ship stands with its lights on among orange dunes on Ochre, a mesa behind them.",
  },
  sections: [
    {
      // Runtime/FloraPaneShaft.cs (PaneShaft, Bored).
      heading: "Under a Panewort disc",
      body: "Choose Dig on the multi-tool and aim beside the disc. Let the sand fall away to expose a silver shaft 45 to 60 cm long with a green cup at its foot. Dig beneath the bed and roots help hold up the roof. Cut the cup to let more green daylight down the shaft.",
      picture: {
        src: "/panewort-shaft.webp",
        alt: "A cut in the sand reveals slender silver shafts with dark green cups at the bottom.",
      },
    },
    // Runtime/ColonyCellarer.cs (Crumbs, Chimney), HandheldScanner.cs, CellarerCrowd.cs, HandsTools.cs, ClawRig.cs (ScanGlass).
    {
      heading: "Cellarer towns",
      body: "Look for pale Cellarers crossing the sand between low, dark rings. The towns stay in place as the weather changes. At dusk, watch for silver Duskflakes rising from the central chimney. Even when the animals hide, their chimneys give away what lies underground. Use Scan on the multi-tool and hold the right mouse button over the crumbs on a chimney to read the ore name and grade.",
      picture: {
        src: "/cellarer-shut.webp",
        alt: "A closed Cellarer entrance with a dark rim on the golden sand.",
      },
    },
    // Runtime/FloraHoarbroomField.cs (Survey), FloraHoarbroom.cs (Advance, Brush), HoarbroomVoice.cs.
    {
      heading: "Hoarbroom",
      body: "Look for a fan of straw on damp, rocky ground near the salt pans. Freezing fog coats one side in ice. Brush past and listen for the patter of falling flakes. On a mild morning, green leaves spread at the base. As the air warms past 26 °C they draw in. Take that as your cue to find shade.",
      picture: {
        src: "/hoarbroom-thaw.webp",
        alt: "Green leaves spread at the foot of a golden fan with white frost along its right side.",
      },
    },
    {
      // Runtime/Groundwork.cs (GeneratedOverlap), DuneRocks.cs and HomeField.cs.
      heading: "Noon is deadly",
      body: "Before landing, point at a spot on the star map. “Deadly outside” tells you how soon the air will reach 75 °C or how long the heat will last. At 143 °C in the open, you pass out in a field suit after about two minutes and wake up aboard. Get into shade, water or a powered home. If a dune rock blocks your home, dig it out and place the deck again. For a tunnel, dig into rock. Deep dry sand collapses into an open trench. Wait for the air to cool below the field suit’s upper limit of 50 °C to save suit air.",
      picture: {
        src: "/ochre-day.webp",
        alt: "Yellow gravel and a red mesa on Ochre by day, with Vesper and Cinder in the sky.",
      },
    },
    {
      // Runtime/Avionics.cs (WX), OchreStorms.cs (Satellite).
      heading: "Six storms, always",
      body: "Six hurricanes circle the planet, each over 300 km wide with a calm eye. Up to three tornadoes turn around each eye, with winds of up to 108 m/s that can tip a ship over. Check home and shelter walls after a tornado. A hiss means a panel needs sealing foam. The rain is acid and eats hull and suit. Check WX at the helm before you land.",
      picture: {
        src: "/ochre-dusk.webp",
        alt: "Dusk on Ochre in fair weather, with a red mesa under a brown sky.",
      },
    },
    {
      heading: "Fog on the salt pans",
      body: "On clear, calm nights, look for moonlit fog in the hollows of damp salt pans and beside open water in the cold latitudes. Banks reach 5 m deep. On foot, shine your lamp into the fog to see the droplets glow. Fog lifts at sunrise or when the wind reaches 3 m/s. After thaw, watch the red rims for Dewnecks. One step sends them underground in a wave.",
      picture: {
        src: "/ochre-fog.webp",
        alt: "Before dawn on Ochre a lamp lights snow and red rocks, and thin fog dulls the rocks beyond under orange clouds.",
      },
    },
    {
      // Runtime/FloraPanewort.cs, FloraPanewortField.cs, CrewPlants.cs. Shore/Resources/FloraPanewort.shader.
      heading: "Panewort by lamplight",
      body: "The skirt around each disc blends into sand, rock or snow. At night, sweep your lamp across the sand near a Cellarer town. The centres of Panewort discs reflect green light back at you like cats’ eyes. Frost dims the reflection.",
      picture: {
        src: "/panewort-lamp.webp",
        alt: "Green points of light across rippled sand mark each Panewort in the lamp beam.",
      },
    },
    {
      // Runtime/DuskflakeSwarm.cs and ColonyDuskflake.cs.
      heading: "Duskflakes at the flowers",
      body: "After sunset, follow the silver Duskflakes from a Cellarer chimney to the Panewort bed. Paneworts usually take turns flowering. On the first evening after rain the whole bed blooms. Watch Duskflakes drink nectar and carry pollen between flowers so they can set seed.",
      picture: {
        src: "/panewort-flower.webp",
        alt: "A white flower rises on a slender stem beside a green Panewort disc in the lamplight.",
      },
    },
    {
      heading: "Panewort in frost and snow",
      body: "Look for glints of low sunlight around Cellarer towns. The glassy discs sit low in the sand. Frost draws white feathers across the glass. Morning snow covers the skirt first. In deep snow the whole plant disappears until the thaw. If your crew cracks a plant, the damage is still there when you return.",
      picture: {
        src: "/panewort-frost-low.webp",
        alt: "White ice branches inward from the rim of a round Panewort, leaving a green centre.",
      },
    },
    {
      // Runtime/FloraDawnflush.cs (Survey.Read, Colour).
      heading: "Dawnflush",
      body: "After sunrise, walk the damp rim of a salt pan. As the ground warms above freezing, patches of firm soil turn wine red. The colour starts to fade at 32 °C and disappears at 40 °C.",
      picture: {
        src: "/dawnflush-thawed.webp",
        alt: "Patches of deep red spread between small stones on the brown rim of a salt pan.",
      },
    },
  ],
};
