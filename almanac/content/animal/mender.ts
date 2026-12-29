// Runtime/LifeMender.cs, Watch: a family of 20 in eight lanes, 0.32 m/s, 4 to 9 m of path that starts 1 m from the
// middle of the tower, a load of 116 s at most, sun up and whole, warmer than -30 °C, wind under 2 m/s.
// LifeTide.cs, Dying and Recall: they turn when the draught falls below 28% of its best.
// FaunaBuildMender.cs: body 2 x 0.225 m long, feet 2 x 0.45 m apart. Nothing in Watch asks for a pilot or a ship.
// LifeDetector.cs lists FaunaField, Marine and Hearths, and Menders are in none of them.
export default {
  name: "Mender",
  since: "0181",
  changed: "0181",
  keywords: ["spider", "crab", "bug", "insect", "six legs", "ice tower", "breathstack"],
  related: ["rime"],
  summary:
    "The Mender is a six-legged animal with a frosted back that lives in the ice towers of Rime.",
  action:
    "By day, walk up to a tower with fog streaming from its top and watch the workers at its foot.",
  facts: [
    ["Body length", "about 45", "cm"],
    ["Width across the legs", "about 90", "cm"],
    ["Family in one tower", "20", "animals"],
    ["Outside at once", "up to 8", "animals"],
    ["Walking speed", "0.32", "m/s"],
    ["Comes out in wind", "under 2", "m/s"],
    ["Comes out in air warmer than", "−30", "°C"],
  ],
  hero: {
    src: "/mender.webp",
    alt: "Grey six-legged Menders spread out over the snow from the door of a tall, knobbly tower of ice.",
  },
  sections: [
    {
      heading: "Two spades in front",
      body: "Look for a pale, shaggy back between high, thin knees. The front pair of legs ends in broad spades. With them a Mender scrapes up a ball of frost, white with a rust-red patch, and holds it against its body on the way home.",
      picture: {
        src: "/mender-load.webp",
        alt: "A Mender with a shaggy white back holds a ball of frost between its two spade-shaped front feet.",
      },
    },
    {
      heading: "Home before the tide turns",
      body: "Workers stay within about 10 m of the tower and bring in a load in under two minutes. When the fog at the top thins, all of them turn for the door at once. They pay no attention to you, so you can stand among them. The wildlife scanner does not show them.",
      picture: {
        src: "/mender-home.webp",
        alt: "Five Menders carry balls of frost across the snow to the open door of their tower.",
      },
    },
    {
      heading: "A door of frost",
      body: "With nobody outside, a plug of frost shuts the door. It stays shut at night, in wind, in hard cold, during an eclipse and while the tower draws air in. The rust-red lumps beside it tell you that a family lives there.",
      picture: {
        src: "/mender-door.webp",
        alt: "A smooth white plug fills the door of an ice tower, with white and rust-red lumps on both sides.",
      },
    },
  ],
  drawing: {
    src: "/mender-tide.svg",
    alt: "A tower breathes out, then in. Menders are outside while it breathes out strongly, turn home as the fog thins and stay behind a shut door while it breathes in.",
    caption:
      "The tide in the buried lake pushes air out through the towers at one end and draws it in at the other. Then the ends swap.",
  },
};
