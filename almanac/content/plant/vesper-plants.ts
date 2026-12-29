// FloraLineage.cs (names, habitats), FloraGeometry.cs (heights, measured by the view vesper-plants),
// Habitat.cs (glades), PlantLine.cs (cold), FloraShy.cs (Brook Lantern Mats), Forage.cs (grazing), GroundHand.cs (felling).
// Runtime/FaunaThimbleback.cs, FloraBacksilver.cs, FloraTreading.cs.
export default {
  name: "Plants of Vesper",
  since: "0008",
  changed: "0176",
  related: ["vesper", "lumen-plants", "soil-hose"],
  summary: "Vesper’s plants range from woodland trees to ribbons of grass in the surf.",
  action:
    "Take the life detector with 3, hold right click on a plant and read its name, its age and what it needs.",
  facts: [
    ["Tidewillow, height", "about 9", "m"],
    ["Rainfern, height", "about 1 to 2", "m"],
    ["Lantern Mat, height", "about 0.3 to 0.5", "m"],
    ["Ribbon Sedge, height", "about 0.3 to 0.5", "m"],
  ],
  hero: {
    src: "/plants-meadow.webp",
    alt: "Orange Lantern Mat bulbs hang over long grass between ferns and drooping trees.",
  },
  sections: [
    {
      heading: "Tidewillow",
      body: "The only tree here. Its fronds hang from the boughs like curtains. Look for it on warm, sheltered slopes and in damp hollows. Young trees line the edges of sunny clearings. On windy ridges it grows short fronds to one side. To fell one, aim the soil hose at the trunk from within 3 m and hold the left button for a second and a half. It falls away from you. Plants grow faster in the gap. Grass returns before ferns.",
      picture: {
        src: "/plants-tidewillow.webp",
        alt: "The sun shines through the hanging fronds of a Tidewillow in front of a mountain.",
      },
    },
    {
      heading: "Rainfern",
      body: "Arched stems with leaves hanging from both sides. It needs damp soil and grows in the shade of the trees. The tallest stand in wet hollows and reach a pilot’s head.",
      picture: {
        src: "/plants-rainfern.webp",
        alt: "A Rainfern arches over wet ground with small orange bulbs around it.",
      },
    },
    {
      heading: "Lantern Mat",
      body: "Look along damp woodland edges for clusters of orange bulbs on thin stalks. The kind that grows in wet hollows, the Brook Lantern Mat, hides from footsteps, passing trikes and landing ships. It folds up, slides into the ground and shuts a lid. Stand still for a minute and it comes back. At night it stays down.",
      picture: {
        src: "/plants-lantern.webp",
        alt: "Two orange bulbs hang from bent stalks over broad leaves, a parked ship behind them.",
      },
    },
    {
      heading: "Ribbon Sedge",
      body: "Reedharts graze this grass. It bends under your boots and reaches the edge of permanently frozen ground. Watch for Thimblebacks carrying fallen blades to a nest near the ferns. Before the sand gets hot, the last one backs in and plugs the entrance with its rump.",
      picture: {
        src: "/plants-sedge.webp",
        alt: "Long blades of Ribbon Sedge seen from close to the ground.",
      },
    },
  ],
};
