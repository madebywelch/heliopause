import { facts } from "../../lib/source";
// Facts: lib/source.ts names the file of the game behind each. Cold: Elements.cs, 218 seconds from well
// to fainting at -62 °C, and Outfit.cs, field suit to -10 and deep cold suit to -130 °C.
// Lakes: LifeLake.cs, lid of 15 to 20 m, 300 to 1,000 m long, 8 to 10 openings at each end, a third to half
// with a tower. Towers: LifeBreathstack.cs, 6 to 15.6 m, Horizon 7200 m. Look: Runtime/Inventory.cs (Magnification), HandsTools.cs (GripMode.Look), ClawRig.cs. Sea ice: PackIce.cs. Sky: 2 asin(2,600/16,000).
// Runtime/LifeFog.cs, LifeTide.cs, LifeFrost.cs (MouthFog, Wicks), LifeRedwick.cs (Tremor), LifeMender.cs (Watch).
// Tidefelt: FloraTidefelt.cs (only mouths without a tower), Tidefelt.shader (colours by height), WorldRime.cs (RimePit, PoolLevel).
export default {
  name: "Rime",
  keywords: ["worlds", "moons", "ice moon", "frozen satellite"],
  order: 4,
  since: "0008",
  changed: "0549",
  related: ["system", "lumen", "vesper", "ochre", "mender", "hemling"],
  summary: "Rime is Lumen’s frozen moon and has an atmosphere.",
  action: "Put on the deep cold suit, then look for hollow ice towers. They mark a buried lake.",
  facts: facts("rime"),
  hero: {
    src: "/rime-dusk.webp",
    alt: "Lumen hangs huge above the blue snow of Rime at dusk, between orange clouds.",
  },
  sections: [
    {
      heading: "The cold wins slowly",
      body: "At −62 °C on the equator, you pass out in a field suit in under four minutes. The deep cold suit is made for −130 °C and holds everywhere on Rime. It is heavy, but gravity is so low that you still jump high.",
      picture: {
        src: "/rime-day.webp",
        alt: "Smooth snowfields on Rime by day, with Lumen above the hills.",
      },
    },
    {
      heading: "Ice over water",
      body: "The sea is covered in pack ice. It does not carry you, and a landing ship breaks through. Inland, lakes up to 1 km long lie under 15 to 20 m of ice. A frosted crack with eight to ten openings runs across each end.",
      picture: {
        src: "/rime-lake.webp",
        alt: "A dark crack runs through the snow of Rime to an opening ringed with frost.",
      },
    },
    {
      heading: "Breathstacks",
      body: "Hollow towers of white and blue ice, 6 to 16 m tall, stand over a third to half of the openings. Choose Look on the multi-tool and hold the right mouse button for 6× magnification. You can spot a tower from about 7 km away. Trace the crack at its foot to the others. Look for a low gap at the base. Follow the frosted openings down to dark tidal pools. When the tide turns, the plumes of fog switch to the opposite shore. At night the fog settles in the hollows on that side. By day, Menders scrape frost at the foot of a tower that breathes out.",
      picture: {
        src: "/rime-towers.webp",
        alt: "Three towers of ice stand along a thin crack in the snow, with a dark opening between two of them.",
      },
    },
    {
      heading: "Redwick",
      body: "Look down a frosted opening without a tower. In calm, bright sun, dark plumes rise from pale tubes as air rushes out. Stop more than 5 m away on foot. A running step can make the plumes fold away from 10 m off.",
      picture: {
        src: "/rime-redwick.webp",
        alt: "Dark brush-like plumes on ribbed tubes line the icy opening beside a cloud of fog.",
      },
    },
    {
      heading: "Tidefelt",
      body: "Below an opening without a tower lies a dark hall in the ice, with a ledge of rock beside a tidal pool. Bring a lamp and come at low water. A wet, slimy felt covers the wall between low and high tide: black at the bottom, chalk white with hanging strings in the middle, rust red on top. At high water the stripes disappear. Listen for Hemlings rasping on the wall. Shuffle along the ledge and a Longhand may reach out to feel your boot.",
      picture: {
        src: "/rime-tidefelt.webp",
        alt: "By lamplight a wall under the ice shows a wet rust-red stripe above a pale one hung with fine white strings.",
      },
    },
    // Runtime/LifeLonghand.cs (Footfall, Hunt).
    {
      heading: "Longhand",
      body: "Shuffle along the ledge beside the Hemlings and pause. A Longhand can reach out of the wall to touch your boot. A running step sends it back into its hole.",
      picture: {
        src: "/longhand-boot.webp",
        alt: "A pale arm stretches from a hole above the pool to a boot on the rock ledge.",
      },
    },
  ],
};
