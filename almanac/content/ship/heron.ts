import { shipFacts } from "../../lib/ships";

// Runtime/WeatherDebug.cs (Choice), WayIn.cs, ShipType.cs (Heron, Layout.Builder) ShipMass.cs and ProximityFlight.cs (heronDraft).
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
  changed: "0224",
  summary: "Heron is a base builder with a lifting frame under the long spine behind the cabin.",
  action: "Fly from the nose or sit facing aft to move the empty lifting frame.",
  facts: shipFacts("Heron"),
  related: ["first-flight", "dray", "freight"],
  hero: {
    src: "/heron.webp",
    alt: "Heron parked on Lumen with a long open span between the landing legs.",
  },
  sections: [
    {
      // Runtime/DrayBoarding.cs (TickLadder), Rungs.cs.
      heading: "Board from the ground",
      body: "Press E at the side hatch. Once the white door slides clear, a narrow ladder drops below the sill. Face the rungs and walk forward into the airlock.",
      picture: {
        src: "/heron-ladder.webp",
        alt: "A slim ladder reaches the snow below Heron’s open side hatch.",
      },
    },
    {
      // Runtime/EngineeringDoor.cs (Held), Expedition.cs (InnerHatchHeld), Tools/Blender/heron/rooms.py (lock).
      heading: "Through the airlock",
      body: "Only one door opens at a time. Inside the lock, face the outer hatch and press E to close it. Turn to the green inner door and press E to slide it open. To leave the cabin, step into the lock and close the green door behind you. It slides tight against both sides of the frame before you can open the outer hatch.",
      picture: {
        src: "/heron-lock.webp",
        alt: "From the cabin, the green inner door stands open on the left. The white outer hatch is shut.",
      },
    },
    {
      // Runtime/Expedition.cs, HeronWalls.cs, Berth.cs and Tools/Tests/Look/HeronViews.cs.
      heading: "Climb to the bunk",
      body: "The bunk sits above the cabin. Face the ladder and press E at Climb up to the bunk. You’ll pass through the floor hatch and lie down under a small window. Press E again to climb back down.",
      picture: {
        src: "/heron-bunk.webp",
        alt: "A patch of sky through the oval window above Heron’s bunk.",
      },
    },
    {
      heading: "Take the helm",
      keywords: ["ship float", "water landing"],
      body: "In solo play on a planet, press F4 and choose Heron for a test flight on Vesper. Face the seat by the front windows and press E at Take the helm. Press F to get up. On water the forward cabin keeps Heron afloat. The heavier the load, the lower she sits.",
      picture: {
        src: "/heron-cabin.webp",
        alt: "Heron’s pilot seat faces the forward windows.",
      },
    },
    {
      // Runtime/HeronModel.cs (Jog).
      heading: "Move the empty frame",
      body: "Flying solo, settle on level ground with all legs down. Stop the engines but leave power on. Press E at Sit at the crane in the back of the cabin. Hold Ctrl to lower the frame. Move with WASD. Once LINE reads at least 1 m, turn with the left and right arrows. Hold Space until FRAME reads STOWED. On MASS, the bar turns amber above 90% of the rated load and red above the limit. SUPPORTS shows each leg separately. Press E again to stand.",
      picture: {
        src: "/heron-crane.webp",
        alt: "Three screens around the rear window overlook the lifting frame.",
      },
    },
  ],
};
