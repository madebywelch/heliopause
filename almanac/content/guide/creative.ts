// Runtime/Creative.cs (Show, Block, Choose), Hands.cs, KeyMap.cs and CreativePlacement.cs.
// FaunaPlacement.cs (AnimalSite, PlaceAnimal, Check, Add), HomeWheel.cs.
export default {
  name: "Creative",
  keywords: ["F4", "spawn", "place animals", "catalog", "free building", "unsafe habitat"],
  since: "0388",
  changed: "0552",
  summary: "Creative is a flight where you can build for free and choose which animals to meet.",
  action:
    "Step outside on foot with your hands free. Press F4, choose Animals, pick a species and select Aim to place.",
  related: [
    "first-flight",
    "home",
    "foldray",
    "pocketbill",
    "wickwing",
    "thimbleback",
    "stitchcase",
    "galekite",
    "leafturner",
    "dewneck",
    "reedhart",
    "stonepip",
    "glassfin",
    "veilray",
    "ridgewhale",
    "cellarer",
    "hearthkeeper",
    "thatchcurl",
    "lowmane",
    "tuftling",
    "mender",
    "hemling",
    "longhand",
  ],
  hero: {
    src: "/0388-animals.webp",
    alt: "A green outline stands in a Vesper meadow. Below it the prompt reads “Reedhart” and “Ready to place”.",
  },
  facts: [
    // ShipPlacement.cs (CreativeParkingLimit).
    ["Parked ships", "4", "plus your active ship"],
    ["Turn", "Mouse wheel", "before placing"],
    ["Place", "Click", "at the outline"],
    ["Undo", "Z", "last placement"],
    ["Remove", "X", "while aiming at a placement"],
    // Runtime/FaunaPlacement.cs (FeedingGround, CheckFeedingSites).
    ["Leafturner or Dewneck colonies", "1 per feeding site", "up to 9 nearby"],
    ["Placed Leafturners and Dewnecks disappear", "beyond 60 m", "from the host"],
    ["Return", "Esc", "to the catalog"],
  ],
  sections: [
    {
      // SessionDisplay.cs (RequestNew), Creative.cs (Block), CreativePlacement.cs and ShipPlacement.cs.
      heading: "Place a ship in your current journey",
      keywords: ["F4", "another ship", "Creative catalog"],
      body: "Step outside with empty hands. Press F4 or tap D-pad down and choose Creative. Under Ships, pick a ship and choose Aim to place. Point at flat, dry ground and click when you see “Ready to place”. Only the host can do this in a crew.",
      picture: { src: "/swift-frame.webp", alt: "Swift on level ground beside trees on Vesper." },
    },
    {
      // JourneyStart.cs (Equip), Inventory.cs (LoadBelt), HomeWheel.cs (WheelCentre), HomeShape.cs (HomeCost.Of, Framable, FrameKg).
      heading: "Build for free",
      body: "Choose Creative from the main menu to start a free building flight. Confirming Replace & start ends your current flight and keeps a backup. Step outside Swift, press 8 for the Builder and hold Q. On the Shell page, point at Wall to see “Free”. In New journey, press 2 for the Builder and hold Q. The same wall costs 30 blocks and five steel bars. Room says “Draw to size” in both modes.",
      picture: {
        src: "/tool-builder.webp",
        alt: "The Builder previews a wall before placement.",
      },
    },
    {
      // FaunaPlacement.cs (RaySite), FaunaPocketbillFlock.cs (BillSite), FaunaWickFlight.cs (WickSite).
      heading: "Place a family or call a flock on Vesper",
      body: "Choose Foldray family on level ground above the beach. Leave 40 m between nests. For a Pocketbill flock, aim beside a Keepnut with a feeding stone, then step back. For a Wickwing, aim at a patch of Knotbloom. Watch the flowers at dusk in warm, calm weather.",
      picture: {
        src: "/0368-family.webp",
        alt: "Six Foldrays huddle under a stone behind a rim of golden straw.",
      },
    },
    {
      // ShipPlacement.cs, CrewMenu.cs and Journey.cs (Summary).
      heading: "Check parking before placing a ship",
      body: "Check how many of the four spaces are full. To free one, unload a parked ship you placed. Press F4, pick Swift under Ships and choose Aim to place. Aim at the parked ship and press X. If asked, click to remove the ship and everything left inside. Placed ships stay with the flight. Look for “Placed ships” above Continue when hosting.",
      picture: { src: "/swift-frame.webp", alt: "Swift parked on the grass beside the trees." },
    },
    {
      heading: "Check the water on Vesper",
      body: "Aim into the sea for a Glassfin, Veilray or Ridgewhale. Read the warning before you click. A stranded swimmer can die, and a land animal can drown. Move the outline until you see “Ready to place”. In a crew, only the host can place animals. They can wander off and won’t be saved.",
      picture: {
        src: "/glassfin.webp",
        alt: "Three Glassfins swim over sunlit sand below the surface.",
      },
    },
    {
      // Runtime/FaunaPlacement.cs (ShoreHabitat), FaunaStitchcase.cs (ReedSite).
      heading: "Find a nest site on Vesper",
      body: "For a Thimbleback nest, aim under a marsh fern near Ribbon Sedge. For a Stitchcase larva or adult, follow the stream to the sea and aim at the submerged roots of Pipereed. Choose a stem that reaches above the water.",
      picture: {
        src: "/thimbleback.webp",
        alt: "Two Thimblebacks stand at their nest entrance under the leaves.",
      },
    },
    {
      // 0388 Runtime/FaunaPlacement.cs (AnimalSite, TownSite, RemoveTown), CreativePlacement.cs (Aim).
      heading: "Place a Stonepip colony on Vesper",
      body: "Choose Stonepip colony and aim at dry, undisturbed ground. If two colonies are already nearby, try another area. When you see “Back away 46 m”, click to place the burrows. In daylight, stand at least 46 m from every hole and watch for noses. Press Z to undo the whole colony before placing anything else.",
      picture: {
        src: "/stonepip-hole.webp",
        alt: "A Stonepip peeks over the rim of a burrow in the snow.",
      },
    },
    {
      // Runtime/FaunaPlacement.cs (AnimalSite, RemoveRoost), CreativePlacement.cs (Aim).
      heading: "Place a Galekite colony on Vesper",
      body: "Aim high on a steep, open cliff. When the message says Galekites roam by day, click to place the colony. Look for the birds back on their ledges at night. Press Z to undo the entire colony if it was your last placement.",
      picture: {
        src: "/galekite.webp",
        alt: "A Galekite banks in sunlight with its rust-coloured wings spread.",
      },
    },
    {
      // Runtime/FaunaPlacement.cs (FeedingGround, FeedingLimit, CheckFeedingSites).
      heading: "Place a Leafturner colony on Vesper",
      keywords: ["No spare wet leaves", "Aim at wet Tidewillow leaves in a cave"],
      body: "Look below a hole in a cave roof for wet Tidewillow leaves. Aim at the fallen leaves and click when you see “Stand still and turn your light aside”. Keep the beam off the leaves and watch for pale crawlers.",
      picture: {
        src: "/0354-drift.webp",
        alt: "Yellow Tidewillow leaves lie between slabs of rock on the cave floor.",
      },
    },
    {
      heading: "Place a Dewneck colony on Ochre",
      keywords: ["Too many colonies nearby", "Colony already placed here", "unoccupied Dawnflush"],
      body: "Aim at unused Dawnflush on a salt pan rim. Click when the prompt says to watch from 12 to 16 m away. Look for curved necks above the red ground on warm mornings.",
      picture: {
        src: "/0391-dawnflush.webp",
        alt: "Curved Dewneck heads rise from a patch of red Dawnflush with open ground between them.",
      },
    },
    {
      heading: "Give a Cellarer town room on Ochre",
      body: "Find deep, level sand where frost or fog settles at night. Choose undisturbed ground for the town and its Panewort bed. Stay more than 25 m from every hole for three quiet minutes to let the Cellarers come out.",
      picture: {
        src: "/cellarer-morning.webp",
        alt: "Pale Cellarers spread out across rippled sand.",
      },
    },
    {
      heading: "Leave space behind a Thatchcurl ring on Lumen",
      body: "Look for damp peat with plant litter and nights above freezing. The ring brings a Hearthkeeper family 44 m behind it. To place a family alone, aim at level moss with room for eight trails. Back away 27 m to let the workers return.",
      picture: {
        src: "/lumen-hearth.webp",
        alt: "Worn trails meet at a steaming Hearthkeeper mound.",
      },
    },
    {
      // Runtime/FaunaPlacement.cs (AnimalName, PlacementHost, PlaceAnimal, TuftlingEyes).
      heading: "Place a Lowmane with two Tuftlings on Lumen",
      body: "Choose “Tuftling flock with Lowmane” or “Lowmane” and aim at firm ground. Either choice gives you one adult and two birds. Look for the lookout on the Lowmane’s back. To remove all three, aim at the Lowmane or either bird and press X.",
      picture: {
        src: "/0364-herd.webp",
        alt: "A round grey Tuftling keeps watch on a Lowmane’s back in a wild herd on Lumen.",
      },
    },
    {
      heading: "Choose a lake mouth on Rime",
      body: "Aim at the frosted foot of an ice tower for a Mender family. Watch in mild, calm daylight as the tide flows out. For a Hemling colony or a Longhand, go inside a tidal hall with Tidefelt and an intact ledge wall.",
      picture: { src: "/mender.webp", alt: "Menders spread out from the foot of an ice tower." },
    },
  ],
};
