// Builder slots: Runtime/HomeWheel.cs (Pages), HomeShape.cs (Name).
// Runtime/RobotCrew.cs (Supply), HomeBoard.cs, HomeLedger.cs, HomeField.cs, HomeShape.cs, HomePad.cs.
import { photos, work } from "../../lib/home";
import { fitting } from "../../lib/stock";
// Runtime/HomeBoard.cs (charger prompts).
export default {
  name: "Robot charger",
  keywords: ["robot dock", "charging station"],
  since: "0111",
  changed: "0477",
  hero: photos.charger,
  summary: "The charger is the parking bay and power supply that comes with a builder robot.",
  action:
    "With the Builder in hand, hold Q and choose Robot on the Yard page. Click level ground with a clear lane from the bay to the job.",
  facts: [
    fitting("Charger", "Robot and bay"),
    fitting("Charger", "Second robot and dock"),
    ["Supply range", "60", "m"],
    ["Charging per robot", "9", "kW"],
  ],
  sections: [
    {
      heading: "Add a second robot",
      body: "Wait until the last plate is down and the robot has parked. Leave level ground clear to the right of the first dock. Then stow the Builder and face the charger. Press E at Add second robot and dock. If the dock will not fit, read the prompt for what to clear.",
      picture: photos.strip,
    },
    {
      heading: "If the robot stops",
      body: "Keep the charger within reach of a powered home or landed ship. It tries the home first. If both supplies run flat, charging stops. Clear crates from the approach so the robot can reverse into the bay. A green ring under the arm means the robot is charging.",
      picture: photos.house,
    },
    {
      heading: "Before you fly away",
      body: "Finish grading, leave building materials beside the job and charge the home batteries. Paving can continue while you are away, but the ship takes its power and supplies with it.",
      picture: photos.battery,
    },
  ],
  drawing: work,
  related: ["robot", "pad", "battery", "swift"],
};
