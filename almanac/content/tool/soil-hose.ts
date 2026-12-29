import { omitted } from "../../lib/game";
import { hose } from "../../lib/ground";
import { round } from "../../lib/source";
// Kinds of ground: GroundLive.cs (Stuff, Rock) and GroundStream.cs.
// Facts: lib/ground.ts, from GroundTool.cs, GroundHand.cs, GroundJudge.cs and GroundField.cs.
// Rules: GroundTool.Veto and docs/flight-guide.md. Vibration: HandsFeel.cs, Rumble.cs.
// Substance.cs, Print.Table (cost, 3 s a bar). Runtime/WreckExit.cs, GroundHiss.cs, GroundHand.cs, GroundChange.cs, GroundField.cs.
export default {
  name: "Soil hose",
  since: "0081",
  changed: "0185",
  related: ["ochre", "ores", "sealing-foam", "vesper-plants"],
  summary: "The soil hose digs, pours and levels the ground of every world.",
  action:
    "Press 7 outside. Hold the left button to take ground away and the right one to put it back.",
  facts: hose
    ? [
        ["Reach", String(hose.reach), "m"],
        ["Width, set with the wheel", `${hose.narrow} to ${hose.wide}`, "m"],
        ["Canister", String(hose.holds), "m³"],
        ["Deepest cut", String(hose.deepest), "m"],
        ["Rock takes", `about ${round(hose.rockSlower)}`, "times as long as soil"],
      ]
    : [omitted],
  hero: {
    src: "/dig-hero.webp",
    alt: "The soil hose points into a fresh hole in a meadow, its canister full of brown earth.",
  },
  sections: [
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
      body: `${hose ? `Loose soil takes up more room than firm ground, so ${round(hose.holds / hose.swell)} m³ of hole fill the canister. ` : ""}The lamps at the nozzle show how full it is. After that you can still dig, but the soil is lost. Sweep the rounded edges of a cut to collect the last loose soil. With a controller you feel the hose work, and rock shakes harder than soil. In a dune, listen for the hiss of dry sand sliding back in.`,
      picture: {
        src: "/dig-pit.webp",
        alt: "A pilot stands at the edge of a dug hole among ferns and grass.",
      },
    },
    {
      heading: "Read the stream",
      body: "Watch and listen to what flies into the nozzle. Sand hisses in as a thin, fast stream. Clay comes in wet clumps and rock in flat, clattering chips. Loose fill in a rock pit digs as fast as soil.",
      picture: {
        src: "/dig-kinds.webp",
        alt: "Three holes side by side: a fine thread of sand, round brown lumps of clay and flat grey chips of rock fly towards the hose.",
      },
    },
    {
      heading: "Pour and level",
      body: "Pour under your own feet and the ground lifts you. To level, press R and hold the left button: high spots come down and low ones fill to the height where you began. Start on a slope and it keeps the slope.",
      picture: {
        src: "/dig-level.webp",
        alt: "A ship stands on the level floor of a wide pit cut into a hillside.",
      },
    },
    {
      heading: "Tunnel",
      body: `Buried ship? Press E to open the side hatch. Aim into the earth, hold the left button and walk forward. You can dig back in the same way. ${hose ? `The hose opens a passage at ${round(hose.walk[0], 1)} m/s in soil and ${round(hose.walk[1], 1)} m/s in rock. ` : ""}Soil and rock hold a roof. In Ochre’s deep dry sand the roof falls in, leaving an open trench. A parked ship does sink when you take the ground from under it. Freight terminals stay clear.`,
      picture: {
        src: "/dig-tunnel.webp",
        alt: "The dark mouth of a shaft opens in the ground in front of the soil hose.",
      },
    },
  ],
};
