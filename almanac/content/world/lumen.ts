// Runtime/FloraField.cs (ChannelBank, ChannelBottom), Forage.cs (OpenFan).
import { lumenLife } from "../../lib/lumen-life";
import { facts } from "../../lib/source";
// Facts: lib/source.ts names the file of the game behind each. Life: LifeNiche.cs (Lowmane, ground
// between -7 and 0 °C), Wickwood.cs (above 0 °C), Forage.cs, PlantLine.cs, HearthRange.cs, docs/flight-guide.md.
// Old hearths: HearthThatchcurl.cs (DrawThatchcurls), FaunaField.cs.
// Visor: OutsideAir.cs and docs/flight-guide.md. Snow: SnowClimate.cs.
export default {
  name: "Lumen",
  keywords: ["worlds", "planets", "ice planet", "snow planet"],
  order: 3,
  since: "0008",
  changed: "0392",
  related: ["freight", "dray", "system", "rime", "vesper", "ochre"],
  summary: "Lumen is the largest planet and the farthest from the star.",
  action: "Fly along the edge of the snow with the Wildlife scanner on to find its herds.",
  facts: facts("lumen"),
  hero: { src: "/lumen-herd.webp", alt: "Shaggy Lowmanes graze on a snowy slope on Lumen." },
  sections: [
    {
      // Shaders/FarClouds.hlsl (FarForm).
      heading: "Clouds from orbit",
      body: "Look along the sunlit horizon. Broad banks of cloud break into smaller tufts at the edges, where the low sun picks out individual crests.",
      picture: {
        src: "/0392-lumen.webp",
        alt: "Golden cloud banks stretch across Lumen beneath a thin blue rim of atmosphere.",
      },
    },
    {
      // Runtime/FreightBoard.cs (IronOrder, ReturnCrates, NickelLumps).
      heading: "Iron deliveries and nickel for the return trip",
      body: "Land Dray on any dry ground on Lumen to trade banded iron for 34 building crates. Open Ship at the helm to check how much iron you have aboard and whether the racks have room. For the trip back, the Turnstone line tracks your nickel against a target of 162 kg.",
      picture: {
        src: "/iron-delivery.webp",
        alt: "The Lumen offer shows the weight of banded iron aboard Dray.",
      },
    },
    {
      heading: "Life by the degree",
      // Runtime/FaunaTuftling.cs (Want), FaunaTuftlingNest.cs (Site).
      body: "Lowmane families graze where the yearly mean is between −7 and 0 °C, nipping open Thawfold fans along meltwater channels and browsing Raintripe on rock. Look for grey Tuftlings taking turns as lookouts on the grazers’ backs and wool nests where the herd sleeps in summer. Wickwood trees need ground above freezing and a sheltered, damp hollow.",
      picture: {
        src: "/lumen-wickwood.webp",
        alt: "Wickwood, several felted stems growing from one root.",
      },
    },
    {
      heading: "Meltwater channels",
      body: "Look for two red bands of Duskmantle tracing the banks. Between them, green fans of Thawfold grow along the channel floor. Watch for Lowmanes grazing the open fans.",
      picture: {
        src: "/thawfold-day.webp",
        alt: "Broad green fans with pale rims run between banks of red moss on Lumen.",
      },
    },
    {
      heading: "Warm vents",
      body: "Follow the worn trails to a steaming moss shelter. Hearthkeepers live there, small workers who tend the vent. Stand beside it to warm up.",
      picture: {
        src: "/lumen-hearth.webp",
        alt: "Steam rises from a moss-covered hearth on Lumen.",
      },
    },
    {
      heading: "Thatchcurl",
      body: "Come within 20 m of the centre of an old hearth’s damp peat ring. Watch for a tuft of pale straw that walks in a tiny circle. A Thatchcurl carries it on its back and scrapes fungus from underneath.",
      picture: {
        src: "/thatchcurl.webp",
        alt: "A dark armoured head and two amber combs poke out from under a tangle of pale straw.",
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
