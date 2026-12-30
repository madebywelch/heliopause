import { expect, it } from "vitest";
import { entries } from "./entries";
import { history } from "./history";

it("rejects orphaned notes and duplicate build numbers", () => {
  expect(() => history("- Lost change", "", entries)).toThrow("Lost change");
  expect(() => history("0170\n0170", "", entries)).toThrow("0170");
});

it("picks up new builds, matching whole names and retaining unmatched lines", () => {
  const [next, previous] = history(
    "0172\r\n- Swift's view of Ochre and Lumen\r\n- Swiftly\n0171\n- Vesper",
    "2026-12-30 feat: new view in 0172",
    entries,
  );
  expect(next.number).toBe("0172");
  expect(next.date).toBe("2026-12-30");
  expect(next.changes[0].ids.sort()).toEqual(["lumen", "ochre", "swift"]);
  expect(next.changes[1]).toEqual({ text: "Swiftly", ids: [] });
  expect(previous.date).toBeUndefined();
});

it("dates a build that is not committed yet and lists every build an entry names", () => {
  // Newer than any entry, so new entries never overtake the made-up builds.
  const log = "2026-12-29 feat: older in 9998";
  const builds = history("9999\n- Two chargers\n9998\n- Vesper", log, entries, "2026-12-30");
  expect(builds[0]).toMatchObject({ number: "9999", date: "2026-12-30" });
  expect(builds[0].changes[0].ids).toEqual(["charger"]);
  expect(builds[1].date).toBe("2026-12-29");
  const numbers = builds.map((b) => b.number);
  for (const e of Object.values(entries)) expect(numbers).toContain(e.since);
});

it("links hull and drive frost to the ship guide and leaves animal frost alone", () => {
  const [build] = history(
    "0182\n- Hull and drive frost now survive a reload\n- Menders carry frost home",
    "",
    entries,
  );
  expect(build.changes[0].ids).toContain("frost");
  expect(build.changes[1].ids).not.toContain("frost");
});

it("distinguishes Heron's role and the hand tool from working builders", () => {
  const [build] = history(
    `0199
- Choose Heron in F4, climb the gangway and fly the base builder
- Prices in the builder wheel no longer run over the edge
- Aim the builder at your boots and read its display
- A frame your builder cannot reach no longer holds up the others
- Builders wait with folded arms
- Heron carries a robot`,
    "",
    entries,
  );
  expect(build.changes.map((change) => change.ids.sort())).toEqual([
    ["heron"],
    [],
    [],
    ["robot"],
    ["robot"],
    ["heron", "robot"],
  ]);
});

it("links the home and digging notes even when they omit the entry names", () => {
  const [build] = history(
    "0198\n- Each home now holds 2,048 building parts and 1,024 fittings\n- Your controller now shakes as you dig outside, harder in rock",
    "",
    entries,
  );
  expect(build.changes.map((line) => line.ids)).toEqual([["home"], ["soil-hose"]]);
});

it("links both 0198 animals to the worlds where players can meet them", () => {
  for (const [animal, world] of [
    ["dewneck", "ochre"],
    ["longhand", "rime"],
  ]) {
    expect(entries[animal].related).toContain(world);
    expect(entries[world].related).toContain(animal);
    expect(entries[world].facts.flat().join(" ")).toContain(entries[animal].name);
  }
});

it("links hose sounds and borrowed cells without confusing the tripod with Turnstone", () => {
  const [build] = history(
    "0243\n- Footsteps and earth moving through the hose sound clearer\n- The host's fuel cells keep their charge across crew restarts\n- Hear the tripod drill change as it cuts soil, rock and ore",
    "",
    entries,
  );
  expect(build.changes[0].ids.sort()).toEqual(["first-flight", "soil-hose"]);
  expect(build.changes[1].ids.sort()).toEqual(["drover", "first-flight", "trike"]);
  expect(build.changes[2].ids).not.toContain("drilling");
});

it("connects the 0244 recipe and heat loss to their instructions", () => {
  const [build] = history(
    "0244\n- Build a bin to turn grazer dung and cut sedge into compost\n- Cabins lose heat without power, faster through holes and open doors",
    "",
    entries,
  );
  expect(build.changes[0].ids.sort()).toEqual(["compost-bin", "vesper", "vesper-plants"]);
  expect(build.changes[1].ids).toEqual(["first-flight"]);
});

it("keeps the two 0246 drills separate from each other and from home rooms", () => {
  const [build] = history(
    "0246\n- Turnstone's drill room has closed sides and more room to walk\n- Print and unfold a tripod drill, fit rods and place an ore box",
    "",
    entries,
  );
  expect(build.changes[0].ids.sort()).toEqual(["drilling", "turnstone"]);
  expect(build.changes[1].ids.sort()).toEqual(["ores", "tripod-drill"]);
});

it("links resuming tripod drilling to the tripod and box handling", () => {
  const [build] = history(
    "0262\n- Resume tripod drilling and let a crewmate swap the ore box",
    "",
    entries,
  );
  expect(build.changes[0].ids.sort()).toEqual(["freight", "ores", "tripod-drill"]);
});

it("links the 0263 berth and power plug to their instructions", () => {
  const [build] = history(
    "0263\n- Dray outlines stand on sloped pads and flag gaps in the berth\n- Hear the tripod power plug latch and click free",
    "",
    entries,
  );
  expect(build.changes[0].ids.sort()).toEqual(["dray", "home", "pad"]);
  expect(build.changes[1].ids).toEqual(["tripod-drill"]);
});

it("limits 0276 to playable Habitat and guest actions", () => {
  const [build] = history(
    "0276\n- Gather half the Keepnuts in Thinning. Pocketbills get the rest\n- Build a Foldray shutter and a pearl path marker at home\n- Guest pilots can form a crew without a host ship",
    "",
    entries,
  );
  expect(build.changes.map((change) => change.ids)).toEqual([["home"], ["first-flight"]]);
  expect(build.changes[1].text).toContain("without inviting the host");
});

it("links the ring, guest pours and sand bed checks in 0277", () => {
  const [build] = history(
    `0277
- Use the ring to switch one claw between Dig, Scan, Build and Look
- Switching modes stops a guest's late pour from spending soil
- Point at a sand bed to see what a Cellarer pair still needs
- Lowmane dung freezes and lasts longer in the cold on Lumen`,
    "",
    entries,
  );
  expect(build.changes.map(({ ids }) => ids.sort())).toEqual([
    ["soil-hose"],
    ["soil-hose"],
    ["cellarer", "home"],
    ["lowmane", "lumen"],
  ]);
});

it("links 0278 to the crops and cargo players can use", () => {
  const [build] = history(
    `0278
- Each Knotbloom feeds one Wickwing or five Foldray sips per day
- Dry cuttings for compost come from Ribbon Sedge or dry Pipereed
- Pack a folded solar array onto the Dray and build from its pallet
- Char 400 Keepnuts in a furnace for one printer Carbon bar`,
    "",
    entries,
  );
  expect(build.changes.map(({ ids }) => ids.sort())).toEqual([
    ["vesper-plants", "wickwing"],
    ["compost-bin", "vesper-plants"],
    ["dray", "solar-panel"],
  ]);
  expect(build.changes.map(({ text }) => text).join(" ")).not.toMatch(/Foldray|Pipereed|Keepnut/);
});

it("links both 0279 changes to the multi-tool and the starting belt to first flight", () => {
  const [build] = history(
    `0279
- Combine four tools in your pack into one and free three slots
- New flights start with one multi-tool and more free belt slots`,
    "",
    entries,
  );
  expect(build.changes.map((line) => line.ids.sort())).toEqual([
    ["multi-tool", "soil-hose"],
    ["first-flight", "multi-tool"],
  ]);
});

it("links plant power, room cooling and habitat controls to their instructions", () => {
  const builds = history(
    `0283
- Guest ships now power and recharge cold sleep cases
0282
- Wake both Thimblebacks and rewrap them if the bank is too dry
- Check sand and tray moisture. Press E to start or stop the wick
- Leaving Build stops delayed crew edits from spending materials
0280
- Recharge plant cases on the host ship or a powered home floor
- Cool a room through an outside wall and see frost on nearby glass
- The compost bin points you to rooted Ribbon Sedge for cuttings`,
    "",
    entries,
  );
  expect(builds.flatMap((build) => build.changes.map((line) => line.ids.sort()))).toEqual([
    ["vesper-plants"],
    ["thimbleback"],
    ["cellarer"],
    ["home"],
    ["vesper-plants"],
    ["room"],
    ["compost-bin", "vesper-plants"],
  ]);
});

it("corrects the skin ration and keeps unavailable Keepnuts out of planting advice", () => {
  const [shrubs, beds] = history(
    `0287
- Lift a knee-high Keepnut and plant it at home in sunny, damp soil
0286
- Sand beds collect rainwater. Press F to reserve 30 Panewort skins`,
    "",
    entries,
  );
  expect(shrubs.changes[0].text).toContain("unavailable");
  expect(beds.changes[0].text).toContain("30 g");
  expect(beds.changes[0].ids.sort()).toEqual(["cellarer", "home", "ochre"]);
});

it("links each 0291 change to the relevant instructions", () => {
  const [build] = history(
    `0291
- Friends who join later see felled trees and trampled ground
- Swift saves faster on landing after long surface trips
- In solo play, use Heron to join a greenhouse to your home
- Foldrays now nest among the Knotbloom on Vesper's new terrain
- Sand beds show supplies and the full warning on a second line`,
    "",
    entries,
  );
  expect(build.changes.map((line) => line.ids.sort())).toEqual([
    ["first-flight"],
    ["swift"],
    ["heron", "home", "pad"],
    ["foldray", "vesper", "vesper-plants"],
    ["cellarer", "home"],
  ]);
});

it("links new controls and crew changes through 0294", () => {
  const builds = history(
    `0294
- Ctrl+E at the sand bed wakes both Cellarers or tucks them in
- You can walk up tilted pad plates without falling through
0293
- Fit both Dray engines, then climb aboard to set the helm
- Animal deaths are remembered even when the host is away
0292
- Press Shift+F at the sand bed to name both Cellarers
- Check food for two Foldray families at the shutter`,
    "",
    entries,
  );
  expect(builds.flatMap((build) => build.changes.map((line) => line.ids.sort()))).toEqual([
    ["cellarer", "home"],
    ["pad"],
    ["dray", "home"],
    ["first-flight"],
    ["cellarer", "home"],
    ["foldray", "home"],
  ]);
});

it("links 0295 through 0298 without promising a wild Foldray transfer", () => {
  const builds = history(
    `0298
- A departing Foldray family sleeps with its pearls in a Hand case
0297
- The multi-tool ring opens more smoothly after digging
0296
- Plug the Drover into the Dray to recharge the sealed Cellarer bed
- Board your finished Dray at the port door on your home platform
- Lowmane herds return to their old grazing grounds on Lumen
0295
- Ground refreshes within four frames as you walk or turn`,
    "",
    entries,
  );
  expect(builds[0].changes[0].text).toContain("cannot take a family home");
  expect(builds.flatMap((build) => build.changes.map((line) => line.ids.sort()))).toEqual([
    ["foldray"],
    ["multi-tool"],
    ["cellarer", "dray", "drover"],
    ["dray", "home"],
    ["lowmane", "lumen"],
    ["first-flight"],
  ]);
});

it("links the case and both uses of the berth in 0299", () => {
  const [build] = history(
    `0299
- See both Cellarers asleep through their case window, also at home
- Plan a Turnstone at the Dray berth and save your contributions`,
    "",
    entries,
  );
  expect(build.changes.map((line) => line.ids.sort())).toEqual([
    ["cellarer", "drover", "home"],
    ["dray", "home", "pad", "turnstone"],
  ]);
});

it("links 0301 warnings to both cases and the deposit to the shared berth", () => {
  const [build] = history(
    `0301
- Cold sleep cases click twice at 1 hour and knock low at 15 min
- Cellarers feed their starter with shed Panewort skins
- A Turnstone plan reserves 40 hard alloy bars until cancelled`,
    "",
    entries,
  );
  expect(build.changes.map((line) => line.ids.sort())).toEqual([
    ["cellarer", "vesper-plants"],
    ["cellarer", "ochre"],
    ["dray", "home", "pad", "turnstone"],
  ]);
});

it("links the second shutter check and local crew cell swaps", () => {
  const [cells, shutters] = history(
    `0304
- You can move fuel cells on the local crew server
0302
- See why a second Foldray shutter is unsuitable`,
    "",
    entries,
  );
  expect(cells.changes[0].ids).toEqual(["first-flight"]);
  expect(shutters.changes[0].ids.sort()).toEqual(["foldray", "home"]);
});
