// Runtime/HandheldScanner.cs and FaunaStrike.cs follow HeadGraze. Forage.cs sets FanBase.
import { lumenLife } from "../../lib/lumen-life";
// Runtime/LifeNiche.cs and LowmaneHerd.cs (habitat, rounds, heat of 5 °C), Forage.cs and
// FloraLineage.cs (food), FaunaTemper.cs, FaunaSight.cs and FaunaSenses.cs (approach, Sidelong for a walker who passes).
// FaunaMind.cs and FaunaBuildLowmane.cs (cooling, open mouth).
// Tools/Blender/fauna/lowmane.py body crest at 1.393 + 0.088 m before individual
// scaling in FaunaPopulation.cs. Editor/Shipyard.cs sets the pilot to 1.76 m.
export default {
  name: "Lowmane",
  keywords: ["shaggy herd"],
  since: "0142",
  changed: "0390",
  related: ["swift", "lumen", "lumen-plants", "tuftling", "creative"],
  summary: "The Lowmane is a shaggy brown grazer that lives in family herds on Lumen.",
  action:
    "From Swift’s cockpit, scan gentle slopes in cold daylight for a row of high shoulders above the snow.",
  facts: [
    // Runtime/FaunaPlacement.cs (PlacementHost, PlaceAnimal).
    ["With each adult placed in Creative on Lumen", "2", "Tuftlings"],
    ["Mean habitat temperature", "−7 to 0", "°C"],
    ["Field of view", "296", "degrees"],
    ["Notices a walker", "about 55", "m"],
    ["Flees a walker coming straight at it", "about 22", "m"],
    ["Flees a walker who passes", "about 11", "m"],
    // Runtime/LowmaneHerd.cs (GrazingRange, rounds).
    ["Farthest grazing stop from bed", "up to 360", "m"],
    ["Grazing stops needed for rotation", "at least 3", "stops"],
    ["Stops rested each day during rotation", "at least 25", "%"],
    ["Stops grazing in the heat", "above 5", "°C"],
  ],
  hero: {
    src: "/lowmane-pair.webp",
    alt: "A Lowmane calf with pale spots stands beside a dark adult with a long fringe of hair.",
  },
  sections: [
    {
      // Runtime/FaunaField.cs and FaunaDung.cs (LowmaneFloor, LowmaneDung.Pat).
      heading: "Frozen dung",
      keywords: ["droppings", "heap"],
      body: "Look behind a Lowmane when it stops after feeding. At 0 °C or colder, its dung freezes. A heap lasts 30 minutes in steady cold and 10 minutes above freezing. It flattens as it fades.",
      picture: {
        src: "/lowmane-dung.webp",
        alt: "Fine fibres stick out of a dark heap of frozen Lowmane dung on blue-grey snow.",
      },
    },
    {
      heading: "Watch the brow",
      // Runtime/FaunaTuftling.cs (Heed, Want).
      body: "A grazing Lowmane sweeps its brow from side to side. Aim your hand scanner low as it dips to feed. Scans and hits follow the lowered head. It sees well past its shoulders. Walk past and you can get twice as close as you would head-on. Crouch behind it and move quietly. Look up first. A woolly Tuftling riding on its back can sound the alarm. Even in the Lowmane’s blind spot, a heavy footfall can send it running. A trike doubles the distance at which it bolts.",
      picture: {
        src: "/lowmane-brow.webp",
        alt: "A ridged plate reaches out over the Lowmane’s nose between two amber eyes.",
      },
    },
    {
      heading: "Feeding along the banks",
      body: "If the sleeping ground is empty, look farther along the slope. Check old feeding grounds again. A herd with one or two stops keeps its familiar route. With three or more, it rotates pastures and rests some for a full Lumen day. Follow a meltwater channel to find open Thawfold fans. A Lowmane bites off the outer third of each fan it eats. The tip grows back from the surviving stalk.",
      picture: {
        src: "/thawfold.webp",
        alt: "A row of pleated green fans with silver edges stands among red shoots in the snow.",
      },
    },
    {
      // Runtime/FaunaTuftlingNest.cs (Site, FeltCup).
      heading: "A ring in the snow",
      body: "No predator hunts Lowmanes on Lumen. In a storm, adults can turn outwards around the calves. Watch them spread out as the weather clears. Lowmanes can graze at night while Rime is above the horizon and bed down when it sets. Check the edge of their summer sleeping ground for a Tuftling nest of shed wool. On a warm day they stop feeding, raise their heads and stand broadside to the wind with their mouths open.",
      picture: {
        src: "/lowmane-ring.webp",
        alt: "Eight adults face out across the snow with two smaller Lowmanes in the middle.",
      },
    },
  ],
  drawing: lumenLife,
};
