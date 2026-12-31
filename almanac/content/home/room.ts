// Runtime/HomeFrames.cs, HomeWheel.cs, HomeShape.cs, HomeBuild.cs, HomeBoard.cs, HomeField.cs.
// Torn walls: HomeField.cs (Scour, Refresh, Seal), HomeLedger.cs (Machines).
import { flow, photos } from "../../lib/home";
import { fitting, weight } from "../../lib/stock";
// Runtime/HomeSteel.cs.
export default {
  name: "Room",
  keywords: ["walls", "floor", "ceiling", "construction", "room cooling", "heater warning"],
  since: "0067",
  changed: "0476",
  hero: photos.room,
  summary: "A room starts as a grid of steel frames up to four cells on a side.",
  action: "Hold Q with the Builder and choose Room on the Shell page to draw another room.",
  facts: [
    fitting("Heater", "Wall heater"),
    fitting("Cooler", "Wall cooler"),
    // Runtime/HomeAir.cs (MaxKW, MaxTarget).
    ["Heater or cooler power limit", "2", "kW"],
    ["Cold warning threshold", "5", "°C below target"],
    ["Cooling forecast", "3", "min"],
    ["Highest target", "40", "°C"],
    ["Bare frame", "5", "kg steel"],
    ["Door beyond the frame", "10", "kg steel"],
    ["Window beyond the frame", "10", "kg glass"],
    ...["Deck", "Wall", "Window", "Door", "Roof", "Steps"].map((part) => weight(part, [part])),
    ...["Lamp", "Locker", "Bunk", "Table", "Chair", "Shelf", "Closet"].map((part) =>
      fitting(part, part === "Closet" ? "Suit closet" : part),
    ),
  ],
  sections: [
    {
      heading: "Finish the shell",
      body: "The frame counts toward the finished price. Take it down with X held to get the steel back. Swap a wall frame for a window or door free. A finished wall costs only the difference to upgrade. Hold E to close frames before hanging anything on them.",
      picture: photos.builder,
    },
    {
      // Runtime/CrewHomes.cs (InDoor, Doors), HomeField.cs (DoorMotion, Linger).
      heading: "Set a door to close behind you",
      body: "Stow the Builder and face a finished door. E opens or shuts it. The prompt names the next action. Hold E and point down, then release over “Auto-close on”. Repeat to turn it off. On a local crew server, the door waits for everyone. Move at least 1.5 m from the centre of the doorway. Once the last person steps clear, the door starts to shut after 1.6 seconds.",
      picture: photos.yard,
    },
    {
      heading: "Keep air inside",
      body: "Build an airlock with a small room at the entrance and a second door. Close all frames, then shut one door before opening the other. On Ochre, a tornado can tear an outside wall. Air leaks through the split even without power. Spray sealing foam at the centre from either side for about a second to stop the leak.",
      picture: photos.shelter,
    },
    {
      // Runtime/HomeWheel.cs, HomeBoard.cs, HomeAir.cs (Night) and HomePower.cs.
      heading: "Heat one room",
      body: "Choose Wall heater on the Shell page and mount it inside a closed room. Stow the Builder. Face the dial and tap E for Warmer. Hold E and release on Cooler to lower the target, down to Off. The left number shows room temperature. The target is on the right. Below, read current power in kW and the estimated energy in kWh to hold that temperature from sunset to sunrise. Allow extra for warming up. A second heater in the same room stays idle.",
      picture: {
        src: "/power-heater.webp",
        alt: "The wall heater reads Steady with both temperatures at 79 °F and a night estimate of 6.3 kWh.",
      },
    },
    {
      // Runtime/HomeWheel.cs, HomeBoard.cs, HomeAir.cs (Gas), HomeField.cs (Frosted).
      heading: "Cool a room through an outside wall",
      keywords: ["wall cooler", "frost", "Outlet blocked", "Second unit idle"],
      body: "Choose Wall cooler on the Habitat page. Mount it inside an outside wall and leave the grille clear outdoors. Only the first heater or cooler in a room runs. Stow the Builder. Tap E for Warmer. Hold E and release on Cooler to lower the target. At either limit, tap E for the direction shown. Heat out shows how much heat goes outside. When the target and room both reach 10 °C (50 °F) or less, frost forms on windows centred within 2.6 m of the cooler.",
      picture: {
        src: "/power-cooler.webp",
        alt: "The cooler holds 41 °F. Frost spreads from the window frame beside it.",
      },
    },
    {
      // Runtime/HomeAir.cs (HeatFault, Limit, SecondsToLimit), HomeBoard.cs (HeatWarnings, Deadline).
      heading: "Why is the room cooling?",
      body: "A warning replaces the night estimate. The countdown gives seconds until the room falls 5 °C (9 °F) below target if weather and power stay the same. Above means it should stay above that limit for three minutes. At or below means it has already reached the limit.",
      picture: {
        src: "/heater-warning.webp",
        alt: "The heater shows No power. With a target of 79 °F, it predicts 70 °F in 30 seconds.",
      },
    },
    {
      heading: "Trace the heat loss",
      body: "For Room open, finish the shell. For Open to outside, check outside doors and torn walls. For Leak via door, shut the door to the leaking room. Check the supply for Low power or No power. If the heater says Heater too small, lower the target. Room cold means the temperature is already low even without another fault.",
      picture: photos.shelter,
    },
    {
      // Runtime/HomeWheel.cs, HomeBoard.cs (Read).
      // Runtime/HomeParts.cs (Rods, Rime), HomeBoard.cs (Read, OnWindow).
      heading: "See which unit is running",
      body: "Look across the room for glowing heater bars or frost on the cooler. Check the thermometer to see whether the temperature is moving toward the target.",
      picture: {
        src: "/home-habitat-warm.webp",
        alt: "Through the window, orange light from the heater falls across the wall beside the thermometer.",
      },
    },
    {
      heading: "Read a wall thermometer",
      body: "Choose Thermometer on the Yard page and mount it facing into the room. Mount it beside a window between rooms to check both sides. Press E to read through the glass and E again to read this side. After MEASURING, look for RISING, STEADY or FALLING below the temperature. OPEN means the thermometer faces no enclosed room.",
      picture: {
        src: "/home-thermometer.webp",
        alt: "A wall thermometer reads 65 °F and STEADY.",
      },
    },
    {
      heading: "Fit out the floor",
      body: "On the Living page, choose Locker for supplies or Suit closet for suits. The closet stays open. Aim at a suit and tap E to trade it for yours. Hold E and choose Open shelf to reach the gear behind it. Keep furniture clear of the doorway. Turn with the wheel, lift with F, copy with C or hold X to recover materials.",
      picture: photos.inside,
    },
  ],
  drawing: flow,
  related: ["home", "air-unit", "home-panel", "furnace", "robot", "sealing-foam", "ochre"],
};
