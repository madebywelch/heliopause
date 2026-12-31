import { omitted } from "../../lib/game";
import { hose } from "../../lib/ground";
import { oreRate } from "../../lib/ores";
import { round } from "../../lib/source";
// Facts: lib/ground.ts, from GroundTool.cs, GroundHand.cs, GroundJudge.cs and GroundField.cs.
// Rules: GroundTool.Veto and docs/flight-guide.md. Vibration: HandsFeel.cs, Rumble.cs.
// Kinds of ground: GroundLive.cs (Stuff, Rock) and GroundStream.cs (Sound). Drawing: first 250 ms of Outdoors/RunningSand, Clump1 and Chip1, each scaled to its own peak.
// Substance.cs, Print.Table (cost, 3 s a bar). Runtime/WreckExit.cs, GroundHiss.cs, GroundHand.cs, GroundChange.cs, GroundField.cs.
export default {
  name: "Soil hose",
  keywords: ["shovel", "terraform", "digging"],
  since: "0081",
  changed: "0377",
  related: ["first-flight", "home", "ochre", "ores", "sealing-foam", "vesper-plants"],
  summary: "The soil hose digs, pours and levels the ground of every world.",
  action:
    "Outside, choose Dig at the top of the multi-tool wheel. If you were holding a button while switching tools, release it first. Hold the left button to take ground away and the right one to put it back.",
  facts: hose
    ? [
        oreRate ? ["Continuous digging in ore", `about ${oreRate}`, "kg/min"] : omitted,
        ["Reach", String(hose.reach), "m"],
        ["Width, set with the wheel", `${hose.narrow} to ${hose.wide}`, "m"],
        ["Canister", String(hose.holds), "m³"],
        ["Deepest cut", String(hose.deepest), "m"],
        ["Rock takes", `about ${round(hose.rockSlower)}`, "times as long as soil"],
      ]
    : [omitted],
  // Runtime/ToolCasting.cs (Mover) and MoverRig.cs.
  hero: {
    src: "/dig-hero.webp",
    alt: "The soil hose has two grips, a ring of lights around the wide nozzle and a clear canister partly filled with earth.",
  },
  drawing: {
    src: "/hose-sounds.svg",
    alt: "Sand makes a continuous sound. A clay clump makes a short pulse and a rock chip a briefer one.",
    caption:
      "A quarter of a second of each sound, shown at the same peak height. Listen for the gaps between clumps or chips. Sand runs without a break.",
  },
  sections: [
    {
      // Runtime/Inventory.cs (GripOffer, MakeGrip), GroundTool.cs, Substance.cs and Items.cs.
      heading: "Free three slots in a full pack",
      keywords: ["combine four tools", "missing button", "old save", "pack full"],
      body: "Carry a soil hose, Builder, life detector and field monocular. Step away from storage, press Tab and select the hose or Builder. Check the three slots marked Free, then click “Combine four tools”. The new tool starts in Dig where the hose was. You keep your soil and Level setting. The four tools weigh 12.3 kg either way.",
      picture: {
        src: "/0376-tools.webp",
        alt: "The monocular, detector and Builder are marked Free. The hose is marked Multi-tool.",
      },
    },
    {
      // Peak in each 5 ms of Audio/Resources/Suit/Claw{Dig,Scan,Build,Look}.wav, scaled per clip.
      heading: "Listen for the click",
      keywords: ["claw mode", "click"],
      body: "Each multi-tool mode has its own click. Build makes the shortest sound. Look lasts the longest.",
      picture: {
        src: "/claw-clicks.webp",
        alt: "Four sound traces on the same time scale. Build ends first, then Scan, Dig and Look.",
      },
    },
    {
      heading: "Print another",
      body: "Lost yours, or want one for a friend? The printer aboard ship makes a Soil hose from 6 steel and 2 circuits in about 24 seconds.",
      picture: {
        src: "/hose-print.webp",
        alt: "The ship’s printer lists its tools and shows a large picture of the Soil hose, 6 steel and 2 circuits.",
      },
    },
    {
      heading: "Dig",
      body: `${hose ? `Loose soil takes up more room than firm ground, so ${round(hose.holds / hose.swell)} m³ of hole fill the canister. ` : ""}The lamps at the nozzle show how full it is. After that you can still dig, but the soil is lost. Loose fill in a rock pit digs as fast as soil. Sweep the rounded edges of a cut to collect the last loose soil. On foot the controller stays still, even in rock. In a dune, listen for the hiss of dry sand sliding back in.`,
      picture: {
        src: "/dig-pit.webp",
        alt: "A pilot stands at the edge of a dug hole among ferns and grass.",
      },
    },
    {
      // Runtime/CrewHose.cs and MoverRig.cs (load and running light).
      heading: "Digging sounds",
      body: "Listen for soil rattling in the hose above the motor’s hum. The pitch drops when you pour it back. A thin stream of sand makes a low, steady hiss. Wet clumps of clay land with soft plops. Flat chips of rock make sharp clicks. You can see and hear another pilot dig and pour. Watch the level in their canister and the light running around the nozzle.",
      picture: {
        src: "/dig-kinds.webp",
        alt: "Three holes side by side: a fine thread of sand, round brown lumps of clay and flat grey chips of rock fly towards the hose.",
      },
    },
    // Runtime/GroundHand.cs (ironFace), GroundStream.cs (Iron, Jasper, Hematite).
    {
      heading: "Banded iron",
      body: "Aim the circle at the striped rock and hold the left button. Watch for red jasper and grey hematite chips flying into the nozzle.",
      picture: {
        src: "/hose-iron.webp",
        alt: "A stream of red and grey chips runs from a striped boulder to the soil hose in a grassy clearing.",
      },
    },
    {
      // Runtime/GroundLedger.cs (Retain), CrewGear.cs (CanDig), CrewTerrain.cs.
      heading: "Pour and level",
      keywords: ["flatten terrain", "level ground", "bank soil", "floor lifts"],
      body: "If you’re a guest, a pour that reaches the host after you leave Dig costs you no soil. Pour under your own feet and the ground lifts you. To bank soil against a finished wall or window, aim at the ground outside and pour along the wall. Crossing under the deck can lift the floor. To level, press R and hold the left button. High spots come down and low ones fill to the height where you began. Start on a slope and it keeps the slope.",
      picture: {
        src: "/dig-level.webp",
        alt: "A ship stands on the level floor of a wide pit cut into a hillside.",
      },
    },
    {
      // Runtime/DoorEarth.cs (Ajar, Spill, Bank). Swift in both views.
      heading: "Open a buried hatch",
      keywords: ["dirt on ceiling", "upside down", "ship overturned"],
      body: "Press E at the side hatch. Loose dirt falls with gravity. In the left picture Swift is upright and the dirt lands on the dark floor. On the right she’s upside down and it piles up on the pale ceiling.",
      picture: {
        src: "/0377-hatch.webp",
        alt: "Soil blocks Swift’s open hatch in both views. The orange handrail is on the right when upright and on the left when upside down.",
      },
    },
    {
      heading: "Free a buried ship",
      keywords: ["stuck underground", "dig out"],
      body: `If the frame is broken, brace it at the hatch with F first. At the helm, press I if the engine is off and hold Space to pull free. To dig out, aim the soil hose at the earth in the open hatch, hold the left button and walk forward. You can dig back in the same way. ${hose ? `The hose opens a passage at ${round(hose.walk[0], 1)} m/s in soil and ${round(hose.walk[1], 1)} m/s in rock. ` : ""}Soil and rock hold a roof. In Ochre’s deep dry sand the roof falls in, leaving an open trench. A parked ship does sink when you take the ground from under it.`,
      picture: {
        src: "/dig-tunnel.webp",
        alt: "The dark mouth of a shaft opens in the ground in front of the soil hose.",
      },
    },
  ],
};
