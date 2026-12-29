// Runtime/FaunaThimbleback.cs: FloraField.Bank (marsh, 1.2 to 12 m above the water, under a fern),
// ThimbleNest.Provision (trips of 48 or 72 s), Safe (air 5 to 32 °C, sand under 38 °C), Pose (turns, plug),
// FaunaField.Gather (seen from 16 m). FaunaBuildThimbleback.cs: height .544 at size .18.
export default {
  name: "Thimbleback",
  since: "0175",
  changed: "0176",
  related: ["vesper", "vesper-plants"],
  summary:
    "The Thimbleback is a hand-sized animal with a ribbed, round rump that nests under ferns on Vesper’s marsh banks.",
  action:
    "Look under the ferns for a low mound of soil, then wait beside it for one to carry a yellow blade home.",
  facts: [
    ["Height", "about 10", "cm"],
    ["At a nest", "2", "adults"],
    ["A new trip starts every", "48 or 72", "seconds"],
    ["Out while the air is", "5 to 32", "°C"],
    ["Goes in before the sand reaches", "38", "°C"],
    ["Nest can be seen from", "16", "m"],
  ],
  hero: {
    src: "/thimbleback.webp",
    alt: "Two Thimblebacks with ribbed red-brown rumps stand at the mouth of their nest among yellow leaves.",
  },
  sections: [
    {
      heading: "One blade at a time",
      body: "The two take turns. One walks about a metre to a fallen blade of Ribbon Sedge, picks it up and brings it back while the other waits at the nest. They take only what has dropped, never the growing grass. You can crouch beside the path: they do not run from you.",
      picture: {
        src: "/thimbleback-sedge.webp",
        alt: "A Thimbleback walks between blades of grass with a yellow blade in its mouth.",
      },
    },
    {
      heading: "The living door",
      body: "When the sand heats up, one goes down first. The other comes home, even without a blade, dives in head first and closes the hole with its rump. Take it as a sign that the ground is getting hot. They come out again when it cools, and shut the nest the same way for the night.",
      picture: {
        src: "/thimbleback-plug.webp",
        alt: "A Thimbleback dives into the mound, only its speckled rump still above the hole.",
      },
    },
  ],
  drawing: {
    src: "/thimbleback-day.svg",
    alt: "A Thimbleback is out in the morning, shut in while the sand is hot, out again in the afternoon and shut in at night.",
    caption:
      "A day at a warm bank. Where the sand stays cool, they are out from morning to evening.",
  },
};
