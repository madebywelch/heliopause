import { altKey } from "../../lib/platforms.mjs";
import { shipFacts } from "../../lib/ships";
import { terrainRadar } from "../../lib/start";

// Runtime/ShipType.cs (Heron, Layout.Builder), ShipMass.cs and ProximityFlight.cs (heronDraft).
// Runtime/Expedition.cs (seat prompts), DrayScreens.cs (Frame, Payload, Jacks).
export default {
  name: "Heron",
  keywords: ["construction ship", "building ship"],
  order: 9.5,
  ship: {
    work: "Base building",
    profile:
      "M0 8Q0 4 12 4H16L17 1H22L23 4H62L63 1H70L71 4H75Q82 4 87 8H92Q100 9 100 17L97 21H76L73 10H70V14H68V28L71 29V30H62V29L65 28V14H63V10H54V13H28V10H23V14H21V28L24 29V30H15V29L18 28V14H16V10H5Z M90 10H94Q98 11 98 17H90Z M63 1V0H70V1Z M17 1V0H22V1Z",
  },
  since: "0199",
  changed: "0470",
  summary: "Heron is a base builder with a lifting frame under the long spine behind the cabin.",
  action: "Use the crane remote to lift an ore box, fly it to another site and set it down.",
  facts: shipFacts("Heron"),
  related: ["creative", "first-flight", "dray", "freight", "home", "pad", "sealing-foam"],
  hero: {
    src: "/heron.webp",
    alt: "Heron stands in the snow on Lumen with a lifting frame between its tall landing legs.",
  },
  sections: [
    {
      // Runtime/KeyMap.cs (F4), Creative.cs (Block, Choose, Input), ShipPlacement.cs (ShipChoice, ShipSite),
      // CreativePlacement.cs (Aim, DrawPlacement).
      // Runtime/DrayBoarding.cs (TickLadder), Rungs.cs.
      heading: "Place and board Heron in Creative",
      keywords: ["side hatch"],
      body: "Walk outside with your hands free and press F4. Under Ships, choose Heron and select Aim to place. Aim at dry, level ground. When the outline turns green and you see “Ready to place”, click. Press Esc twice. Face the side door and press E. When the ladder drops, face the rungs and hold W to climb into the airlock. Walk out through the open door to leave. You’ll turn and climb down backwards.",
      picture: {
        src: "/heron-ladder.webp",
        alt: "A slim ladder reaches the snow below Heron’s open side door.",
      },
    },
    {
      // Runtime/EngineeringDoor.cs, OpenDoor.cs, ShipAir.cs (HeronDoors).
      heading: "Through the airlock",
      body: "In the panelled airlock, face either framed door and press E to open or close it. Both can stay open. In space or on Cinder, close the inner door before opening the outer door to keep air in the cabin and bunk.",
      picture: {
        src: "/heron-lock.webp",
        alt: "From the cabin, the green inner door stands open on the left. The white outer door is shut.",
      },
    },
    {
      // Runtime/Expedition.cs, HeronWalls.cs, Berth.cs and Tools/Tests/Look/HeronViews.cs.
      heading: "Climb to the bunk",
      body: "The bunk sits above the cabin. Face the ladder and press E at Climb up to the bunk. You’ll pass through the floor hatch and lie down under a small window. The reading lamp lights the pillow and sheets. Press E again to climb back down.",
      picture: {
        src: "/heron-bunk.webp",
        alt: "A patch of sky through the oval window above Heron’s bunk.",
      },
    },
    {
      // Runtime/HeronModel.cs, MakerPlaces.cs and MakerPrinter.cs.
      heading: "Find the printer",
      body: "Face the helm. Follow the wooden bench on your right away from the bunk ladder. The shelf stops short of the printer pipes. Follow them to the bolted box on the wall. When you print a foam refill, look for the oil canister on the bench beside the printer.",
      picture: {
        src: "/heron-bench.webp",
        alt: "A short shelf hangs above the workbench between the bunk ladder and the printer on the right.",
      },
    },
    {
      // Runtime/FoamFiller.cs (Aim, UseHolder, Tick), ShipType.cs (Foam).
      heading: "Grab the foam gun",
      keywords: ["foam holder", "foam socket", "hull breach", "air leak"],
      body: "Look above the wooden bench, between the bunk ladder and the printer. Tap E or Square to take it and hang it back the same way. It refills in the holder while the ship’s supply lasts.",
      picture: {
        src: "/0384-gun-heron.webp",
        alt: "The white foam gun hangs on the wall just above Heron’s wooden bench, beside the blue foam tube.",
      },
    },
    {
      heading: "Take the helm",
      keywords: ["ship float", "water landing"],
      body: "Face the seat by the front windows and press E at Take the helm. Press F to get up. On water the forward cabin keeps Heron afloat. The heavier the load, the lower she sits.",
      picture: {
        src: "/heron-cabin.webp",
        alt: "The pilot’s chair sits between a worktop and a green door, facing the ice.",
      },
    },
    {
      // Runtime/Avionics.cs (AirOnFlight), AirPlan.cs (AirFault), OpenHold.cs (DoorLoad).
      heading: "Find a door leak",
      keywords: ["airlock", "seal lost", "door bent"],
      body: `At the helm, hold ${altKey} and click AIR + H2O on the flight screen. Look for a red ring on the plan. If LOCK reads LEAK, close the inner door to keep air in the cabin. Seal the tear with foam and check the plan for a blue ring. Choose FLIGHT to return.`,
      picture: {
        src: "/0470-leak.webp",
        alt: "Heron’s air panel marks a bent door in red. The lock leaks while the cabin and store read OK.",
      },
    },
    ...terrainRadar,
    {
      // Runtime/HeronModel.cs (Jog), HeronCrane.cs and CraneFreight.cs.
      heading: "Take the crane remote",
      body: "Settle on level ground with all legs down. Press L if the legs are up before landing. Stop the engines but leave power on. With free hands, face the aisle side of the rear seat and press E at Take the crane control. On MASS, the bar turns amber above 90% of the rated load and red above the limit. SUPPORTS shows each leg separately. Check LADDER for UP, DOWN or MOVING.",
      picture: {
        src: "/heron-crane.webp",
        alt: "Three screens around the rear window overlook the lifting frame.",
      },
    },
    {
      // Runtime/HeronModel.cs (Jog), Hands.cs (Haul), CraneFreight.cs and Expedition.cs (HelmAction).
      heading: "Line up the frame",
      body: "Press V to switch between walking and the overhead view. Move with WASD and lower with Ctrl. Once LINE passes 1 m, turn with the left and right arrows. On a controller, use R3 to switch views, the left stick to move, L2 to lower and D-pad left or right to turn. Centre the frame over your ore box on level ground.",
      picture: {
        src: "/heron-jog.webp",
        alt: "The empty lifting frame seen from above with the lamp at its centre.",
      },
    },
    {
      // Runtime/CraneFreight.cs (DriveFrame, FrameFloor, FrameRated), Hands.cs, HeronModel.cs (Parked), DrayScreens.cs (Frame).
      heading: "Fly with an ore box",
      body: "At GRAB, hold F or Square. The frame aligns and lifts the box. At OVER LIMIT, check both the crane rating and the ship’s remaining payload. Hold Space or R2 to bring the frame home. Look for PINNED with LINE at 0.00 m and no offset or rotation. An empty frame reads STOWED. Press E or Circle in the overhead view to return the remote before takeoff.",
      picture: {
        src: "/heron-grab.webp",
        alt: "Blue corners bracket an ore box beside the F GRAB prompt in Heron’s overhead view.",
      },
    },
    {
      // Runtime/CraneFreight.cs (AimCrane, FrameBlocked, DriveFrame), CrewCrane.cs (Driver), ShipCargo.cs (Machine).
      heading: "Share the crane and resume a lift",
      body: "A guest can work the crane from the cabin while the captain stays aboard. If the remote is in use, the prompt names the operator. To hand over, press E in the overhead view. The next operator takes the remote at the rear seat. Choose Continue after saving mid-lift and the ore box still hangs from the frame.",
      picture: {
        src: "/heron-suspended.webp",
        alt: "Four lines hold the ore box above its shadow. Heron’s overhead view shows F SET DOWN.",
      },
    },
    {
      // Runtime/CraneFreight.cs (RoofTarget call), CraneGreenhouse.cs (DriveRoof, RoofClear).
      heading: "Fly a greenhouse in solo play",
      body: "Clear people and cargo from your finished greenhouse. Line up all four pins over the roof and hold F at Grab greenhouse. Raise the frame until pinned before flying. Fly it to your home or line up over the original paving and hold F at Return greenhouse.",
      picture: {
        src: "/heron-return.webp",
        alt: "Heron’s lifting frame holds the greenhouse just above its glowing outline on the pad.",
      },
    },
    {
      // Runtime/CraneGreenhouse.cs (JoinTarget, DriveRoof), HomeLedger.cs (GreenhouseEdge), CraneSight.cs (Corner).
      heading: "Join a greenhouse to your home",
      keywords: ["Align both ends", "Clear the footprint", "Need a plain wall at the door"],
      body: "In solo play, turn the long side parallel to two outside panels of your home. The door needs a plain wall. The other panel can be a wall or window. Remove anything hanging on either panel. Line up all four pins over the outline on firm, unpaved ground. In the last half metre, the crane camera picks the pin farthest from its socket. Centre the white dot in the ring. Amber turns teal when the frame fits. At Set down, hold F until the frame releases the roof.",
      picture: {
        src: "/0291-align.webp",
        alt: "A green outline marks both ends of the room below the greenhouse hanging from Heron.",
      },
    },
    {
      heading: "Set the box down",
      body: "Land, stop the engines and take the remote again. Lower the box over dry, level ground. At NO ROOM, move clear of obstacles and other boxes. Hold F or Square at SET DOWN, then raise the empty frame all the way before starting the engines.",
      picture: {
        src: "/tool-box-ground.webp",
        alt: "Two ore boxes stand clear of each other on level ground.",
      },
    },
  ],
  drawing: {
    src: "/heron-lift.svg",
    alt: "The four sling lines meet the box under the frame. Raise it to the hull for flight and lower it to clear ground after landing.",
    caption: "Keep holding Grab through alignment and lift. Release it before the next Set down.",
  },
};
