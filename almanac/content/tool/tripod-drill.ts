// Runtime/Substance.cs (Print, tool rows), GroundTripod.cs (AimDrill, Prompt, UseDrill),
// LeftBehind.cs (Align), HomeLedger.cs (HomeCable.Length), GroundBore.cs (Advance).
export default {
  name: "Tripod drill",
  since: "0246",
  changed: "0253",
  keywords: ["Needs 31 kW", "ore box", "fit a rod"],
  summary: "The tripod drill is a folding rig for ore.",
  action: "As captain, land near the deposit. Leave the ship’s power port free for the drill.",
  related: ["ores", "soil-hose", "drilling"],
  hero: {
    src: "/tripod.webp",
    alt: "A bundle of rods lies beside the tripod. An open ore box stands below the white chute.",
  },
  facts: [
    ["Drill at the ship printer", "15 steel,", "2 circuits, 1 wire"],
    ["Ore box at the ship printer", "4 steel,", "1 carbon"],
    ["Rods in the kit", "40", "of 1 m each"],
    ["Cable reach", "30", "m"],
    ["Power required", "31", "kW"],
  ],
  sections: [
    {
      picture: {
        src: "/tripod-head.webp",
        alt: "A rod runs through the white collar between the tripod legs.",
      },
      heading: "Set up the rig",
      body: "Hold the drill and aim at level ground within 3 m. Press E to unfold it. Aim at the head and press E to fit a rod. Listen for the click. Aim at the top and press E to plug into the ship.",
    },
    {
      picture: {
        src: "/tripod-box.webp",
        alt: "The lip of the chute sits directly over the open ore box.",
      },
      heading: "Load oil and collect ore",
      body: "Carry your ore box to the chute. Press E at Set under chute. Equip an oil canister, step close and press E to pour. Stow the canister and watch the depth. Fit another rod at each metre. Aim low and press E to fold the rig.",
    },
  ],
};
