// ColonyCellarer.cs (Folk) first draws the animals in 0223. Earlier builds had the model and towns.
// LifeTown.Mild in ColonyCellarer.cs. CellarerCrowd.cs (Walker, Timetable, Alarm, Step).
export default {
  name: "Cellarer",
  since: "0223",
  changed: "0230",
  related: ["ochre", "ores"],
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
      // Runtime/ColonyDuskflake.cs (Duskflakes).
      heading: "Morning and evening shifts",
      picture: {
        src: "/cellarer-evening.webp",
        alt: "A Cellarer carries a scrap beneath its round brow in the evening light.",
      },
      body: "Look among the glassy Panewort plants. In the morning, workers move from plant to plant, licking the skirts. In the evening they carry shed skins back to the holes. After sunset, watch the central chimney for a rising column of silver Duskflakes. They fly only above 12 °C and up to 45 °C, in winds of 4 m/s or less.",
    },
    {
      heading: "Three knocks",
      body: "A guard knocks three times with its brow. Workers run to the nearest hole and a round lid shuts over them. Stand still. If the sand is still mild, the lids open one by one.",
      picture: {
        src: "/cellarer-shut.webp",
        alt: "A round lid sits just below the dark rim of a hole in the sand.",
      },
    },
  ],
};
