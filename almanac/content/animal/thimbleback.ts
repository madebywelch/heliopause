// Runtime/FaunaThimbleback.cs: FloraField.Bank (marsh, 1.2 to 12 m above the water, under a fern),
// ThimbleNest.Provision (trips of 48 or 72 s), Safe (air 5 to 32 °C, sand under 38 °C), Pose (turns, plug),
// Alarm: Reach, CallRange, Spots and PosePair. The bite: FaunaHunt.cs, ResolveHunts. Crew: CrewWildlife.cs.
// FaunaField.Gather (seen from 16 m). FaunaBuildThimbleback.cs: height .544 at size .18.
export default {
  name: "Thimbleback",
  since: "0175",
  changed: "0185",
  related: ["vesper", "vesper-plants", "riftstalker"],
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
    ["Spots a running Riftstalker within", "12", "m"],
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
      heading: "One calls, both run",
      body: "A Riftstalker hunts them. The first to see her lifts its head and gives a short, high call. A moment later both run for the hole. You hear the call only within about 7 m. If you do, look up: she is near.",
      picture: {
        src: "/thimbleback-alarm.webp",
        alt: "A Thimbleback with its head up and its mouth open calls beside the nest, its mate behind it.",
      },
    },
    {
      heading: "In time or too late",
      body: "Movement gives her away. They spot her running from up to 12 m, but standing still only within 7. If the warning comes late, she swallows one whole and the other stays at the nest. Friends in your crew see the same escape.",
      picture: {
        src: "/thimbleback-hunt.webp",
        alt: "A Riftstalker leaps with open jaws over the grass and ferns of a marsh bank.",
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
