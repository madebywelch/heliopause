// ColonyCellarer.cs (Folk) first draws the animals in 0223. Earlier builds had the model and towns.
// LifeTown.Mild in ColonyCellarer.cs. CellarerCrowd.cs (Walker, Timetable, Alarm, Step).
export default {
  name: "Cellarer",
  since: "0223",
  changed: "0252",
  related: ["ochre", "ores", "soil-hose"],
  keywords: ["burrow", "knocking", "panewort", "lids", "Duskflakes"],
  summary: "The Cellarer is a pale, red-legged burrower that lives in towns on Ochre.",
  action: "Stop more than 25 m from the nearest hole to watch the workers cross the sand.",
  facts: [
    ["Sand temperature for work as it warms", "5 to 45", "°C"],
    ["Sand temperature for work as it cools", "12 to 45", "°C"],
    ["Footsteps trigger an alarm within", "25", "m"],
    ["Quiet before the first lid opens", "3", "min"],
    ["Time between lids opening", "6", "s"],
  ],
  hero: {
    src: "/cellarer-morning.webp",
    alt: "A Cellarer spreads its red legs on rippled sand. More pale, ridged backs dot the plain.",
  },
  sections: [
    {
      heading: "Morning and evening shifts",
      picture: {
        src: "/cellarer-evening.webp",
        alt: "A Cellarer carries a scrap beneath its round brow in the evening light.",
      },
      body: "Look among the glassy Panewort plants. In the morning, workers move from plant to plant, licking the skirts. In the evening they carry shed skins back to the holes.",
    },
    {
      // Runtime/ColonyDuskflake.cs and DuskflakeSwarm.cs (Evening, Calm, Bout).
      heading: "Duskflakes after sunset",
      body: "Watch the central chimney for a column of silver wings. Turn on your lamp and they circle it. Switch it off and follow one back to the flowers. It drinks at three or four Panewort flowers before returning to the chimney. Look while the ground is warmer than 12 °C and the wind is below 4 m/s.",
      picture: {
        src: "/duskflakes.webp",
        alt: "Silver wings stand upright as Duskflakes crowd around a white Panewort flower.",
      },
    },
    {
      heading: "Three knocks",
      body: "A guard knocks three times with its brow. Workers run to the nearest hole and a round lid shuts over them. Stand still. If the sand is still mild, the lids open one by one.",
      picture: {
        src: "/cellarer-shut.webp",
        alt: "A round lid sits just below the dark rim of a hole in the sand.",
      },
    },
    {
      // Runtime/ColonyCellarbread.cs (Garden, Loaf, town.Alive).
      heading: "Cellarbread under the chimney",
      body: "Watch for workers to confirm the town is alive. Dig beside the central chimney with the soil hose. About 1.5 to 2 m down, look for pale, lobed loaves in the sand. This fungus is Cellarbread. Workers can seal a small opening in the chimney after 10 minutes. Leave the garden itself exposed for an hour and it dies. The colony leaves at dusk.",
      picture: {
        src: "/cellarbread.webp",
        alt: "A cluster of cream and tan loaves with deep seams lies exposed in orange sand.",
      },
    },
  ],
};
