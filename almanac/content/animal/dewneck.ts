// Runtime/LifeGarden.cs: Morning, Feed, Step, Pose and Gardens. FloraDawnflush.cs: Colour and Survey.
// Changes.txt 0188 showed the animal. FaunaField.Gardens first puts it on Ochre in 0198.
export default {
  name: "Dewneck",
  since: "0198",
  changed: "0198",
  related: ["ochre"],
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
  ],
};
