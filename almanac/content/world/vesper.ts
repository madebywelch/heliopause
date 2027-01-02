// Shore/Basalt.shader, Shore/Regional.hlsl (WindScour), Shaders/CloudRay.hlsl (CloudGlow).
import { facts } from "../../lib/source";
// Facts: lib/source.ts names the file of the game behind each. JourneyStart.cs (stock).
// Glades: Habitat.cs (glade, youth). Cloud banks near the first landing: Synoptic.cs, some 45 km wide.
// Visor: OutsideAir.cs, Squall.cs and WorldAtmosphere.cs. Cold: WorldClimate.cs.
// Vesper predates numbered releases. 0008 is the first numbered Standalone build in git.
// Runtime/RiverFalls.cs (steps), WeatherFog.cs (Valley), BinarySystem.cs (GravityAt, ExtraGravity), Ore.cs.
// Storm sound on foot: StormAudio.cs (Walk).
// Shore/Regional.hlsl (WindCrust), Runtime/SnowField.cs, FloraBacksilver.cs, Backsilver.cs.
export default {
  name: "Vesper",
  keywords: [
    "worlds",
    "planets",
    "starting planet",
    "first planet",
    "cave",
    "continents",
    "Orra",
    "Selai",
    "Numa",
    "Ivalo",
  ],
  order: 2,
  since: "0008",
  changed: "0553",
  related: ["vesper-plants", "liquids", "system", "ochre", "lumen", "rime"],
  summary:
    "Vesper is a green planet with four continents. You first land on Orra. The other three are Selai, Numa and Ivalo.",
  action:
    "Follow the red stones across the valley to find iron for your first steel. On a new journey, Vesper’s gravity is close to Earth’s. If a jump falls short, cut a ramp with Dig.",
  // Runtime/OceanWorld.cs (CINDER) and WorldShape.cs (Parent 0). 5.60e10 / 400,000².
  facts: [...facts("vesper"), ["Surface gravity on Vesper’s moon Cinder", "0.35", "m/s²"]],
  hero: {
    src: "/ridge.webp",
    alt: "Sunlight breaks through the clouds over a valley of drooping trees on Vesper.",
  },
  sections: [
    {
      // Runtime/WeatherFog.cs (Valley).
      heading: "Morning fog",
      body: "At dawn, fog can fill a valley while the ridges above it stay clear. Watch from higher ground as the fog lifts.",
      picture: {
        src: "/0552-fog.webp",
        alt: "Sunlight breaks through dark clouds above a bank of fog on Vesper’s valley floor.",
      },
    },
    {
      // Runtime/RiverAudio.cs (ListenRiver, Screen), Soundscape.cs.
      heading: "Listen from the bank",
      keywords: ["river", "waterfall"],
      body: "On steep stretches, some rivers fall over three basalt ledges. Listen for running water up to 68 m away and waterfalls up to 120 m away. A ridge between you and the water muffles the sound. Step onto the bank and turn to locate the drop.",
      picture: {
        src: "/0499-bank.webp",
        alt: "Sunlight catches ripples beside a grassy riverbank on Vesper.",
      },
    },
    {
      // Shore/SeaState.hlsl (ShoreWave), Shore/Strand.hlsl (CrestDrop, SurfFoam).
      heading: "Foam along the shore",
      keywords: ["surf", "waves", "beach"],
      body: "From Swift, look for a strip of wet sand beside the pale shallows. Watch the foam as waves break. Small waves leave short white trails close to shore. Larger waves start breaking farther out. Where the seabed drops away, the white line breaks into wisps.",
      picture: {
        src: "/0505-surf.webp",
        alt: "White foam wraps around a sandy point on Vesper. The outer streaks taper off in deeper water.",
      },
    },
    {
      // Runtime/JourneyStart.cs (spurs), ReliefMap.cs (DefaultTerrain), Relief.cs (Tributary, Bay).
      heading: "The inlet in journeys started in 0460 to 0462",
      keywords: ["western bay", "stepped banks", "starting site"],
      body: "New journeys from build 0463 start on the earlier shore again. Choose Continue to keep the inlet in a journey started in builds 0460 to 0462.\nIn those saves, look northeast of Swift’s landing site for a waterfall. Look for a white sheet of water and spray where it hits the pool. From the pool, follow the stepped banks downstream to the beach at the tidal inlet.",
      picture: {
        src: "/drawing-0460-inlet.webp",
        alt: "Map of the western bay. The waterfall lies northeast of Swift. The stream winds southeast to the beach.",
      },
    },
    {
      // Runtime/DampAir.cs (Survey), LightShafts.cs, Shore/Resources/LightShafts.shader.
      heading: "Morning mist",
      body: "At sunrise, look for fog below the ridges and low mist over shallow water and marshes. On frozen marshes the mist thins close to you, revealing the banks ahead. As the day warms up, the mist lifts off the water. Under thick tree cover, sunbeams still show through the damp air. The woodland haze fades where it’s too cold for trees.",
      picture: {
        src: "/0462-mist.webp",
        alt: "Low sunlight catches a strip of mist between dark rocks in the shallows on Vesper.",
      },
    },
    {
      // Runtime/Freight.cs (TerrainFor), Journey.cs (Terrain), ReliefMap.cs (DefaultTerrain),
      // SessionDisplay.cs (RequestNew), LavaTube.cs (Grow, LavaSeek).
      heading: "Which flights have lava tubes?",
      body: "Flights started before build 0334 have no lava tubes. Confirming Replace & start ends your old flight. On the slopes, look for a dark opening and follow the tunnel around the bend into daylight.",
      picture: {
        src: "/0334-mouth.webp",
        alt: "A wide, dark opening cuts into a rocky slope between green ferns.",
      },
    },
    {
      // LandingSite.cs (SurveyHome), ReliefMap.cs (DefaultTerrain), LandingBake.cs (FitsCrew).
      // Runtime/FloraField.cs, FloraPasture.cs, Strata.cs (Outcrop).
      // Runtime/JourneyStart.cs (PackLight, PoorStock), HomeCraft.cs, HomeShape.cs (Kg), HomeBoard.cs.
      heading: "The iron trail",
      body: "Look ahead of Swift in the western bay. Follow gaps in the ferns and grass uphill to Banded iron, grey rock striped with rust-red bands. Swift’s map already marks Copper, Quartz and Graphite. Craft a Furnace in your pack for 110 of Swift’s 180 blocks. Place it inside the shelter and connect the cable beside the door to Swift. A separate Power post costs 60 blocks.",
      picture: {
        src: "/0499-iron.webp",
        alt: "Rust-red bands cross grey rocks on a patch of bare soil at the edge of the woods.",
      },
    },
    {
      // LandingSite.cs (SurveyHome), LandingPlaces.cs, LandingBake.cs (Rate, FitsCrew).
      // LifeSurvey.cs (Glades, Hollows), LandingSite.cs (Clearings).
      heading: "The terrain preview",
      body: "In the terrain preview, look beyond the clearing for grazing herds. Reedharts favour damp, open ground. Follow the gaps between ferns and bushes into the woods.",
      picture: {
        src: "/0494-grove.webp",
        alt: "Sunlight reaches a clearing between two stands of trees with long, drooping branches.",
      },
    },
    {
      // Runtime/ReliefMap.cs (DefaultTerrain), LandingSite.cs (PreviewTerrain), IslandStream.cs (DrawStones, ScatterStones).
      // Runtime/StoneLanding.cs (Land).
      heading: "Loose basalt in the terrain preview",
      body: "On the mountains, scree collects below basalt ledges and in shaded gullies. On the coast, look for steep cracks in the boulders above pale gold sand. Hollowheath and Ribbon Sedge grow around the stones. Animals step around them and rest on clear ground. Dig away the soil underneath and the stones fall. The bigger the stone, the heavier the thud when it lands. Rust-red bands across grey rock mark iron.",
      picture: {
        src: "/0518-basalt.webp",
        alt: "Small dark stones lie in loose groups on open ground below larger mossy boulders.",
      },
    },
    {
      // Runtime/Drilling.cs (Starter, Seep), Shore/Lodes.hlsl.
      heading: "Black bubbles beside the ship",
      body: "A bubbling oil seep marks the edge of a bed of light oil beneath your first landing site. Captains and guests can fill canisters at the same seep. Turnstone can drill into the bed.",
      picture: {
        src: "/oil-seep.webp",
        alt: "Black oil pools beside a landing leg at the edge of the grass.",
      },
    },
    {
      // Runtime/FaunaDung.cs (Digest, Capacity, Eaten, AimDung, Weather), Wares.cs (GrazerDung), DungForm.cs, Shore/Resources/Dung.shader.
      // Runtime/CrewMortality.cs (FaunaHistory.Capacity, Replace), Hands.cs (Use).
      heading: "Collect dung before it rains",
      body: "Where Reedharts, Frostbacks, Ledgehorns or Ferndivers rest after feeding, look for a heap of chewed sedge. Fresh dung is dark brown. Dry dung is pale. Aim at it with empty hands. The prompt shows its weight and whether it’s fresh or dry. Press E to pick it up. Dung and pellets share a limit of 512 heaps. At the limit, a new heap in a quieter area can replace the oldest in the busiest one. Collect heaps to make room where the herd rests. A fed grazer lying still on dry ground tries again every 5 seconds. Sunshine dries it and rain washes it away. Mix it with dry Ribbon Sedge in a compost bin.",
      picture: {
        src: "/pasture-rest-2.webp",
        alt: "Pale fibres stick out of a dark heap of dung beside the grass.",
      },
    },
    {
      // Runtime/IslandStream.cs (GravelDrift, ScatterGravel), Shore/Resources/DuneRocks.shader.
      heading: "Gravel trails in the mud",
      body: "On bare ground, follow a pale streak of gravel into the mud. Loose basalt stones line up along it in short rows that taper to small chips at either end. Look closely for flecks of colour in the rock.",
      picture: {
        src: "/0328-gravel.webp",
        alt: "Short rows of stones cast shadows across pale bands of gravel in dark mud beside the grass.",
      },
    },
    {
      // Runtime/FloraTrees.cs (Trees), FloraBacksilver.cs (BacksilverSite).
      heading: "Woodland and marshes",
      body: "On open plains, look for the wide, flat crowns of Sunroofs. Follow damp, sheltered banks uphill to find Tidewillows. Young Tidewillows stand just outside the tree line. Look for tufts of sedge between the fern beds. Between gusts, listen for sedge and willow fronds rustling nearby. In marsh water 15 to 50 cm deep, look behind rocks for crescents of Backsilver. Waves turn the green ribbons over in a flash of silver.",
      picture: {
        src: "/vesper-glade.webp",
        alt: "Ferns, grass and orange-budded plants cover an open glade ringed by drooping Tidewillows below a bare ridge.",
      },
    },
    {
      heading: "Above the trees",
      body: "Bare ribs and dark gullies break up the green slopes. As you climb into colder air, trees give way to ferns, then grass. Beyond the last grass, look for rings of stones and dark cracks in frozen soil.",
      picture: {
        src: "/basin.webp",
        alt: "A band of woodland thins out on the hills above a coastal valley.",
      },
    },
    {
      // Shore/Regional.hlsl (WindCrust, WindScour, UplandRock).
      heading: "Snowy valleys",
      body: "Fly low over a snowy valley. On the flat valley floor, broad streaks of light and dark snow run with the wind. The fine ripples fade from view as you climb. On the slopes, look for dark bands of rock where the wind has stripped the snow away.",
      picture: {
        src: "/0330-snow.webp",
        alt: "Through the windscreen, pale stripes cross the valley floor between patches of bare rock on both slopes.",
      },
    },
    {
      // Shaders/FarLand.hlsl (FarGround), Shore/Highland.hlsl (HighlandGround).
      heading: "Snow from orbit",
      body: "Look through a gap in the clouds over Vesper’s ridges. Snow fills the gullies, forking around steep faces of bare rock. Look straight down to pick out smaller mountain spurs. Trace each sunlit face along the dark hollow beside it. Near the horizon the smaller spurs blend into a continuous ridge.",
      picture: {
        src: "/0331-ridges.webp",
        alt: "Dark fingers of rock divide the white slopes below Vesper’s curved blue horizon.",
      },
    },
    {
      // Shaders/CloudHeaps.hlsl, CloudRay.hlsl, Tools/Tests/Look/HeapViews.cs (approach), Runtime/ShipAcoustics.cs.
      // Shaders/CloudField.hlsl.
      heading: "Above the ridges",
      body: "Vesper has no rings. Small clouds gather in loose groups. Wind pulls their thin edges into wisps. Near the first landing, cloud banks stretch about 45 km across. From a distance, look for pale curtains of rain hanging below the clouds. Above each shower the cloud leans to one side and spreads into uneven peaks. Fly into a shower and listen for rain tapping on the glass. Steer between the sunlit towers to keep the ridges in sight.",
      picture: {
        src: "/rain-below.webp",
        alt: "Pale shafts of rain reach down from the cloud bank over the sea.",
      },
    },
    {
      // Runtime/Weather.cs and StormAudio.cs.
      heading: "Breaks in a storm",
      body: "Look for sunlit ridges through gaps in the clouds. In a dry patch the slopes can catch the sun while the valleys stay hazy. On foot, rain drowns out the wind. Thunder masks your footsteps until the roll fades. You can still hear a suit alarm over both.",
      picture: {
        src: "/vesper-storm.webp",
        alt: "From the cockpit, pale ridges stand out above the haze with streaks of rain to the right.",
      },
    },
    {
      heading: "What can hurt you",
      body: "Vesper is the mild one. You breathe easily up to 3 km. Above that, watch for short breaths. Put on a suit before you climb to 4.2 km in a storm or 4.6 km in clear weather. Near the poles the cold is more than a field suit likes, and the sea carries ice that will not hold you.",
      picture: {
        src: "/orbit.webp",
        alt: "Kestrel above the blue edge of Vesper, with white cloud far below.",
      },
    },
    {
      // Runtime/FaunaFoldray.cs (Foldrays), FaunaFoldrayMeadow.cs (FoldrayMeadow).
      heading: "Among the Knotbloom",
      body: "On a calm day, watch for a Foldray with long copper-brown wings skimming the meadow. Follow it from an open flower to a flat stone. Look beneath it for a family huddled in straw. Search the next sheltered patch of Knotbloom for another nest.",
      picture: {
        src: "/0346-flight.webp",
        alt: "A Foldray glides past a flat stone with its long wings spread wide.",
      },
    },
    {
      // Runtime/LavaTube.cs (LavaDetail.Form), DugGround.cs and Shore/BasaltFrag.hlsl.
      heading: "Inside a lava tube",
      body: "Just inside the tunnel, turn back toward the entrance. Frozen lava drips stand out against the sky. Glossy ridges along the walls mark the levels the lava once reached. Farther in, aim your work light across the wet floor. In the terrain preview, look for the reflection of the roof opening in a pool.",
      picture: {
        src: "/lava-drips.webp",
        alt: "Pointed drips hang above the tunnel mouth. Daylight catches the ridges on the right wall.",
      },
    },
    {
      // Runtime/FloraDrift.cs (WillowDrift), FaunaShells.cs (AimShells), Shore/Resources/FaunaRig.shader.
      heading: "Wet leaves under a cave opening",
      body: "Look for a Tidewillow within 20 m of a gap in the roof. Below it, sweep your light across the shaded ground beside the fallen slabs. Wet leaves collect here. Crouch and turn the beam aside to see Leafturners shred them. With empty hands, aim at the wet leaves and press E to sift out shed Leafturner shells.",
      picture: {
        src: "/0354-drift.webp",
        alt: "The work light picks out yellow fronds scattered among the rocks on the dark cave floor.",
      },
    },
    {
      // Runtime/LavaTube.cs (LavaDetail.Execute), Weather.cs (InTube, UnderTubeRoof), Snowfall.cs and StormExposure.cs.
      heading: "Shelter under the rock",
      body: "Farther in, daylight spills through a break in the roof onto a heap of jagged basalt. Rain and snow reach the rubble too. Step back under solid rock to stay dry.",
      picture: {
        src: "/lava-hall.webp",
        alt: "A shaft of sunlight crosses the chamber beside a pile of broken slabs and sharp rock fragments.",
      },
    },
  ],
  // Depths: Runtime/MarineField.cs, Room plus Shore/OpenOcean.cs Draft. How many: Fed.
  drawing: {
    src: "/vesper-sea.svg",
    alt: "The sea floor falls away from the beach. Glassfins live in water from 1.8 m deep, Veilrays from 4.1 m, Ridgewhales from 8.9 m.",
    caption:
      "How deep the sea is decides who lives there. Deep water can hold all three animals, but it feeds far fewer of them. They filter their food from the water, do not hunt one another, and no animal on land hunts them.",
  },
};
