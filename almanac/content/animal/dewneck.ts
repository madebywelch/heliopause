// Runtime/LifeGarden.cs: Morning, Feed, Step, Pose and Gardens. FloraDawnflush.cs: Colour and Survey.
// Changes.txt 0188 showed the animal. FaunaField.Gardens first puts it on Ochre in 0198.
export default {
  name: "Dewneck",
  since: "0198",
  changed: "0391",
  related: ["creative", "ochre"],
  keywords: ["worm", "snake", "red sand", "dawnflush"],
  summary: "The Dewneck is a burrowing animal that grazes the red rims of salt pans on Ochre.",
  action:
    "In the morning, stop 12 to 16 m from a curved neck to watch it feed without sending it underground.",
  facts: [
    ["Air temperature as the ground warms", "at least 5", "°C"],
    ["Reacts to a step nearer than", "12", "m"],
    ["Speed of the wave", "2", "m/s"],
    ["Hidden after the last step", "180 to 220", "s"],
    ["Time to rise", "20 to 40", "s"],
  ],
  hero: {
    src: "/dewneck-garden-morning.webp",
    alt: "Several hooked necks cast long shadows across a wine-red patch on a flat plain.",
  },
  sections: [
    {
      heading: "A long lick",
      body: "After sunrise, look for damp ground turning wine red as it thaws. A Dewneck bends its striped neck down and sweeps a red tip over the ground. One lick out and back takes nine minutes. The neck spends most of the next 18 minutes upright.",
      picture: {
        src: "/dewneck-lick.webp",
        alt: "A pale neck with brown rings arches out of the ground and stretches across the pebbles to a wide red tip.",
      },
    },
    {
      heading: "One step",
      body: "Step closer. The nearest necks slip under first. A Dewneck 10 m away starts to sink five seconds after your step. Stand still for four minutes to see the first ones rise again while the rim is still red.",
      picture: {
        src: "/dewneck-garden-wave.webp",
        alt: "The nearest Dewneck has vanished and one on the right is sinking. Necks farther across the red patch still stand.",
      },
    },
    {
      // Runtime/FaunaPlacement.cs (FeedingGround, AimedFeedingSite), FloraDawnflush.cs (Survey).
      heading: "Place a Dewneck colony in Creative",
      keywords: ["Aim at unoccupied Dawnflush on a salt pan rim", "Colony already placed here"],
      body: "Press F4, open Animals and choose Dewneck colony. Select Aim to place and point at a gap in the red Dawnflush between burrows. Click when the prompt gives a viewing distance. Back away 12 to 16 m and watch for necks rising as the morning warms to 5 °C. Aim at an added Dewneck and press X to remove the whole colony.",
      picture: {
        src: "/0391-dawnflush.webp",
        alt: "Curved Dewneck heads rise from a patch of red Dawnflush with open ground between them.",
      },
    },
  ],
};
