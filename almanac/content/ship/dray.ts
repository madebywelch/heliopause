import { photos } from "../../lib/home";
import { shipFacts } from "../../lib/ships";
import { terrainRadar } from "../../lib/start";

// Runtime/ShipType.cs, ShipMass.cs, Expedition.cs, CraneFreight.cs and LandingStruts.cs. EngineDray.ogg.
// Runtime/CrewCrane.cs, CraneVehicle.cs, ShipCargo.cs (OfferLash), CaseLash.cs, DriveVoices.cs.
export default {
  name: "Dray",
  keywords: ["heavy freighter", "cargo ship", "haul vehicles", "payload capacity"],
  order: 8,
  ship: {
    work: "Heavy freight",
    profile:
      "M0 6H17L20 3 66 0 72 6H91L97 15 91 20H79V23H100V25H74V29H76V30H68V29H70V25H20V14H10V29H13V30H5V29H7V14H0Z M85 8H90L95 15H86Z M21 5H64V8H21Z",
  },
  since: "0067",
  changed: "0469",
  summary: "Dray is a heavy hauler with an overhead crane inside the hold.",
  // Runtime/FreightBoard.cs (IronOrder).
  action:
    "Use the crane to lift cases and vehicles, or haul banded iron to Lumen for building crates.",
  facts: shipFacts("Dray"),
  related: [
    "freight",
    "lumen",
    "ores",
    "drover",
    "cellarer",
    "kestrel",
    "home",
    "robot",
    "pad",
    "turnstone",
    "solar-panel",
    "sealing-foam",
  ],
  hero: {
    src: "/dray.webp",
    alt: "Dray at low sun with an orange frame around the hold and a white cab out front.",
  },
  sections: [
    // JourneyRecord.TransferSounder
    {
      heading: "Returning to an old journey",
      body: "If Continue puts you aboard Dray in place of a retired ship, your belongings came with you. Look to the left of the hold as you face the nose for parked vehicles. Secured freight sits on the right.",
      picture: {
        src: "/dray-deck.webp",
        alt: "Vehicles parked under the crane rail in Dray’s hold.",
      },
    },
    {
      // Runtime/HomeShipOrder.cs (DrayBerth) and HomeBoard.cs.
      heading: "Check the berth at home",
      // Runtime/HomeShipOrder.cs (Start, Return), FreightBoard.cs (TurnstoneBars).
      body: "Centre the Builder’s free Dray outline on a finished deck 36 m long and 18 m wide. A slope is fine if it runs evenly across the whole deck. Even one missing plate blocks the order. Press E at the beacon when Order a Dray appears. Pressing F at an empty beacon ties up the berth and 40 hard alloy bars until you cancel the Turnstone plan. To supply Dray, press E to open the tray, load it and press F to contribute. One builder robot lays the keel and landing legs, raises the ribs and fits the decks, tanks and outer skin. Hull complete means the ship still needs wiring, engines and a helm.",
      picture: photos.keel,
    },
    {
      // Runtime/HomeBoard.cs, HomeShipOrder.cs (Feed, Aft, Carrier), HomeYard.cs (Run).
      heading: "Wire the hull by hand",
      keywords: ["port hatch", "aft socket", "aft orange ring"],
      body: "Face the nose and go to the left side. Free your hands and press E at the loose plug by the port side door. Walk about 7 m toward the stern along the same side. Aim at the aft socket and press E. If you stray more than 10 m from the door or resume before connecting, pick up the plug at the door again.",
      picture: {
        src: "/0290-home-dray-wire.webp",
        alt: "A black cable runs from the open socket cover along the orange rail below Dray’s hull panels.",
      },
    },
    {
      // Runtime/HomeShipOrder.cs (Stations, Next), HomeBoard.cs (AimMount), ShipDelivery.cs and Expedition.cs.
      heading: "Fit the engines and helm",
      body: "After wiring, look under the aft orange ring on the port side. With free hands, aim at the mount and press E to fit the engines. Repeat on the starboard side. Climb the port steps into the cab and press E at the helm mount. At “Dray complete”, get everyone off the ship. Wait for “Dray ready”, then press E at the port side door to board. Connect the ship cable for power.",
      picture: {
        src: "/dray-skin.webp",
        alt: "The empty orange engine rings sit behind the dark side panels of a partly built Dray.",
      },
    },
    ...terrainRadar,
    {
      heading: "Choose a long clearing",
      body: "Listen for the deep electric drone from the cab near the nose. Press V to check the ground under the stern. Brake with H and level with R. If the gear is up, press L to lower it. Tap C to descend. A loaded Dray takes longer to stop. Brake early with X or H and watch for LANDED. Check for GEAR 4/4. Press L to fold the legs before a fast descent. Wind can tear them off.",
      picture: { src: "/dray.webp", alt: "Dray’s long hull rests on its landing legs." },
    },
    // Runtime/CrewSystems.cs, Engineering.cs, DrayPanel.cs, TouchBoard.cs and Expedition.cs.
    {
      heading: "When the engine won’t start",
      body: "Check the Drive switch at the helm. Drive circuit OPEN means propulsion is isolated. Guests see the same state as the pilot. Switch the circuit back to CLOSED before trying ignition again.",
      picture: { src: "/dray-helm.webp", alt: "Dray’s flight controls at the front of the cab." },
    },
    // Runtime/DrayWalls.cs, DrayRamp.cs, VehicleDrive.cs and Expedition.cs (ToggleCargoRamp).
    {
      heading: "Use the stern ramp",
      // Runtime/DrayRamp.cs (Bed).
      body: "Reverse the Drover down the ramp and drive it back up nose first. Park near a reel and press R to recharge a sealed Cellarer bed on the Drover. A loaded vehicle presses the foot of the ramp deeper into soft ground. Wind can drive rain up the open stern ramp. Clear the ramp and press E at the wall control beside it to close it.",
      picture: {
        src: "/dray-ramp.webp",
        alt: "The steel lip of Dray’s ramp rests in sand below the Drover and trike.",
      },
    },
    // Runtime/OpenDoor.cs, DrayBoarding.cs, BoardingLadder.cs and Rungs.cs.
    {
      // Runtime/WreckExit.cs (BelowSill, AimWreck, ClimbIn, Squeeze).
      heading: "Board by the side door",
      keywords: ["side hatch", "toppled Dray", "stranded", "closed door"],
      body: "Press E at the side door. The handrails slide out first, then the ladder drops if there’s room below the sill. Face the rungs and walk forward to climb. If Dray tips over and the ladder falls short, stand on the ground directly under the side door. Aim up at the bottom edge of the doorway and press E at “Climb aboard”. Even a shut door slides open to let you in. A case swings onto your back and returns to your hands when you stand. Close the door to tuck the ladder and rails back into the hull. In water you can also swim aboard at the stern with the side ladder down.",
      picture: {
        src: "/dray-ladder.webp",
        alt: "A narrow ladder reaches down from Dray’s open side door beside a landing leg.",
      },
    },
    {
      // Runtime/FoamFiller.cs (Aim, UseHolder, Tick), ShipType.cs (Foam).
      heading: "Grab the foam gun",
      keywords: ["foam holder", "foam socket", "hull breach", "air leak"],
      body: "Just inside the side door, look on the same wall beside the suits. The gun hangs above the foam socket. Tap E or Square to take it and hang it back the same way. It refills in the holder while the ship’s supply lasts.",
      picture: {
        src: "/0384-gun-dray.webp",
        alt: "The white foam gun hangs above the blue foam tube, between a hanging suit and a red and silver pipe.",
      },
    },
    {
      heading: "Take the crane",
      body: "Anyone in the crew can lift and park a trike or Drover. Leave the seat empty. Cases can stay on the Drover. Free your hands and press E at the crane control. Use W A S D to move, Space to raise and Ctrl to lower. Centre the hook over a case or the vehicle’s ring and hold F to grab it. At NO ROOM, clear the deck and ask crew to step back. Hold F again at SET DOWN.",
      picture: {
        src: "/dray-deck.webp",
        alt: "Two vehicles parked under the overhead crane rail on Dray’s cargo deck.",
      },
    },
    {
      // Runtime/CargoSolar.cs (ArrayLift, Transfer, ArrayHoist), HomeField.cs, HomeLedger.cs, CrewHomes.cs and CrewCrane.cs (TransferArray).
      heading: "Carry a solar array",
      body: "As a guest on a crew server, use your own Dray for both loading and building. Land within 60 m of the array and fully open the ramp. Raise the empty hook. At the array, press E to fold it and F to pack it onto the ramp. Use the crane to move the 900 kg pallet into the hold. Dray takes one array at a time. To build from it, set it back on the open ramp and release the hook.",
      picture: {
        src: "/solar-haul.webp",
        alt: "The crane lifts a folded solar array above Dray’s ramp with a Drover parked inside.",
      },
    },
    // Runtime/CaseLash.cs, VehicleLash.cs, Vehicle.cs, ShipCargo.cs, LashStraps.cs and Substance.cs (Print).
    {
      heading: "Strap it down",
      body: "Keep a cargo strap in your pack. On foot, aim at a case on the floor or a parked trike or Drover. Press L at Lash down. One orange band crosses a case. Four hold a vehicle, all from one strap. Guests can lash cases with their own straps. Only the host can lash vehicles.",
      picture: {
        src: "/dray-strap.webp",
        alt: "An orange strap holds a white case to the slotted rails in Dray’s hold, a loose case behind it.",
      },
    },
    // Runtime/LashStraps.cs (Return), CrewRequest.cs and CrewFreight.cs.
    {
      heading: "Print and reuse a strap",
      body: "The ship printer makes a cargo strap from 1 steel and 1 carbon. To get it back, press L at Undo the strap. Whoever releases a case keeps the strap, even a guest. If your pack is full, check the ship stores. If both are full, you lose the strap.",
      picture: {
        src: "/craft-strap.webp",
        alt: "A coil of orange webbing and a metal ratchet on the ship printer’s Cargo strap screen.",
      },
    },
    // HullHands.cs, RainContact.cs (Plate), DentableHull.cs and HullPlating.cs (WetSurface).
    // ShipCargo.cs (Knock, 8 m/s), OpenHold.cs (JoltVehicles, Slide), VehicleRoll.cs (Topple), VehicleDrive.cs (SlideOnDeck), CaseLash.cs (parked).
    {
      heading: "What a crash does",
      body: "Outside the hold, raindrops and your glove follow the dents in the plates. At 8 m/s or more, a collision can send a loose trike or Drover sliding across the deck. A hard sideways jolt can roll it over. A lashed one stays put. Getting in undoes the straps, so lash it again after every drive. You can park close to a lashed case: its strap runs round the vehicle to a free rail.",
      picture: {
        src: "/dray-vehicles.webp",
        alt: "A Drover stands in Dray’s hold, held by orange straps with steel ratchets hooked into the floor rails, a lashed trike behind it.",
      },
    },
  ],
  drawing: {
    src: "/crane.svg",
    alt: "Lower the hook over a case, lift it clear and travel across the hold before lowering it.",
    caption:
      "A heavy case off centre makes the parked ship lean and slows manual turns. Keep it near the centre.",
  },
};
