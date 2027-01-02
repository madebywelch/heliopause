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
  // Runtime/Footing.cs calls SoilMotor.ClearView after crouch and sway.
  changed: "0553",
  related: ["first-flight", "home", "ochre", "ores", "sealing-foam", "vesper-plants"],
  summary: "The soil hose digs, pours and levels the ground of each planet and moon.",
  action:
    "Outside, choose Dig at the top of the multi-tool wheel. If you were holding a button while switching tools, release it first. Tap the left mouse button for a rounded bite. Hold it to dig where you look, even as you walk. Turn the mouse wheel to set the width.",
  facts: hose
    ? [
        oreRate ? ["Continuous digging in ore", `about ${oreRate}`, "kg/min"] : omitted,
        ["Reach", String(hose.reach), "m"],
        ["Width, set with the wheel", `${hose.narrow} to ${hose.wide}`, "m"],
        ["Level passage", `${hose.passageWidth} wide × ${hose.passageHeight} high`, "m"],
        ["Canister", String(hose.holds), "m³"],
        ["Deepest cut", String(hose.deepest), "m"],
        ["Dig in soft soil", String(hose.digging[0]), "m/s"],
        ["Dig in broken rock", String(hose.digging[1]), "m/s"],
        ["Dig in firm basalt", String(hose.firm), "m/s"],
        ["Dig in dense rock", String(hose.dense), "m/s"],
        ["Level a patch of rock", `about ${round(hose.rockSlower)}`, "times as long as soil"],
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
      // SoilMotor.cs (IntoBank), ClawRig.cs (ReadClaw), Leap.cs (Catch), Hands.cs (Act.Jump).
      // Runtime/GroundJudge.cs, HomeLedger.cs (Undercuts), GroundTool.cs (Hint).
      heading: "Aim the cut",
      keywords: ["Something stands here", "Dig farther away"],
      body: `Loose clumps tumble into the hose and collect around the rim. Below the soil, broken rock gives way to firm basalt and then dense rock. These digging speeds are for the basic tool. An upgrade cuts 25% faster.\nKeep holding Dig if the tool glows and stops. It cools for two seconds and starts again. Mining exposed ore, cutting trees and using Level don’t heat the tool.\nThe side view on the left of the ring shows the angle and depth of the next bite. Aim down for a pit or straight ahead for a tunnel. “Something stands here. Dig farther away” means the hose stopped before it could pull soil from under a floor, a power post or another machine in the yard. Aim farther from it and try again.\nTo climb out of a pit up to 2 m deep, walk into the wall and tap Space or Cross. On a high ledge, both hands catch the rim. Wait until you’re up to use the tool again. If you can’t reach the rim, step back and dig a ramp. ${hose ? `Loose soil takes up more room than firm ground, so ${round(hose.holds / hose.swell)} m³ of hole fill the canister. ` : ""}When the multi-tool reads SOIL, the ring around the volume in m³ shows how full the canister is. At FULL the ring turns amber. On a separate hose, watch the lamps at the nozzle. When the canister fills, the hose keeps cutting. Extra soil falls back into the cut and is lost. Hold the right mouse button to pour some out, then dig again to collect soil. Loose fill in a rock pit digs as fast as soil. Sweep the rounded edges of a cut to collect the last loose soil. On foot the controller stays still, even in rock. In a dune, listen for the hiss of dry sand sliding back in.`,
      picture: {
        src: "/pit-aim.webp",
        alt: "Rock chips fly from the aiming circle at the bottom of a steep pit.",
      },
    },
    {
      // GroundHand.cs (Passage, Even, Bore, Pace), Footing.cs (walking speed).
      heading: "Level a patch or cut a ramp",
      keywords: ["flatten terrain", "level ground", "graded path", "ramp", "tunnel"],
      body: `Press R for Level. For a flat patch, stand still as you press the left button. Keep holding and sweep to cut high spots and fill low ones. Start on a slope to keep its angle. For a passage, aim down at the ground or at a nearby wall. Walk forward before you press and hold the left button. Look up to climb or down to descend. The ramp stays gentle enough to walk. If a building survey is active, Level follows the survey plane instead. ${hose ? `You can follow the cut at up to ${round(hose.walk[0], 1)} m/s in soil and ${round(hose.walk[1], 1)} m/s in rock. ` : ""}Press R again to dig freely.`,
      picture: {
        src: "/dig-level.webp",
        alt: "A ship stands on the level floor of a wide pit cut into a hillside.",
      },
    },
    {
      // Runtime/Inventory.cs (GripOffer, MakeGrip), GroundTool.cs, Substance.cs and Items.cs.
      heading: "Free two slots in a full pack",
      keywords: ["combine three tools", "missing button", "old save", "pack full"],
      body: "Carry a soil hose, life detector and field monocular. Step away from storage, press Tab and select the hose. Check the two slots marked Free, then click “Combine three tools”. The new tool starts in Dig where the hose was. You keep your soil and Level setting. The three tools weigh 9.7 kg either way.",
      picture: {
        src: "/soil-stream.webp",
        alt: "Clumps of soil stream out of a shallow pit from the centre of the aiming circle.",
      },
    },
    {
      // Peak in each 5 ms of Audio/Resources/Suit/Claw{Dig,Scan,Look}.wav, scaled per clip.
      heading: "Listen for the click",
      keywords: ["multi-tool mode", "click"],
      body: "Each multi-tool mode has its own click. Scan makes the shortest sound. Look lasts the longest.",
      picture: {
        src: "/mode-menu.webp",
        alt: "A shovel marks Dig above Cancel, an eye marks Look on the left and three arcs mark Scan on the right.",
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
      // Runtime/CrewServer.cs (GroundJudge.Tick), CrewHose.cs (Dispose).
      // Runtime/GroundLedger.cs (Retain), CrewGear.cs (CanDig), CrewTerrain.cs.
      // Runtime/CrewHose.cs and MoverRig.cs (load and running light).
      heading: "Pour soil and listen for the flow",
      keywords: ["bank soil", "floor lifts"],
      body: "Hold the right mouse button to pour. If you’re a guest, a pour that reaches the host after you leave Dig costs you no soil. Pour under your own feet and the ground lifts you. To bank soil against a finished wall or window, aim at the ground outside and pour along the wall. Crossing under the deck can lift the floor. Listen for soil rattling in the hose above the motor’s hum. The pitch drops when you pour it back. A thin stream of sand makes a low, steady hiss. Wet clumps of clay land with soft plops. Flat chips of rock make sharp clicks. You can see and hear another pilot dig and pour. Watch the level in their canister and the light running around the nozzle.\nOn a crew server, the last bite of soil reaches your canister even after you release Dig. You can quit while another pilot is still mining.",
      picture: {
        src: "/dig-kinds.webp",
        alt: "Three holes side by side: a fine thread of sand, round brown lumps of clay and flat grey chips of rock fly towards the hose.",
      },
    },
    {
      // Shore/Strata.hlsl, BasaltFrag.hlsl.
      heading: "Read the pit wall",
      body: "Look for roots near the rim. Below the round stones in the soil, look for cracked layers of rock at the foot of the wall. In Vesper’s terrain preview, loose basalt drops into the pit if you dig the soil out from under it. To check a seam, switch to Scan and aim at the exposed rock.",
      picture: {
        src: "/0522-soil.webp",
        alt: "Seen from inside a pit, a pale layer full of stones lies between dark topsoil and solid rock.",
      },
    },
    {
      // Runtime/GroundHand.cs (belowLip, night cut raycast, SupportsFloor).
      heading: "Work light in a pit",
      body: "Step into a pit. Once your feet are more than 60 cm below the original ground level, your work light comes on automatically. At night, aim the tool down from the rim. The beam brightens on a cut wall up to 6 m away. With the tool put away in daylight, the beam stays dim at the rim and brightens as your eyes drop below it.",
      picture: {
        src: "/0445-rim.webp",
        alt: "Light grazes the edge of the pit. Small stones stand out against the soil below a red and grey iron outcrop.",
      },
    },
    // Shore/BasaltFrag.hlsl (bankBounce and lamp attenuation on cut rock).
    // Runtime/GroundHand.cs (ironFace), GroundStream.cs (Iron, Jasper, Hematite).
    {
      heading: "Banded iron",
      body: "Follow the red and grey bands around chipped corners and down the pit wall. Your work light keeps them visible even at arm’s length. Aim the circle at a red band and hold the left mouse button. Watch for red jasper and grey hematite chips flying into the nozzle.",
      picture: {
        src: "/0444-iron.webp",
        alt: "The work light picks out curved red and grey bands beneath the rim of an iron pit.",
      },
    },
    {
      // Runtime/DoorEarth.cs (Ajar, Spill, Bank). Swift in both views.
      heading: "Open a buried door",
      keywords: ["buried hatch", "dirt on ceiling", "upside down", "ship overturned"],
      body: "Press E at the side door. Loose earth starts falling only when the door slides fully clear. In an upright Swift it lands on the dark floor. If she’s upside down, it piles up on the pale ceiling.",
      picture: {
        src: "/0377-hatch.webp",
        alt: "Soil blocks Swift’s open door in both views. The orange handrail is on the right when upright and on the left when upside down.",
      },
    },
    {
      // Runtime/Burial.cs (Funnel, Loosen, Slump, ComeFree), Avionics.cs.
      heading: "Free a buried ship",
      keywords: ["stuck underground", "dig out"],
      body: "At the helm, press I if the engine is off and hold Space to pull free. Even when the whole ship is underground, soil falls back into the hole as the hull rises. Steady the ship as it swings free. To dig out instead, take the soil hose to the side door.",
      picture: {
        src: "/drawing-0468-recovery.webp",
        alt: "Hold Space with the engines running. As BURIED changes to BREAKING FREE, soil settles beneath the rising hull.",
      },
    },
    {
      heading: "Dig a way out on foot",
      body: "With the soil hose selected, stand at the open door and hold the left button on the earth blocking it. Once there’s room to stand outside, walk through. To cut a ramp out, release the button, press R for Level and walk toward the wall before you hold the left button again. Soil and rock hold a roof. In Ochre’s deep dry sand the roof falls in, leaving an open trench. A parked ship does sink when you take the ground from under it.",
      picture: {
        src: "/dig-tunnel.webp",
        alt: "The dark mouth of a shaft opens in the ground in front of the soil hose.",
      },
    },
  ],
};
