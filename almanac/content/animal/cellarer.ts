// ColonyCellarer.cs (Folk) first draws the animals in 0223. Earlier builds had the model and towns.
// LifeTown.Mild in ColonyCellarer.cs. CellarerCrowd.cs (Walker, Timetable, Alarm, Step).
// Runtime/Hands.cs (Use, PlantCase, Service, NamePair), KeeperSleep.cs (HoldPair).
export default {
  name: "Cellarer",
  since: "0223",
  changed: "0366",
  related: ["compost-bin", "drover", "dray", "home", "ochre", "ores", "soil-hose"],
  keywords: ["burrow", "knocking", "panewort", "lids", "Duskflakes"],
  summary: "The Cellarer is a pale, red-legged burrower that lives in towns on Ochre.",
  action: "Stop more than 25 m from the nearest hole to watch the workers cross the sand.",
  facts: [
    ["Sand temperature for work as it warms", "5 to 45", "°C"],
    ["Sand temperature for work as it cools", "12 to 45", "°C"],
    ["Footsteps trigger an alarm within", "25", "m"],
    ["Quiet before the first lid opens", "3", "min"],
    // Runtime/CellarerRoom.cs (Read), KeeperNursery.cs (Check).
    ["Home air pressure", "60 to 105", "kPa"],
    ["Home oxygen pressure", "6 to 22", "kPa"],
    ["Home air and sand", "22 to 28", "°C"],
    // Runtime/KeeperNursery.cs (Check), KeeperSupply.cs (Ration).
    ["Sand moisture in both beds", "10 to 25", "%"],
    ["Covered starter temperature", "25 to 30", "°C"],
    ["Covered starter moisture", "50 to 65", "%"],
    ["Panewort skins per ration", "30", "g"],
    // Runtime/KeeperTransport.cs (PlayHour, Tend, AttendFounders).
    ["Growth per starter ration", "60", "min"],
    ["Cellarbread per hour with both beds fed", "1", "g"],
    ["Crop lost at tray temperature", "38", "°C"],
    // Runtime/KeeperTransport.cs (FounderCargo.Attend, AttendFounders, FounderPrompt).
    ["Repair time on returning home", "5", "min"],
    ["Critical exposure", "2", "h"],
    ["Fatal exposure", "4", "h"],
    ["Time between lids opening", "6", "s"],
  ],
  hero: {
    src: "/cellarer-morning.webp",
    alt: "A Cellarer spreads its red legs on rippled sand. More pale, ridged backs dot the plain.",
  },
  drawing: {
    src: "/cellarer-beds.svg",
    alt: "Two sand beds share an edge in one room. A wall along that edge separates them.",
    caption:
      "Put both sand beds in one closed room. They must share a side with no wall or doorway between them.",
  },
  sections: [
    {
      // Runtime/HomeBoard.cs (Status, BedRefused), CrewHomes.cs (BedRefused), Instruments.cs (StripRow), CellarerRoom.cs (Read), KeeperNursery.cs (Preview, Measure), KeeperSupply.cs (Catch, Stock), FloraStarterTray.cs (Advance, Prompt).
      heading: "Check a pair’s sand beds at home",
      keywords: ["Habitat", "Starter moisture", "Join two sand beds", "wick", "tray moisture"],
      body: "Stow the Builder and aim at the entrance bed. The bed and wake prompt use your chosen temperature units. The first line shows sand and covered tray readings. The second shows rainwater, skins and the full nursery warning. For low Starter moisture, point at the tray bed and press E to restart its wick. Let the reading climb to 58%. On Vesper, rain above freezing supplies drinking water. Press F at the entrance bed to reserve or return skins. Guests see the same warnings as the host. To reserve a ration, put 30 g of Panewort skins in home lockers. To return it, make room in a locker. If the bed changed, check it again.",
      picture: {
        src: "/home-habitat-beds.webp",
        alt: "The pale bed in front holds sand. The dark peat bed by the windows cannot serve as the second sand bed.",
      },
    },
    {
      heading: "Morning and evening shifts",
      picture: {
        src: "/cellarer-evening.webp",
        alt: "A Cellarer carries a scrap beneath its round brow in the evening light.",
      },
      body: "Look among the glassy Panewort plants. In the morning, workers move from plant to plant, licking the skirts. In the evening they carry shed skins back to the holes.",
    },
    {
      // Runtime/ColonyTray.cs (TrayTarget), CrewTrays.cs, KeeperTray.cs (Windrow, Change, Exchange, AimTray), CellarerAudio.cs (TapTray).
      heading: "Leave a tray of Panewort skins",
      body: "With empty hands, aim at the loose skins beside a burrow. Press E to gather 15 skins. Aim at the hole and press E to fold one aluminium into a tray. Each town takes one tray. On a local crew server, everyone shares it. Listen for a soft tap when you set it down or lift it. Press E at the tray to add one skin at a time until it reads Full. Before claiming a pair, you can recover the metal and remaining skins. At “Take tray”, press F if you can still add skins, otherwise E.",
      picture: {
        src: "/cellarer-tray.webp",
        alt: "Three yellow skins lie in a shallow metal tray to the left of a Cellarer and its burrow.",
      },
    },
    {
      // Runtime/KeeperTray.cs (Full), KeeperFounders.cs (Founders), FloraPanewortField.cs (PaneRain).
      heading: "Feed two visitors",
      keywords: ["Leave a skin", "Stay still nearby before rain"],
      body: "Before rain, fill the tray with three skins. Stand still within 2 m and wait for the lid to open. Two young Cellarers visit one at a time. Each feeds for 6 seconds and takes one skin. Watch the count reach 2/2 and leave the last skin for their departure. A guest can also stand watch and claim the pair.",
      picture: {
        src: "/cellarer-founders.webp",
        alt: "A third Cellarer faces the open burrow as the pair returns for the last skin.",
      },
    },
    {
      // Runtime/KeeperFounders.cs (ReachFounders, KeepFounders), KeeperSleep.cs (HoldPair), ColonyTray.cs.
      heading: "Claim a departing pair",
      keywords: ["Wait close and still at dusk after rain", "covered starter"],
      body: "Return at a later dusk after rain. Let both reach the last skin. Stand still within 1 m of each with both in sight and aim at the tray. At “Claim both Cellarers”, hold E or Square for 2 seconds. Both stay awake at the tray. Miss their departure without claiming them and you’ll need to feed a new pair. For a longer trip, release the button and aim at the tray again. In a crew, the host takes this step. Hold E or Square again at the cold sleep prompt. A white case replaces the tray. It holds both Cellarers, their covered starter and nuts.",
      picture: {
        src: "/cellarer-bed.webp",
        alt: "A sealed white case with a metal rim stands beside the burrow where the tray was.",
      },
    },
    {
      // Runtime/KeeperFounders.cs (LocalFounders), KeeperTransport.cs (FounderPrompt, ChangeSleep).
      heading: "Settle nearby Cellarers awake",
      keywords: ["without cold sleep", "nearby tray"],
      body: "On Ochre, prepare two adjoining sand beds with the entrance bed within 16 m of the tray. Leave the claimed pair awake with the last skin. Inside the home, aim at the empty entrance bed and press N or D-pad left. In a crew, the host does this. Clear any nursery warning and try again. The nearest eligible pair takes the last skin and brings the starter to the beds. The tray stays by the burrow.",
      picture: {
        src: "/0306-dig.webp",
        alt: "A newly settled Cellarer digs into the sand at the foot of a ramp.",
      },
    },
    {
      // Runtime/KeeperTray.cs (AimTray), KeeperTransport.cs (DroverIssue, StowFounders, MoveFounders).
      heading: "Load the sealed pair",
      keywords: ["Free both Drover straps", "Unload sealed pair", "cold sleep"],
      body: "Park the empty Drover at least 25 m from every burrow opening. Walk back to the white case, staying within 60 m of the Drover. Make room in your pack for the tray and skins. Press E at the case to load both Cellarers. Look through the window behind the seat. The two sleepers face opposite ends of the case. In a crew, the host moves the case.",
      picture: {
        src: "/0403-case-window.webp",
        alt: "Orange straps hold the case to the Drover. Two pale backs lie side by side under the glass.",
      },
    },
    {
      // Runtime/KeeperTransport.cs (FounderCargo, MoveFounders), KeeperCase.cs (Status),
      // KeeperBed.cs (Show, Charge), VehicleBed.cs and TrikeFilling.cs. A full 320 Wh reserve supplies 40 W for eight hours.
      // Runtime/KeeperTransport.cs (MeterBed), VesselAudio.cs (ReserveWarning).
      heading: "Recharge the sealed bed in Dray",
      keywords: ["Lead", "Reserve", "Connect power to recover"],
      body: "Check the green bar on the case. Two clicks and a flashing amber bar mean 1 hour left. Three low knocks and a red bar mean 15 minutes. Guests see a dark gauge. Park near a hose reel in Dray’s hold. Aim at the bed and press R to connect. Check the watts beside “Lead”. The bed draws 40 W. Power above that refills the eight-hour reserve, even when the Drover’s cells are full. Press R again to disconnect. At home, park within 60 m, empty your hands and press R at a sand bed. Look down through the window on the sand bed to check both sleepers. Use R again while the pair sleeps to reload it.",
      picture: {
        src: "/0403-case-low.webp",
        alt: "A short red bar on the case warns of low power. Orange straps hold the case behind the seat.",
      },
    },
    {
      // Runtime/HomeBoard.cs (StartTags, Handle), KeeperTransport.cs (TendFounders, AttendFounders).
      heading: "Name both Cellarers",
      body: "Inside the home, point at the sand bed holding the case. In a crew, the host does this. Press J or choose “Name Cellarers” from the controller menu. Type up to 20 characters for A and press Enter. Name B and press Enter to save both names. Esc cancels both.",
      picture: {
        src: "/0403-case-home.webp",
        alt: "Sunlight falls across the case on the sand bed. A pale back shows through the window above the green bar.",
      },
    },
    {
      // Runtime/KeeperTransport.cs (InspectFounders, ChangeSleep, FounderPrompt, DrawFounders).
      heading: "Wake both Cellarers",
      keywords: ["Sealed pair", "Cold sleep"],
      body: "Inside the home, aim at the sand bed holding the case. Clear any nursery warning. When “Wake Cellarers” appears, hold N or D-pad left for 2 seconds. The lid opens and the Cellarers walk down opposite ramps into the sand, one just behind the other. In a crew, only the host can wake them or put them back to sleep.",
      picture: {
        src: "/0306-ramp.webp",
        alt: "Two Cellarers descend the striped ramps on opposite sides of the open case.",
      },
    },
    {
      // Runtime/KeeperTransport.cs (DrawFounders, DugSand, RestoreCases, AttendFounders),
      // CellarerRoom.cs (Ceiling), KeeperTransport.cs (Shelter), CellarerAudio.cs (Call).
      heading: "Watch for two burrows",
      keywords: ["digging", "warm sand", "Suffering", "Sheltering", "Recovering"],
      body: "Each Cellarer rakes the warm sand with its front legs. Look for two raised rims, one on each side of the open case. If you reload a save with the pair awake, the burrows are already there. Above 28 °C room temperature, both dive under the sand. Listen for five knocks from alternating lids. Cool the room to 22 to 28 °C. If the bed says “Suffering”, hold N or D-pad left for cold sleep. Exposure pauses in cold sleep, while you’re away or while the pair shelters. In good conditions, the awake pair recovers one minute per minute you stay home.",
      picture: {
        src: "/0306-dig.webp",
        alt: "A Cellarer digs a hole in the sand just beyond the foot of the ramp.",
      },
    },
    {
      // Runtime/KeeperSupply.cs (FeedStarter), KeeperTransport.cs (AttendFounders, FounderPrompt).
      heading: "Feed the Cellarbread starter",
      keywords: ["Starter fed", "Starter paused", "Cellarbread overheated", "shed Panewort skins"],
      body: "When the nursery is ready, the awake pair mixes 30 g of shed Panewort skins into the starter. Check “Starter fed” at the bed for time left. One ration lasts an hour of growth at home. The clock stops while you’re away, the pair sleeps or the nursery needs attention. You can reserve the next ration while the first grows. At 38 °C the tray loses its crop. Cool it to 25 to 30 °C and supply fresh skins.",
      picture: {
        src: "/home-habitat-warm.webp",
        alt: "A wall heater glows beside a thermometer in a sand bed room.",
      },
    },
    {
      // Runtime/KeeperSupply.cs (Stock, FeedYoung), KeeperTransport.cs (Tend, FounderPrompt).
      heading: "Raise a third adult",
      keywords: ["Stock skins on second bed", "Room for 1 young", "Brood", "Sealed family"],
      body: "Before waking the pair, put 60 g of Panewort skins in the lockers. Press F at each empty sand bed to reserve 30 g there. The pair uses 30 g from the entrance bed for the starter and 15 g from the second bed for the young. Stay home and watch “Brood” rise while both rations last. After an hour of growth, “Young below” appears. Keep both beds supplied for another 10 hours of growth. Look for “3 adults” and the third Cellarer on the sand.",
      picture: {
        src: "/home-habitat-beds.webp",
        alt: "A pale sand bed in front of a darker peat bed. Only sand beds can hold the two rations.",
      },
    },
    {
      // Runtime/KeeperTransport.cs (FounderCargo.Tend, BreadMinutes, FounderPrompt, MoveFounders, BreadResult), CrewHomes.cs, HomeYard.cs (AtBed), Substance.cs (Cellarbread).
      heading: "Take Cellarbread at home",
      body: "Stay home with the pair awake and both beds fed. Check the entrance bed for “Cellarbread in 60 min”. If the countdown pauses, check the second bed for skins and clear any nursery warning. Guests and hosts share one portion. Inside the home, empty your hands and aim at the entrance bed. At “Take Cellarbread”, press R or D-pad right. Look for “Took 1 Cellarbread”. If someone got there first, you’ll see “No surplus Cellarbread yet”. The next hour starts when you take the portion. Save five for the compost bin.",
      picture: {
        src: "/0356-bread.webp",
        alt: "Three adult Cellarers surround the open case. A pale portion of Cellarbread lies beside the nearest one.",
      },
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
      // Runtime/CellarerCrowd.cs (Nearest, Shelter, Step). Heat kills after 900 s.
      heading: "Three quick knocks at your footsteps",
      keywords: ["blocked burrow", "shade"],
      body: "A guard knocks three times with its brow. Workers run to the nearest clear hole and the lid shuts. Stand still and the lids reopen in mild weather. Block every entrance and stranded workers seek shade. After 15 minutes in direct sun on sand hotter than 60 °C, they die. Clear one hole so they can get underground.",
      picture: {
        src: "/cellarer-shut.webp",
        alt: "A round lid sits just below the dark rim of a hole in the sand.",
      },
    },
    {
      // Runtime/CellarerCrowd.cs (Step), CellarerAudio.cs (Call, TickGrit), ColonyCellarer.cs.
      heading: "Five slow knocks under sealed sand",
      keywords: ["heat warning", "ore-coloured grit", "ticking"],
      body: "When the sand will reach 60 °C within the hour, listen for five slow knocks around the town. Each lid lifts a little at the blow but stays sealed. For a quieter sound, walk within 8 m of the central chimney. Where there’s ore below, three grains tick against the rim every 30 seconds and roll down the sides.",
      picture: {
        src: "/cellarer-grit.webp",
        alt: "Blue-grey titanium grit dots the sandy chimney. Round sealed lids surround it.",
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
