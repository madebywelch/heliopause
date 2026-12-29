// Runtime/LifeNiche.cs and LowmaneHerd.cs (habitat, rounds, heat of 5 °C), Forage.cs and
// FloraLineage.cs (food), FaunaTemper.cs, FaunaSight.cs and FaunaSenses.cs (approach, Sidelong).
// Tools/Blender/fauna/lowmane.py body crest at 1.393 + 0.088 m before individual
// scaling in FaunaPopulation.cs. Editor/Shipyard.cs sets the pilot to 1.76 m.
export default {
  name: "Lowmane",
  since: "0142",
  changed: "0170",
  related: ["swift", "lumen", "lumen-plants"],
  summary: "The Lowmane is a shaggy brown grazer that lives in family herds on Lumen.",
  action:
    "From Swift’s cockpit, scan gentle slopes in cold daylight for a row of high shoulders above the snow.",
  facts: [
    ["Mean habitat temperature", "−7 to 0", "°C"],
    ["Field of view", "296", "degrees"],
    ["Notices a walker", "about 55", "m"],
    ["Flees a direct approach", "about 22", "m"],
    ["Stops grazing in the heat", "above 5", "°C"],
  ],
  hero: {
    src: "/lowmane-pair.webp",
    alt: "A Lowmane calf with pale spots stands beside a dark adult with a long fringe of hair.",
  },
  sections: [
    {
      heading: "Watch the brow",
      body: "A feeding Lowmane sweeps its broad brow from side to side. It sees well past its shoulders. Walk past it quietly instead of straight at it and it lets you come about twice as close. Even in its blind spot, a heavy footfall can send it running. A trike doubles the distance at which it bolts.",
      picture: {
        src: "/lowmane-brow.webp",
        alt: "A ridged plate reaches out over the Lowmane’s nose between two amber eyes.",
      },
    },
    {
      heading: "A ring in the snow",
      body: "No predator hunts Lowmanes on Lumen. In a storm, adults can turn outwards around the calves. Watch them spread out as the weather clears. They can graze at night while Rime is above the horizon and bed down when it sets. On a warm day they stop feeding, raise their heads and turn a flank to the wind.",
      picture: {
        src: "/lowmane-ring.webp",
        alt: "Eight adults face out across the snow with two smaller Lowmanes in the middle.",
      },
    },
  ],
  drawing: {
    src: "/lowmane.svg",
    alt: "A standing pilot is 1.76 m tall. An adult Lowmane reaches about 1.5 m at the hump. Lines lead from Raintripe and Stovecushion to the Lowmane.",
    caption:
      "Look for Raintripe lichen on rock. If the herd can’t find a bite there, it turns to Stovecushion berries. An adult’s hump comes roughly to a pilot’s chin.",
  },
};
