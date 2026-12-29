import { lumenLife } from "../../lib/lumen-life";
import { facts } from "../../lib/source";
// Facts: lib/source.ts names the file of the game behind each. Life: LifeNiche.cs (Lowmane, ground
// between -7 and 0 °C), Wickwood.cs (above 0 °C), PlantLine.cs, HearthRange.cs, docs/flight-guide.md.
// Old hearths: HearthThatchcurl.cs (DrawThatchcurls), FaunaField.cs.
// Visor: OutsideAir.cs and docs/flight-guide.md. Snow: SnowClimate.cs.
export default {
  name: "Lumen",
  order: 3,
  since: "0008",
  changed: "0178",
  related: ["system", "rime", "vesper", "ochre"],
  summary:
    "Lumen is the largest planet, cold and far from the star, and the only one besides Vesper with life.",
  action: "Fly along the edge of the snow with the Wildlife scanner on to find its herds.",
  facts: facts("lumen"),
  hero: { src: "/lumen-herd.webp", alt: "Shaggy Lowmanes graze on a snowy slope on Lumen." },
  sections: [
    {
      heading: "Life by the degree",
      body: "Lowmane families graze where the yearly mean is between −7 and 0 °C, among Duskmantle moss and the Raintripe that grows on rock. Wickwood trees need ground above freezing and a sheltered, damp hollow.",
      picture: {
        src: "/lumen-wickwood.webp",
        alt: "Wickwood, several felted stems growing from one root.",
      },
    },
    {
      heading: "Warm vents",
      body: "Follow the worn trails to a steaming moss shelter. Hearthkeepers live there, small workers who tend the vent. Stand beside it to warm up. On the flat peat rings of old hearths, come within 20 m and watch for a ragged mat of straw that lifts off the ground and walks. A Thatchcurl carries it on its back.",
      picture: {
        src: "/lumen-hearth.webp",
        alt: "Steam rises from a moss-covered hearth on Lumen.",
      },
    },
    {
      heading: "Six days of dark",
      body: "The night lasts 154 hours. The air is good to breathe up to about 1,800 m, so the danger is the cold: toward the poles it falls to −35 °C, below what a field suit takes for long. A squall brings a blizzard with less than 100 m of sight. Then adult Lowmanes close a ring around their calves.",
      picture: {
        src: "/lumen-ring.webp",
        alt: "Seen from above, adult Lowmanes stand in a ring around a calf in the snow.",
      },
    },
  ],
  drawing: lumenLife,
};
