// FloraLineage.cs (names, habitats), FloraGeometry.cs (heights, measured by the view vesper-plants),
// Wickwood.cs, Stovecushion.cs, Raintripe.cs, PlantLine.cs (where they stand and how they answer
// the weather), Forage.cs and docs/flight-guide.md (Lowmanes).
// Runtime/FloraField.cs (ThawfoldBed), FloraLife.cs, DuskmantleMesh.cs.
export default {
  name: "Plants of Lumen",
  since: "0119",
  changed: "0176",
  related: ["lumen", "lowmane", "vesper-plants"],
  summary:
    "Lumen’s plants live with frost and long nights, and you can read the weather from them.",
  action:
    "Find the red moss first. The other three grow around it, each on its own kind of ground.",
  facts: [
    ["Wickwood, height", "about 3", "m"],
    ["Stovecushion, height", "about 0.6", "m"],
    ["Duskmantle, height", "about 0.2", "m"],
    ["Raintripe, thickness", "about 5", "cm"],
  ],
  hero: {
    src: "/plants-duskmantle.webp",
    alt: "Red and olive Duskmantle grows along a stream under bare hills on Lumen.",
  },
  sections: [
    {
      heading: "Duskmantle",
      body: "The moss that colours whole valleys red and olive. It is thickest in wet hollows and thins out on dry ground. Deep snow hides it. Along meltwater channels look for Thawfold, a form of Duskmantle whose round fans flash silver as they fold.",
      picture: {
        src: "/plants-moss.webp",
        alt: "Pointed red shoots of Duskmantle stand close together on dark wet soil.",
      },
    },
    {
      heading: "Wickwood",
      body: "Four to eight stems on one root, in damp hollows out of the wind. At a dry noon the plumes fold up against the stems. Frozen plumes snap off. The soil hose can’t fell it, only a ship knocks it down.",
      picture: {
        src: "/plants-wickwood.webp",
        alt: "A Wickwood with several felted stems and green plumes stands on red moss.",
      },
    },
    {
      heading: "Stovecushion",
      body: "A hard, dark dome in the lee of a bank. In calm sunshine its sunny side is up to 14 °C warmer than the air. Each evening its oldest berries ripen, and they stay frozen until dawn. Lowmanes eat them when they find no Raintripe.",
      picture: {
        src: "/plants-stovecushion.webp",
        alt: "A dome of tight plum-coloured rosettes on a mossy bank.",
      },
    },
    {
      heading: "Raintripe",
      body: "A flat, dark lichen on rock, and the Lowmanes’ first choice. Its lobes lie open in rain or melting snow. When it is dry or frozen, the edges roll up and show their pale underside.",
      picture: {
        src: "/plants-raintripe.webp",
        alt: "The edges of a dark, spotted Raintripe roll up and show a pale underside.",
      },
    },
  ],
};
