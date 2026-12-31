// Runtime/Creative.cs (Show, Block, Choose), KeyMap.cs and CreativePlacement.cs.
// FaunaPlacement.cs (AnimalSite, PlaceAnimal, Check, Add), HomeWheel.cs.
export default {
  name: "Creative",
  keywords: ["F4", "spawn", "place animals", "catalog", "free building", "unsafe habitat"],
  since: "0388",
  changed: "0389",
  summary: "Creative is a flight where you can build for free and choose which animals to meet.",
  action:
    "Step outside on foot with your hands free. Press F4, choose Animals, pick a species and select Aim to place.",
  related: [
    "first-flight",
    "home",
    "thimbleback",
    "stitchcase",
    "galekite",
    "reedhart",
    "stonepip",
    "glassfin",
    "veilray",
    "ridgewhale",
    "cellarer",
    "hearthkeeper",
    "thatchcurl",
    "mender",
    "hemling",
    "longhand",
  ],
  hero: {
    src: "/0388-animals.webp",
    alt: "A green outline stands in a Vesper meadow. Below it the prompt reads “Reedhart” and “Ready to place”.",
  },
  facts: [
    ["Turn", "Mouse wheel", "before placing"],
    ["Place", "Click", "at the outline"],
    ["Undo", "Z", "last placement"],
    ["Remove", "X", "while aiming at a placement"],
    ["Return", "Esc", "to the catalog"],
  ],
  sections: [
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
      heading: "Choose a lake mouth on Rime",
      body: "Aim at the frosted foot of an ice tower for a Mender family. Watch in mild, calm daylight as the tide flows out. For a Hemling colony or a Longhand, go inside a tidal hall with Tidefelt and an intact ledge wall.",
      picture: { src: "/mender.webp", alt: "Menders spread out from the foot of an ice tower." },
    },
  ],
};
