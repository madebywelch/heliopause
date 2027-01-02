// Runtime/HomeCraft.cs (HomeRecipe.Choices, Destination), HomeBuild.cs.
// Runtime/JourneyStart.cs and OreDisplay.cs (OpenOreScanner), HelmLook.cs.
import { omitted } from "../../lib/game";
import { pump, wells } from "../../lib/ground";
import { round } from "../../lib/source";
// Facts: lib/ground.ts, from Pools.cs and WellState.cs. Steps: docs/flight-guide.md, Drilling.cs
// (level ground, 3,000 m), FreightEconomy.cs (ship services).
// Runtime/FreightBoard.cs.
export default {
  name: "Oil and brine",
  keywords: [
    "fluids",
    "petroleum",
    "oil canister",
    "salt water",
    "oil pump",
    "pillow tank",
    "suction limit",
    "tank full",
    "no oil at hose",
    "pump not working",
  ],
  since: "0119",
  changed: "0549",
  related: [
    "swift",
    "turnstone",
    "wells",
    "tripod-drill",
    "oil-tank",
    "sealing-foam",
    "ores",
    "vesper",
    "ochre",
  ],
  summary: "Light oil lies in Vesper’s basins and lithium brine beneath Ochre’s low salt flats.",
  action:
    "Fill a canister by hand or print an Oil pump aboard Swift to collect oil in a pillow tank.",
  facts: [
    ...(pump
      ? [
          ["Oil pump, flow", String(pump.flow), "L/s"],
          ["Oil pump, power from ship", String(pump.kw), "kW"],
          ["Pillow tank holds", round(pump.litres), "L"],
          ["Empty pillow tank fills in", `about ${round(pump.minutes)}`, "min"],
        ]
      : [omitted]),
    ...(wells
      ? [
          ["Shallow oil", `${wells.oil.shallow} to ${wells.oil.deep}`, "m"],
          ["Deep oil near the seep on new flights", String(wells.prospect), "m"],
          ["Brine, depth", String(wells.brine.depth), "m"],
          ["Oil, first flow", round(wells.oil.flow), "L/s"],
          ["Brine, first flow", round(wells.brine.flow), "L/s"],
          [
            "Turnstone, full oil load",
            `${round(wells.oil.litres)} L,`,
            `${round(wells.oil.kg)} kg`,
          ],
          [
            "Turnstone, full brine load",
            `${round(wells.brine.litres)} L,`,
            `${round(wells.brine.kg)} kg`,
          ],
        ]
      : [omitted]),
  ],
  hero: {
    src: "/turnstone.webp",
    alt: "Turnstone stands on four legs in a meadow, with an orange drill tower amidships.",
  },
  sections: [
    {
      // Runtime/Drilling.cs (Starter, Seep), Shore/Lodes.hlsl (SeepFilm).
      // Runtime/Footfalls.cs (Release).
      heading: "The first oil seep",
      body: "On Vesper, look beside your first landing spot for black oil bubbling between the stones. Dry grass marks the edge of the seep. On foot, listen for pops within 6 m of the vent. They stop while Turnstone pumps this bed. Step in it and your boots squelch. The sticky sound fades over three more steps. Shallow water or a ladder cuts it short. The bed lies under the landing spot itself. As Turnstone pumps oil out of the bed, the wet patch shrinks.",
      picture: {
        src: "/oil-seep.webp",
        alt: "Black oil pools between Swift’s landing foot and the grass on Vesper.",
      },
    },
    {
      // Runtime/Substance.cs (Print.Table), Items.cs (OilCapacity), GroundHand.cs (Dip), HeldTools.cs, CarryCasting.cs, OilCan.cs, CrewHose.cs, CanSound.cs, Soundscape.cs.
      heading: "Fill an oil canister",
      body: "As captain, print an Oil canister from 3 steel aboard ship. Guests can fill canisters here too. On foot, aim at any wet part of the seep within 2.5 m. The wet edge works too. At “Approach the seep”, step closer. At “Aim further in”, move your aim towards the centre. When “Fill canister” appears, hold the left mouse button or R2. Watch the oil climb your clear hose or a crewmate’s. The bubbles go quiet, the canister gulps and the prompt counts up in litres. After about 4 seconds you’ll see “Canister full” at 20 L. The oil comes from the same bed as the drill.",
      picture: {
        src: "/0500-seep.webp",
        alt: "The hose dips into the wet edge of a black seep. Both the prompt and the canister read 2.0 L.",
      },
    },
    {
      // Runtime/Substance.cs (canister card), GroundTripod.cs (Prompt, Accept), Items.cs (DrillMl).
      heading: "Top up the tripod drill",
      body: "Hold the canister and aim at the tripod’s oil inlet. When Add shows how many grams will fit, press E. The drill holds just 100 mL. Store the rest in an Oil tank at home to free the canister.",
      picture: {
        src: "/tripod-oil.webp",
        alt: "A pilot tips a white canister beside the upright rod of a tripod drill.",
      },
    },
    {
      // Runtime/HomeBoard.cs (OilPrompt, ShowOil), CanSound.cs (Draw), HomeShape.cs (OilLimit), CrewWells.cs (TopUp).
      heading: "Store oil at home",
      body: "Open Craft in your pack and make an Oil tank. Equip the 50 L tank from your belt and place it on a clear floor. Aim your canister at the red inlet. Tap E for the action shown. When you can pour or draw, hold E and release on Draw to fill the canister. A quiet gulp tells you oil reached the canister. Oil also goes into foam refills and Dray orders.",
      picture: {
        src: "/oil-tank.webp",
        alt: "A pilot tips a white canister over the red inlet of a floor tank.",
      },
    },
    {
      // Runtime/Rungs.cs (NeedsStrap, Canister).
      heading: "Climb with the canister",
      body: "Walk up to the side ladder with the canister in hand. It swings onto your back as you climb, leaving both hands free for the rungs.",
      picture: {
        src: "/doors-canister.webp",
        alt: "A pilot climbs towards an open door with a white oil canister strapped across the pack.",
      },
    },
    {
      // Runtime/Substance.cs (Print.Table), GroundPump.cs (PumpTick, Cable, Apply, Inspect), HomeLedger.cs (HomeCable.Length).
      heading: "Print an oil pump aboard Swift",
      body: "At Swift’s printer, choose Oil pump. Print it for 6 steel, 2 wire and 2 carbon. Choose Take.\nPark Swift with a free ship socket within 30 m of the pump site. If the shelter uses that socket, unplug its cable at Swift and stow it at the shelter door. If a tripod uses it, fold the tripod. Equip the pump from your belt. Aim at level ground beside a black seep on Vesper. Press E or Square to place the pump and pillow tank together.\nChoose a wet spot 0.6 to 8 m from the pump. Step within 4 m of the spot. Aim at the oil and press E or Square to lay the hose. Aim at the hose end and press again to plug in. Look for the thin cable from the switch box on the motor to Swift. Listen for the click at Swift’s socket. Look for “5 L/s” and a rising litre count at the tank. Swift supplies 2 kW.\nAway from a seep, lower the hose into a hole drilled to shallow oil.",
      picture: {
        src: "/oil-pump.webp",
        alt: "A silver frame surrounds the pump motor. The black hose lies coiled beside it.",
      },
    },
    {
      // Runtime/GroundPump.cs (PumpTick, Inspect, PumpStep), GroundPumpView.cs (Show), GroundGear.cs (Fill).
      heading: "See if the oil pump is running",
      body: `Aim at the pump or its pillow tank from within 3 m.\n“5 L/s”: listen for a click as the pump starts. The litres climb and the flat tank swells.\n“Tank full”: the pump stops and uses no power.${pump ? ` The tank holds ${round(pump.litres)} L.` : ""} Fill a canister from it and the pump starts again.\n“No oil at hose”: if you hear the pump gulp air, check the hose tip. The wet patch has shrunk away from the hose or the bed is empty. Press E or Square at the pump to unplug, then again to lift the hose. Lay it nearer the middle of the patch and plug in again.\n“No power”: plug the cable into Swift.\n“No ship power”: Swift’s battery is down to 1%. Charge it and the pump starts again.`,
      picture: {
        src: "/oil-pillow.webp",
        alt: "The grey pillow tank lies swollen with oil beside the running pump. Orange straps cross it.",
      },
    },
    {
      // Runtime/CrewWells.cs (Operate, Port, Supply, Left), GroundPump.cs (Cable, KW), HomeLedger.cs (HomeCable.Length).
      heading: "Power the oil pump on a local crew server",
      keywords: ["low power", "cable pulled loose", "free port"],
      body: "At “Plug power cable into host ship”, the host’s ship supplies the 2 kW. On a dedicated server, the ship of the pilot who plugs in supplies the power. Park with a free power port within 30 m of the pump. If the ship runs low on charge, recharge it. If it moves out of reach, park closer and plug in again. To free the socket, press E or Square at the pump. If you’re holding a power cable, stow it at the shelter socket or power post first.",
      picture: {
        src: "/oil-pump-cable.webp",
        alt: "A thin power cable runs from the pump across the open hole towards the ship. The thick oil hose hangs into it.",
      },
    },
    {
      // Runtime/OreSweep.cs (Echo.Warning) and OreDisplay.cs.
      // Runtime/Landmark.cs (DepositSigns), OreDisplay.cs (OnScope).
      heading: "Find a bed",
      body: "At the helm, press Tab to send a pulse. Use Ore mode, the starting setting for a new journey. Select a ring on the Ore screen, on the right in Swift. Beside the name, a drop means oil. A drop above a wavy line means brine. NEEDS TURNSTONE means your ship can spot the bed but cannot drill it. TOO DEEP means even Turnstone’s pipe falls short. In the Turnstone, the WELL screen also names the nearest bed within 3 km while you fly below 3,000 m.",
      picture: {
        src: "/well-reservoir.webp",
        alt: "A blue drop beside LIGHT OIL identifies a bed 18 m deep directly beneath Swift.",
      },
    },
    {
      // Runtime/RigSound.cs and WellState.cs.
      heading: "Drill with Turnstone",
      body: `Land on level ground with all four feet down and press DRILL. ${wells ? `In a bed ${wells.first} m down the first oil comes after about ${round(wells.time(wells.first) / 60, 1)} minutes. ` : ""}You can hear oil rise in the sight glass before it reaches the tanks. As the bed empties, the flow slows and the pitch drops. Turnstone can pump its load back into the bed. Press RECOVER and wait for the drill to come up before you take off.`,
      picture: {
        src: "/well-room.webp",
        alt: "Turnstone’s console stands beside the drill, a tall sight glass and racks of pipe.",
      },
    },
  ],
  // Runtime/GroundPump.cs (PumpTick, Apply), Items.cs (OilCapacity).
  drawing: {
    src: "/oil-pump.svg",
    alt: "The ship powers the pump. Oil flows from a seep or hole through the pump to the shared pillow tank.",
    caption:
      "Either pilot can press E at the pillow tank to fill a canister on their belt with up to 20 L. At “Empty the pillow tank into canisters to pack”, keep filling canisters until the tank reads zero. At the pump, press E to unplug, again to lift the hose and once more to return the pump and tank to your pack.",
  },
};
