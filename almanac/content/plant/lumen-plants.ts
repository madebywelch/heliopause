// Runtime/Forage.cs (OpenFan, FanBase and regrowth).
// FloraLineage.cs (names, habitats), FloraGeometry.cs (heights, measured by the view vesper-plants),
// Wickwood.cs, Stovecushion.cs, Raintripe.cs, PlantLine.cs (where they stand and how they answer
// the weather), Forage.cs and docs/flight-guide.md (Lowmanes).
// Runtime/FloraField.cs (ThawfoldBed), FloraLife.cs (FanThaw, shut between 1.5 and 0 °C), DuskmantleMesh.cs.
export default {
  name: "Plants of Lumen",
  keywords: ["flora", "red moss"],
  since: "0119",
  changed: "0193",
  related: ["lumen", "lowmane", "vesper-plants"],
  summary:
    "Lumen’s plants live with frost and long nights, and you can read the weather from them.",
  action:
    "Follow the red moss along a meltwater channel. Look between the banks for green Thawfold fans that fold shut to show silver backs.",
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
      body: "The moss that colours whole valleys red and olive. It is thickest in wet hollows and thins out on dry ground. Deep snow hides it. Two strips of red shoots mark the banks of a meltwater channel.",
      picture: {
        src: "/plants-moss.webp",
        alt: "Pointed red shoots of Duskmantle stand close together on dark wet soil.",
      },
    },
    {
      heading: "Thawfold",
      body: "This form of Duskmantle grows along the channel floor. As the air cools towards freezing, its green fans fold shut one after another, from the cold end of the row to the mild one, and show their silver backs. Lowmanes nibble the edge of an open fan and leave it up to a third shorter. Look for short fans where a herd has fed. They grow back.",
      picture: {
        src: "/thawfold-pleats.webp",
        alt: "A row of shut silver fans with dark pleats stands among red shoots in the snow at low sun.",
      },
    },
    {
      // Runtime/WickwoodStem.cs (WickCount), WickwoodContact.cs (OnlyHullFellsTrees).
      heading: "Wickwood",
      body: "Four to eight stems on one root, in damp hollows out of the wind. At a dry noon the plumes fold up against the stems. Frozen plumes snap off. Only a ship can knock it down.",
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
      body: "A flat, dark lichen on rock. Lowmanes turn to it when they find no open Thawfold. Its lobes lie open in rain or melting snow. When it is dry or frozen, the edges roll up and show their pale underside.",
      picture: {
        src: "/plants-raintripe.webp",
        alt: "The edges of a dark, spotted Raintripe roll up and show a pale underside.",
      },
    },
  ],
};
