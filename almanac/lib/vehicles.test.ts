import { expect, it } from "vitest";
import { entries } from "./entries";
import { find, text } from "./game";
import { drover } from "./vehicles";

it("reads the Drover from its sheet", () => {
  expect(drover).toMatchObject({ top: 8, laden: 6.6, kg: 340, slots: 2, cell: 4.8, hub: 0.29 });
  find(text("VehicleDrive"), /over-hit\.distance>Spec\.Radius/);
});
it("keeps how far a Thimbleback sees its hunter", () => {
  const [reach] = find(text("FaunaThimbleback"), /const float Reach=(\d+)/);
  const fact = entries.thimbleback.facts.find((f) => f[0] === "Spots a running Riftstalker within");
  expect(fact?.[1]).toBe(reach);
});
it("keeps how near a hunter holds Thimblebacks below", () => {
  find(text("FaunaThimbleback"), /const float SurveyRange=Reach\+(2);/);
  find(text("FaunaThimbleback"), /const float (near=ThimbleNest\.SurveyRange);/);
});
it("keeps the knock that sends a loose vehicle sliding", () => {
  find(text("ShipCargo"), /const float Knock=(8);/);
});
