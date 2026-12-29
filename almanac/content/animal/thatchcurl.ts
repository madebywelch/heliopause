// Runtime/HearthThatchcurl.cs: Thatchcurls (mean 6 to 10 °C, nights above freezing, damp moss, litter, three to a ring),
// Thatchcurl (the round of 32 s, height of the sun, eclipse), DrawThatchcurls (20 m from the middle of the ring).
// HearthRelics.cs and HearthRange.cs, Relic: the rings, and that digging or a crater ends one.
// HearthThatchcurl.cs: DrawThatchcurls sets the four scanner labels in ThatchcurlActivity.
// Runtime/LifeDetector.cs: Sweep names visible HearthField.ScanCount contacts within IdentificationRange (64 m).
// Models/Resources/Thatchcurl.bytes, level 0: body 12.0 x 7.5 cm, strip 19.5 x 11.9 cm.
export default {
  name: "Thatchcurl",
  since: "0178",
  changed: "0183",
  keywords: ["walking straw", "moving grass", "peat ring", "bug", "insect"],
  related: ["hearthkeeper", "lumen"],
  summary:
    "The Thatchcurl is a palm-sized, armoured animal that carries a strip of old thatch on its back on Lumen.",
  action:
    "Find a flat peat ring that Hearthkeepers have left, stand still at its edge and watch for a tuft of straw that walks.",
  facts: [
    ["Body length", "12", "cm"],
    ["Strip of thatch", "about 20 by 12", "cm"],
    ["On one ring", "up to 3", "animals"],
    ["Mean habitat temperature", "6 to 10", "°C"],
    ["Out while the sun stands", "12 to 57", "degrees high"],
    ["Seen from the middle of the ring", "up to 20", "m"],
  ],
  hero: {
    src: "/thatchcurl.webp",
    alt: "Purple armour plates and two amber combs reach out from under a mat of pale straw among small plants.",
  },
  sections: [
    {
      heading: "Two amber combs",
      body: "It walks one small circle and stops. Then the combs go up and scrape fungus from the wet underside of the strip, left and right in turn. The roof is also the larder.",
      picture: {
        src: "/thatchcurl-scrape.webp",
        alt: "Seen from the front, a Thatchcurl raises one amber comb to the roof of straw above its head.",
      },
    },
    {
      heading: "Where to look",
      body: "Old rings lie 34 to 54 m from a living mound: bare brown peat with a bright green rim, about 13 m across. Only mild, damp rings where the night stays above freezing have Thatchcurls. Get within 20 m of the ring’s centre for Thatchcurls to appear. Run a wildlife sweep. The scanner names each visible Thatchcurl within 64 m and shows its activity as WALKING, SCRAPING, AT EASE or UNDER THATCH. Dig into a ring and its Thatchcurls are gone.",
      picture: {
        src: "/thatchcurl-ring.webp",
        alt: "A brown ring of peat with a green rim. Two pale tufts of straw on it are Thatchcurls.",
      },
    },
    {
      heading: "Just a heap of straw",
      body: "When the sun is low or very high, at night and during an eclipse it stays under its strip. It does not react to you, so you can crouch right beside it. If a tuft on the peat lies still, wait half a minute before you walk on.",
      picture: {
        src: "/thatchcurl-hide.webp",
        alt: "The front of the straw mat hangs down to the ground and nothing of the animal shows.",
      },
    },
  ],
  drawing: {
    src: "/thatchcurl.svg",
    alt: "A Thatchcurl is 12 cm long under a strip of 20 cm. In one round of 32 seconds it gets up, walks for 18, scrapes for 7 and hides again.",
    caption:
      "Its size against a ruler, and one round of 32 seconds. Each animal on a ring starts at its own moment.",
  },
};
