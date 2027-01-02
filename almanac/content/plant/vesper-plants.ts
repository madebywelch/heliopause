// FloraLineage.cs (names, habitats), FloraGeometry.cs (heights, measured by the view vesper-plants),
// Habitat.cs (glades), PlantLine.cs (cold), FloraShy.cs and Tremor.cs (Brook Lantern Mats, step 3.4 m, run 6 m), Forage.cs (grazing), GroundHand.cs (felling), FloraNursery.cs (stumps).
// Runtime/FaunaThimbleback.cs, FloraBacksilver.cs, FloraTreading.cs.
export default {
  name: "Plants of Vesper",
  keywords: ["flora", "identify trees", "Pipereed", "Keepnut", "Knotbloom", "Wickwing"],
  since: "0008",
  changed: "0553",
  related: [
    "vesper",
    "swift",
    "wickwing",
    "foldray",
    "stitchcase",
    "reedhart",
    "thimbleback",
    "lumen-plants",
    "soil-hose",
    "compost-bin",
    "furnace",
  ],
  summary: "Vesper’s plants range from woodland trees to ribbons of grass in the surf.",
  // Runtime/Hands.cs (Tools, Use, PlantCase), HandsTools.cs, ClawRig.cs, HeldTools.cs (Specimen).
  action:
    "Hold the backtick key (`) just left of 1 on a US keyboard, move right to Scan and release. Aim at a plant and hold the right mouse button. The multi-tool shows its name and distance. For its growth stage, aim the separate life detector and hold it steady.",
  facts: [
    ["Tidewillow, height", "about 9", "m"],
    ["Rainfern, height", "about 1 to 2", "m"],
    ["Lantern Mat, height", "about 0.3 to 0.5", "m"],
    ["Ribbon Sedge, height", "about 0.3 to 0.5", "m"],
    // Runtime/FloraPipereed.cs (Site).
    ["Pipereed, maximum water depth", "80", "cm"],
    // Runtime/FloraRunners.cs (Room, Ready), FloraPasture.cs (RootSeconds).
    ["Pipereed, minimum spacing", "80", "cm"],
    ["Pipereed, rooting time", "30", "seconds"],
    // Runtime/KeeperCase.cs (WetClodKg, Kilograms), ShipMass.cs (WeighCase).
    ["Plant with wet soil", "2.3", "kg"],
    ["Plant sealed in its case", "8.3", "kg"],
    // Runtime/FloraPasture.cs (ExposePlant).
    ["Frost warning", "at or below 0", "°C"],
    ["Vacuum warning", "below 6", "kPa"],
    // Runtime/KeeperCase.cs (CapacityWh, HoldW, LeadW, Status).
    ["Plant case on full reserve", "8", "hours"],
    ["Plant case, steady reserve", "20", "W"],
    ["Maximum draw per case", "100", "W"],
    ["Backsilver, ribbons", "up to 1", "m long"],
  ],
  hero: {
    src: "/plants-meadow.webp",
    alt: "Orange Lantern Mat bulbs hang over long grass between ferns and drooping trees.",
  },
  // Runtime/KeeperCase.cs (UpdateMeter, HoldW), VesselAudio.cs (ReserveWarning).
  drawing: {
    src: "/case-warnings.svg",
    alt: "Two quick clicks at one hour and three slower knocks at fifteen minutes of reserve.",
    caption:
      "A plant case clicks twice with 1 hour left. Three low knocks mean 15 minutes left. You can hear both warnings in vacuum.",
  },
  sections: [
    {
      // Runtime/FloraTrees.cs (Trees, TreeKindAt).
      heading: "Trees and shrubs by habitat",
      body: "On dry meadow edges, look under a Burrowbush. Its arching stems leave a hollow beneath a low dome of leaves.\nIn damp woodland gaps, Skirtleaf grows in overlapping tiers. On sunny edges, Bowfall hangs in long curtains. Look for a spire of Needlekeep on wet valley floors.\nOn wet banks, Rushbrush has upright tufts. Splitfin fans out from a low fork. In sheltered gullies by seeps, five crowns rise from one Organwood.\nOn lower slopes, daylight shows between the shelves of a Stairpine. Cairnwood carries separate clumps of leaves on dry, sheltered slopes. In ridge hollows, Knifefan has stiff folded blades. A young one stands as a tight spear and spreads as it ages. On exposed ridges, Windhook grows in two tiers swept downwind.",
      picture: {
        src: "/0553-burrowbush.webp",
        alt: "A low dome of green leaves arches over the bare stems of a Burrowbush at the edge of a meadow.",
      },
    },
    // Runtime/FloraHollowheath.cs (HollowheathSite), Hollowheath.cs (Opening), FloraHeathTread.cs (damage and scanner).
    {
      heading: "Hollowheath",
      body: "On mild heath, look for low shrubs around patches of bare ground. The rolled leaves are dark red in the midday sun. On a damp, mild morning they open flat and turn green. Aim the life detector at a standing shoot to read its name. To leave more shoots standing, cross on foot. Boots snap a few stems. Trike tyres break most of them.",
      picture: {
        src: "/hollowheath.webp",
        alt: "A gap cuts through a ring of rust-red Hollowheath beside a patch of bare ground.",
      },
    },
    {
      // Runtime/FloraPipereed.cs (SurveyReeds, DrawMargins), FaunaStitchcase.cs (DrawEggs, DrawStitchcases), FloraRunners.cs (Ready, GatherReed).
      heading: "Pipereed",
      body: "Look for olive stems with copper joints in sheltered shallows where a stream meets the sea. In the terrain preview, check inland banks too. At night, check the upstream clump for Stitchcase eggs. Farther downstream, look low on the stems for the split cases left after sunset. In the Hard season, tap E at Cut dry stalks for compost. Each clump gives 5 g once a year.",
      picture: {
        src: "/pipereed.webp",
        alt: "Jointed green Pipereed stems rise from clear water, with tiny straw cases scattered around the roots.",
      },
    },
    {
      // Runtime/FloraRunners.cs (AimReed, Room, WetBed, Ready), FloraPasture.cs (AimSedge).
      heading: "Plant a Pipereed runner",
      body: "With empty hands, aim at the base of a clump and hold E at Lift runner. If the clump also offers dry stalks, hold E and release over Lift runner. Find water up to 80 cm deep, clear of rocks and oil. Stay less than 4 m from the clump you took it from. Leave at least 80 cm between plants. Press E at Plant Pipereed runner. Wait 30 seconds for “Pipereed rooting” to clear before cutting in the Hard season.",
      picture: {
        src: "/pipereed-water.webp",
        alt: "Open shallows beside the green stalks at the edge of a Pipereed bed.",
      },
    },
    {
      // Runtime/FloraTrees.cs and FloraSunroof.cs.
      heading: "Sunroof",
      body: "On Vesper’s open plains, look for five arching limbs that spread into a broad, flat crown. A Tidewillow’s fronds hang down well below its branches.",
      picture: {
        src: "/0548-sunroof.webp",
        alt: "A Sunroof spreads its leafy crown above the drooping fronds of nearby Tidewillows.",
      },
    },
    {
      // Runtime/FloraGeometry.cs (WillowLimbs, Tidewillow), FloraWillowFoot.cs, FloraField.cs (RootedWillow).
      heading: "Tidewillow",
      body: "The broad crown narrows at the top. Green, yellow and brown fronds hang from the tips of the boughs. Older fronds have gold tips. Deep grooves run down the pale tan bark. Your boots rise as you step over the spreading roots. Low dead branches bend at sharp angles and end in splinters.",
      picture: {
        src: "/0516-fronds.webp",
        alt: "Long green fronds hang almost to the ground from the spreading boughs of a Tidewillow.",
      },
    },
    {
      heading: "Where Tidewillows grow",
      body: "Look for Tidewillows in damp hollows and high up sheltered stream banks. Young trees line the edges of sunny clearings. On windy ridges they grow short fronds to one side. Old trees lose their fronds but stay standing.",
      picture: {
        src: "/tidewillow-bare.webp",
        alt: "Tidewillows of different heights stand in a grassy clearing below a ridge.",
      },
    },
    {
      // Runtime/FloraLitter.cs, FloraMats.cs (Matted).
      // Runtime/FloraLife.cs (CrownLight), FloraRedArch.cs, FloraTrees.cs.
      heading: "Under the trees",
      body: "Look near a Tidewillow’s trunk for dry fronds, broken twigs and strips of bark. At the edge of a Sunroof’s or Bowfall’s shade, look for Red Arch. Clusters of orange-red fruit hang from curved stems. In Vesper’s terrain preview, low plants grow in mats with open ground between them.",
      picture: {
        src: "/0520-litter.webp",
        alt: "Brown fronds lie among orange buds in the shade of a Tidewillow.",
      },
    },
    {
      // Runtime/GroundHand.cs (Look, CutTree), FloraField.cs (CrackPending), FloraLife.cs (TreeGaps).
      heading: "Fell a Tidewillow",
      body: "Choose Dig on the multi-tool and aim at the trunk from within 3 m. At “Fell this tree”, hold the left mouse button for a second and a half. The trunk cracks once as the tree falls away from you. The stump still blocks your path. Dig out the ground under it to clear the way. When you return to an older Vesper journey, look for the log where it fell. Plants grow faster in the gap. Grass returns before ferns.",
      picture: {
        src: "/0526-roots.webp",
        alt: "Deep cracks in the bark follow the trunk down onto thick roots that spread through the grass.",
      },
    },
    {
      // Runtime/FloraKeepnut.cs (Available, AimNuts, Half), FloraPasture.cs (AimSedge), Substance.cs (Smelt.Nuts).
      heading: "Gather Keepnuts in Thinning",
      body: "At the sunny edge of Tidewillow woods, look for a dense crown of broad leaves. Striped brown nuts hang in pairs beneath the leaves. Empty your hands and aim at the soil where the stems meet. At “Gather”, press E. Each mature shrub gives 100 nuts once a year, or 50 in a poor year. Half the crop stays for Pocketbills. Char 400 Keepnuts in a furnace for one Carbon bar.",
      picture: {
        src: "/0324-keepnut.webp",
        alt: "Pairs of striped brown nuts hang beneath the broad green leaves of a Keepnut at the edge of the woods.",
      },
    },
    {
      heading: "Rainfern",
      body: "Look for clumps separated by open ground in meadows. Each arching frond tapers at both ends. Look for uneven rows of leaflets along its stem. It needs damp soil and grows in the shade of the trees. The tallest stand in wet hollows and reach a pilot’s head.",
      picture: {
        src: "/plants-rainfern.webp",
        alt: "Yellow-green Rainfern fronds arch over damp ground dotted with orange buds.",
      },
    },
    {
      heading: "Lantern Mat",
      body: "Look along damp woodland edges for clusters of orange bulbs on thin stalks. The kind that grows in wet hollows, the Brook Lantern Mat, hides from footsteps, passing trikes and landing ships. It feels a walker from about 3 m and a runner from about 6 m. In a crew, the same plants hide on every screen. It folds up, slides into the ground and shuts a lid.",
      picture: {
        src: "/plants-lantern.webp",
        alt: "Two orange bulbs hang from bent stalks above broad leaves in the grass.",
      },
    },
    {
      // Runtime/FloraShy.cs (Opening, InsideSwift, Startle), HandheldScanner.cs (flora.Opening).
      // Runtime/HandheldScanner.cs (Mineral), ClawRig.cs (ScanGlass), HeldTools.cs (Specimen).
      heading: "Find a hidden Brook Lantern Mat",
      keywords: ["plant lid", "life detector", "drawn into the ground"],
      body: "Aim at the lid from within 12 m. In Scan mode the multi-tool reads “Brook Lantern Mat”. The separate life detector shown here adds “Drawn into the ground”. In daylight, stand still. After a footstep the plant waits 22 to 67 seconds before it starts to rise. Digging keeps it down longer. At night it stays hidden.",
      picture: {
        src: "/0381-lid.webp",
        alt: "The separate life detector reads “Brook Lantern Mat” and “Drawn into the ground” among blades of grass.",
      },
    },
    {
      // Runtime/FloraFlowers.cs (Spend), FaunaBuildFoldray.cs (SipsPerRoot).
      // Runtime/FloraField.cs (meadow spread), CrewPlants.cs.
      // Runtime/KeeperPasture.cs (AtHart, HartWait), FloraFlowers.cs (TableSite), FloraKnotbloom.cs (WhiteTables).
      heading: "Ribbon Sedge",
      // Runtime/FloraFlowers.cs (Spend), FaunaWickFlight.cs (Trip).
      body: "Look for clumps of tall Ribbon Sedge separated by short grass and bare soil. Choose a trusted adult Reedhart without young. Plant a tuft at least half a metre away and less than 5 m from it. Leave a clear path. With empty hands, aim at its chest. When “Sedge taking root” changes to “Claim Reedhart here”, hold E.\nIn open meadow, look for flat clusters of white Knotbloom among the pink heads. The lowest flowers open first. Look for Wickwings carrying pollen between flowers and Foldrays taking nectar back to a stone nest in the meadow. Each Knotbloom feeds one Wickwing or gives up to five Foldray sips before it refills at dawn. Without pollen from a neighbour, Knotbloom won’t set seed. Watch for Thimblebacks carrying fallen blades to a nest near the ferns. Before the sand gets hot, the last one backs in and plugs the entrance with its rump.",
      picture: {
        src: "/0309-meadow.webp",
        alt: "Tall green blades and clusters of brown buds fill a meadow between ferns and drooping trees.",
      },
    },
    {
      // Runtime/FloraField.cs (WildSite, GrassPocket).
      heading: "Short sedge on gravel",
      body: "Follow the meadow edge onto damp gravel. Wild Ribbon Sedge grows in short clumps between the stones. For a transplant, choose established turf farther back in the meadow.",
      picture: {
        src: "/0356-sedge.webp",
        alt: "A band of green sedge breaks into shorter tufts across dark gravel.",
      },
    },
    {
      // Runtime/FloraPasture.cs (CanCut, CutSedge), Substance.cs (Hay).
      heading: "Cut rich hay from Knotbloom",
      body: "With empty hands, hold E at the base of a Knotbloom to lift it with its soil. Plant it like Ribbon Sedge. Once it takes root, wait for Cut rich hay and tap E. Each cut gives 5 g and leaves a third in flower for Wickwings. Let it grow back for a second cut. Then wait until next season.",
      picture: {
        src: "/knotbloom-carry.webp",
        alt: "A Knotbloom lies behind the case window with its roots wrapped in soil.",
      },
    },
    {
      // Runtime/FloraPasture.cs (AimSedge, PlantCaseInput, ExposePlant), Hands.cs (PlantCase), FloraSpade.cs (SedgeModel).
      heading: "Lift a plant with its soil",
      keywords: ["transplant", "seal in cold sleep case", "frost", "vacuum"],
      body: "With empty hands, aim at the base of Ribbon Sedge, Knotbloom or a Keepnut up to knee height. At the white ring, hold E or Square until the bar fills. If the plant offers cutting or compost, tap to tend it or hold and release over Lift with soil. Your palm turns up under a clod of soil with roots hanging from it. At a planting spot, hold E and choose Seal in case. You can also press N or D-pad left to seal the plant in cold sleep. Press again to take it out. At a frost or vacuum warning, seal it or get inside. After 15 seconds of exposure, the plant wilts.",
      picture: {
        src: "/0479-plant.webp",
        alt: "A tuft of sedge rests in one hand. The wheel offers Set plant above and Seal in case below.",
      },
    },
    {
      // Runtime/KeeperCase.cs (AimKeeperCase, Status), FloraPasture.cs (AcceptSedge).
      heading: "Recharge a plant case",
      keywords: ["Leave room for the case", "Connect power to recover"],
      body: "If the case goes dark, check its power. The light needs reserve charge or a live supply. At the first two clicks, press E to set the sealed case on a clear, powered floor at home or aboard a host or guest ship. Read the power beside Lead and the time left next to it. Above 20 W the case recharges. If the reserve runs out, recharge before opening. Press E with empty hands to pick it up.",
      picture: {
        src: "/sedge-case.webp",
        alt: "Fine roots wrap around the soil beneath Ribbon Sedge inside a sunlit case.",
      },
    },
    {
      // Runtime/KeeperSleep.cs (CaseBusy, Left), CrewPlants.cs and FloraPasture.cs (AcceptSedge).
      heading: "Can’t lift Ribbon Sedge?",
      body: "While Thimblebacks sleep in a hand case, the keeper and host can’t lift a tuft or pick up a sedge case. Wake the pair to carry plants again. Ask another guest with empty hands to lift the sedge.",
      picture: {
        src: "/0338-sleepers.webp",
        alt: "Two sleeping Thimblebacks face opposite ways behind the case window in sunlight.",
      },
    },
    {
      // Runtime/FloraPasture.cs (BedReading, RootSeconds), FloraSpade.cs, KeeperCase.cs (AimKeeperCase), CrewPlants.cs (Rooted), VesselAudio.cs (Sedge).
      // Runtime/FloraPasture.cs (CanCut, Bundle, Spread), Substance.cs (Cuttings).
      heading: "Replant Ribbon Sedge",
      body: "With the plant loose or sealed, find damp soil on a gentle, sunny slope. Oil blocks planting. An orange ring warns that the tuft will wilt. To remove the plant without setting it, hold E and choose Take out. To plant it, wait for a green ring and tap E. A charged case opens automatically. At “Press soil around Ribbon Sedge”, tap E again. Check for Rooted after 30 seconds.",
      picture: {
        src: "/sedge-ring.webp",
        alt: "A green ring marks a spot where the tuft in your hand will take root.",
      },
    },
    {
      // Runtime/FloraPasture.cs (KnotRoots, NearbyBloom, BiteSedge, Spread, CanCut), FloraLife.cs.
      heading: "Keep grazed sedge green",
      body: "Repeated grazing turns replanted Ribbon Sedge yellow. Plant within 0.8 m of wild or rooted Knotbloom to slow the loss of colour. This works on local crew servers too, where you can plant and harvest sedge. After grazing, carry compost in your pack and tap E with empty hands at Spread 6 g of compost. One dose helps the blades grow back once. To collect dry cuttings for the compost bin, tap E at Cut dry sedge. Each cut gives 5 g and leaves the roots in place.",
      picture: {
        src: "/sedge-pasture.webp",
        alt: "Grazed blades are yellow on the left and green beside Knotbloom on the right.",
      },
    },
    {
      // Runtime/FloraBacksilver.cs (BacksilverSite), Backsilver.cs (length, turning in the waves).
      heading: "Backsilver",
      body: "A grass that grows under water. Wade along a calm marsh shore where rocks break the waves and look on their landward side, in water 15 to 50 cm deep. The tufts stand in a curved row. Each wave folds the green ribbons over and shows their silver backs.",
      picture: {
        src: "/plants-backsilver.webp",
        alt: "A tuft of green, yellow-edged ribbons with silver undersides lies in clear shallow water and casts a shadow on the sand.",
      },
    },
  ],
};
