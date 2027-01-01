// Runtime/Substance.cs (Print, tool rows), GroundTripod.cs (AimDrill, Prompt, UseDrill, SetConnected),
// LeftBehind.cs (Align), HomeLedger.cs (HomeCable.Length), GroundBore.cs (Advance).
export default {
  name: "Tripod drill",
  since: "0246",
  changed: "0272",
  keywords: ["Needs 31 kW", "ore box", "fit a rod"],
  summary: "The tripod drill is a folding rig for ore.",
  action: "As captain, land near the deposit. Leave the ship’s power port free for the drill.",
  related: ["liquids", "ores", "soil-hose", "drilling"],
  hero: {
    src: "/tripod.webp",
    alt: "A bundle of rods lies beside the tripod. An open ore box stands below the white chute.",
  },
  facts: [
    ["Drill at the ship printer", "15 steel,", "2 circuits, 1 wire"],
    ["Ore box at the ship printer", "4 steel,", "1 carbon"],
    ["Rods in the kit", "40", "of 1 m each"],
    // Runtime/Items.cs (DrillMl), GroundTripod.cs (PourReach).
    ["Oil capacity", "100", "mL"],
    ["Reach to oil inlet", "1.45", "m"],
    ["Cable reach", "30", "m"],
    ["Power required", "31", "kW"],
    // Runtime/TripodVoices.cs (Ground, Tick). Intervals vary by 10%.
    ["Soil, dull thuds", "about 2", "per second"],
    ["Rock, dry chatter", "about 8", "per second"],
    ["Ore, ringing blows", "about 4", "per second"],
  ],
  sections: [
    {
      picture: {
        src: "/tripod-head.webp",
        alt: "A rod runs through the white collar between the tripod legs.",
      },
      heading: "Set up the rig",
      body: "Hold the drill and aim at level ground within 3 m. Press E to unfold it. Aim at the head and press E to fit a rod. Listen for the click. Aim at the top and press E to connect the power cable. Listen for the plug to latch. Press E there again to hear it click free and cut power.",
    },
    {
      picture: {
        src: "/tripod-oil.webp",
        alt: "A pilot tips a white canister over the tripod’s oil inlet beside the upright drill rod.",
      },
      // Runtime/GroundTripod.cs (Prompt, Accept), CrewWells.cs (TopUp).
      heading: "Share the oil inlet",
      keywords: ["waiting for canister", "move closer to the oil inlet"],
      body: "Set the ore box under the chute with E. Either pilot can top up the same drill. Hold your oil canister and aim at the tripod. Step closer until Add shows how many grams you can pour. Press E to pour. The rest stays in your canister. Check the oil level in millilitres beside the depth.",
    },
    {
      picture: {
        src: "/tripod-box.webp",
        alt: "The lip of the chute sits directly over the open ore box.",
      },
      // Runtime/Journey.cs, GroundTripod.cs (Capture, Restore), CrewFreight.cs.
      heading: "Listen for ore",
      body: "Stow the canister and watch the depth. Even aboard ship you can hear the bit change from a fast chatter in rock to a steady ring in ore. Fit another rod at each metre. At Change box, you or a crewmate can swap the ore box under the chute. Leave the tripod standing to resume at the same depth when you reload. Aim low and press E to fold it.",
    },
  ],
};
