// Runtime/FaunaThimbleback.cs: FloraField.Bank (marsh, 1.2 to 12 m above the water, under a fern),
// ThimbleNest.Provision (trips of 48 or 72 s), Safe (air 5 to 32 °C, sand under 38 °C), Pose (turns, plug),
// Alarm: Reach, CallRange, Spots, PosePair, Departure and Prowled (SurveyRange). The bite: FaunaHunt.cs, ResolveHunts. Crew: CrewWildlife.cs.
// FaunaField.Gather (seen from 16 m). FaunaBuildThimbleback.cs: height .544 at size .18.
export default {
  name: "Thimbleback",
  keywords: ["marsh animal"],
  since: "0175",
  changed: "0389",
  related: ["vesper", "creative", "vesper-plants", "riftstalker", "compost-bin"],
  summary:
    "The Thimbleback is a hand-sized animal with a ribbed, round rump that nests under ferns on Vesper’s marsh banks.",
  action:
    "Look under the ferns for a low mound of soil, then stand back and wait for one to carry a yellow blade home.",
  facts: [
    ["Height", "about 10", "cm"],
    ["At a nest", "2", "adults"],
    ["Time between trips", "48 or 72", "seconds"],
    ["Out while the air is", "5 to 32", "°C"],
    ["Goes in before the sand reaches", "38", "°C"],
    ["Spots a running Riftstalker within", "12", "m"],
    // Runtime/KeeperWake.cs (AttendPair), KeeperSleep.cs (Limit).
    ["Exposure until critical", "2", "hours"],
    ["Exposure until both die", "4", "hours"],
    // Runtime/KeeperSleep.cs (Feed, FeedingTime), KeeperWake.cs (AttendPair), FaunaDung.cs (Grams).
    ["Pellets per pair", "5", "g every 2 hours"],
    ["Keeper must be within", "16", "m"],
    ["Nest can be seen from", "16", "m"],
  ],
  hero: {
    src: "/thimbleback.webp",
    alt: "Two Thimblebacks with ribbed red-brown rumps stand at the mouth of their nest among yellow leaves.",
  },
  sections: [
    {
      // Runtime/CreativePlacement.cs and FaunaPlacement.cs (ShoreHabitat), FaunaThimbleback.cs (ShoreFern).
      heading: "Place a nest in Creative",
      body: "On Vesper, press F4 and choose Animals, then Thimbleback nest. Select Aim to place and point at a wet marsh fern near Ribbon Sedge within 15 m. If another pair lives there, move farther along the bank. Click at “Ready to place”.",
      picture: {
        src: "/0356-sedge.webp",
        alt: "Ribbon Sedge grows in narrow tufts along the edge of a gravel bank.",
      },
    },
    {
      heading: "One blade at a time",
      body: "The two take turns. One walks about a metre to a fallen blade of Ribbon Sedge, picks it up and brings it back while the other waits at the nest. They take only what has dropped, never the growing grass. If either spots you, both dive for cover. Crouch and keep still. They can hear you moving within 3 m upright or 1 m crouched.",
      picture: {
        src: "/thimbleback-sedge.webp",
        alt: "A Thimbleback walks between blades of grass with a yellow blade in its mouth.",
      },
    },
    {
      // Runtime/KeeperSleep.cs (AtLip, HoldPair, Claim, Left, Tick), Expedition.cs and FloraTreading.cs.
      heading: "Claim a pair at the nest",
      keywords: ["young in the nest", "wait behind both", "carry a pair"],
      body: "With empty hands, crouch behind both adults within 1.5 m of each. Aim between them and wait for both to settle. If there are young in the nest, the adults stay with them. At “Claim both Thimblebacks”, hold E or Square for 2 seconds. Both stay awake at the nest. If you leave the crew and rejoin while they’re awake, you’re still their keeper. For a longer move, release the button, aim at the nest and hold again at “Rewrap both”. Check the case window for both sleepers. They stay asleep when you reload. The crew can keep one pair or one Foldray family at a time. If a guest leaves with the case, the host takes it. On a local crew server, it goes to the first available pilot instead.",
      picture: {
        src: "/0338-sleepers.webp",
        alt: "Two sleeping Thimblebacks face opposite ways behind the case window in sunlight.",
      },
    },
    {
      // Runtime/KeeperWake.cs (AimKept, MeasureBank).
      heading: "Move both awake",
      keywords: ["Cannot settle here", "without cold sleep"],
      body: "Release the button after claiming the pair. Stand within 1.5 m of both the nest and the new spot. Aim away from the nest at a gentle slope under a wet fern near Ribbon Sedge. At “Move both awake to this bank”, hold E. If you see “Cannot settle here”, check the reason and try another spot.",
      picture: {
        src: "/plants-rainfern.webp",
        alt: "Long fern fronds arch over a grassy bank.",
      },
    },
    {
      // Runtime/KeeperSleep.cs (CaseBusy, Left), CrewPlants.cs and FloraPasture.cs (AcceptSedge).
      heading: "Who can carry Ribbon Sedge?",
      body: "While the pair sleeps in the hand case, the keeper and host can’t lift sedge or pick up a plant case. Another guest can. Wake the pair to free your hands.",
      picture: {
        src: "/sedge-case.webp",
        alt: "Ribbon Sedge and its root ball show through the case window.",
      },
    },
    {
      // Runtime/KeeperWake.cs (MeasureBank, AimKept, AttendPair, Exposure), KeeperSleep.cs (Limit).
      heading: "Wake both on a marsh bank",
      keywords: ["rewrap both", "dry bank", "Fern water", "Suffering"],
      body: "On Vesper, aim at gently sloping ground under a wet fern near Ribbon Sedge. Get within 1.5 m. Look for Good bank and hold E to wake both. If you see Suffering, aim at the nest and hold E to rewrap both. Try a wetter spot for low Fern water. Exposure pauses in the case or while you’re away. A good bank reverses it. If both die of exposure, you can use the case for another pair.",
      picture: {
        src: "/thimbleback-wake.webp",
        alt: "Two newly awake Thimblebacks face out through the grass under a fern.",
      },
    },
    {
      // Runtime/KeeperWake.cs (AimKept, AttendPair), KeeperSleep.cs (Feed), FaunaDung.cs (AimDung, TakePat).
      heading: "Collect pellets for compost",
      keywords: ["Stay nearby for pellets", "fresh pellets", "dry pellets"],
      body: "Aim at the nest to see how many minutes are left under “Stay nearby for pellets”. Time counts only while the pair is awake on a good bank and their keeper is outside within 16 m. You can leave and come back without losing progress. After 2 hours of feeding, look for 5 g of pellets 45 cm in front of the pair. With empty hands, aim at the pile and press E. The pellets go into your pack as dung.",
      picture: {
        src: "/0369-pellets.webp",
        alt: "Thimblebacks among the sedge. The diagram shows a 5 g pile of pellets 45 cm ahead of the pair.",
      },
    },
    {
      heading: "One calls, both run",
      body: "A Riftstalker hunts them. The first to see her lifts its head and gives a short, high call. A moment later both run for the hole. You hear the call only within about 7 m. Look up to spot her.",
      picture: {
        src: "/thimbleback-alarm.webp",
        alt: "A Thimbleback with its head up and its mouth open calls beside the nest, its mate behind it.",
      },
    },
    {
      heading: "When the burrow stays quiet",
      body: "They can spot her from up to 12 m away at a run or 7 m at a standstill. If the warning comes late, she swallows one whole and the other stays at the nest. Your crew sees the same escape. After an alarm, the pair skip each trip while a Riftstalker prowls less than 14 m from the burrow. They can come out on the next trip if she leaves, rests, feeds or drags prey away.",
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
      "A warm day without a hunter. Where the sand stays cool, they are out from morning to evening.",
  },
};
