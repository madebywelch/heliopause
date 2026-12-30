// Runtime/HomeBoard.cs, HomeFrames.cs, HomeShape.cs, HomeWheel.cs, HomeLedger.cs, JourneyStart.cs.
import { flow, photos } from "../../lib/home";
import { fitting, weight } from "../../lib/stock";

// Runtime/Substance.cs (Bars), CrewHomes.cs.
const shell = ["Deck", "Roof", "Wall", "Wall", "Wall", "Door"];
const powered = [...shell, "AirUnit", "Lamp", "Panel", "Battery"];
export default {
  name: "First home",
  keywords: ["Builder", "base building", "house", "habitat"],
  since: "0047",
  changed: "0323",
  summary: "A home is a room you build from stock in your ship or pack.",
  action:
    "In Free flight, step outside Swift on Vesper and choose Build at the bottom of the multi-tool wheel.",
  hero: photos.house,
  facts: [
    ["Building parts per home", "2,048", "parts"],
    ["Fittings per home", "1,024", "fittings"],
    ["Free flight", "1,200", "kg blocks"],
    ["Free flight, steel, glass, aluminium and wire", "50", "kg each"],
    ["Free flight, carbon, cells, circuits and hard alloy", "50", "kg each"],
    ["New journey", "180", "kg blocks"],
    ["Ship supply range", "60", "m"],
    // Runtime/HomeShape.cs (Kg and HomeCost.Of share the same cost for both beds).
    weight("Sand or peat bed", ["PeatBed"]),
    fitting("FoldrayShutter", "Foldray shutter"),
    fitting("PearlMarker", "Pearl marker"),
    weight("One cell with a door", shell),
    weight("With air, lamp, panel and battery", powered),
    weight("With a solar panel too", [...powered, "Solar"]),
  ],
  sections: [
    {
      // Runtime/ToolCasting.cs and HeldTools.cs (Builder), HandsTools.cs, CrewGear.cs (CanBuild), CrewHomes.cs (Build).
      heading: "Draw one square with the Builder",
      body: "After switching tools, release the button and press again to build or dismantle. Choose flat ground near the ship. If you have another part selected, hold Q and choose Shell 1. Hold the left mouse button and move until the card reads 1 × 1 cells. Release to raise six frames. As a guest, carry your own bars. Stay in Build until the part appears. Switching away cancels a delayed placement and saves the materials. Z undoes the last placement.",
      picture: {
        src: "/tool-builder.webp",
        alt: "A gloved hand holds the Builder. It has a short forked tip, a white case and four buttons on top.",
      },
    },
    {
      // Runtime/CrewHomes.cs (Blocked, Standing), OceanWorld.cs (OverlapsRock), Groundwork.cs (GeneratedOverlap).
      heading: "Rock in the way",
      body: "On crew servers, rocks can block ground-floor decks and ground fittings on every planet. If you see “Rock in the way”, move the outline to clear ground or build the deck one storey higher.",
      picture: {
        src: "/ochre-fog.webp",
        alt: "A lamp lights a gap between snow-covered red rocks on Ochre.",
      },
    },
    {
      heading: "Clear the site",
      body: "To keep the same spot, crush the rock or mine it away with the soil hose. Once the rock disappears, place the part again.",
      picture: {
        src: "/hose-iron.webp",
        alt: "The soil hose draws red and grey chips from a striped boulder on Vesper.",
      },
    },
    {
      // Runtime/CrewHomes.cs (Clearance), HomeClearance.cs (Solid), HomeLedger.cs (refusals).
      heading: "Build between trees and homes",
      body: "On a local crew server, “Tree in the way” means the outline crosses a trunk. Move it clear of the trunk. If a fitting on the ground says “No room here”, check for overlap with a nearby home. Leave its steps and landing pad clear too.",
      picture: photos.yard,
    },
    {
      // Runtime/GroundLedger.cs (Retain).
      heading: "Leave a way in",
      body: "Hold Q. Click to change pages until you see Shell. Press 5 for Door, release Q and click a wall frame. Hold E to close the panels. If you run short, read the missing materials on the card. Bring the blocks or bars and hold E again. Once the wall is complete, you can bank soil against it with the soil hose. Keep the whole pour outside so the floor stays level.",
      picture: photos.builder,
    },
    {
      heading: "Bring the room to life",
      body: "Stow the Builder, then E to open the door. It stays open. Face it and press F to switch to Close behind me. Inside, choose Build again. Hold Q and turn to Machines. Check the blocks and bars beside each part. Machines and lamps count as fittings, separately from walls and decks. Furniture needs steel too. Choose 1 for the air unit, release Q and click a clear patch of floor. Repeat with 2 for the battery and 8 for a home panel on the wall. Add a lamp from Living 1.",
      picture: photos.inside,
    },
    {
      // Runtime/HomeWheel.cs, HomeBuild.cs and HomeLedger.cs (TestFit, BedPit).
      heading: "Choose an animal bed",
      body: "Inside a closed room, hold Q with the Builder and turn to Habitat. Choose 1 for Sand bed or 2 for Peat bed. Release Q and click a clear deck square. The bed snaps to the centre. Sand needs 1 m of space below the deck. If the ground is too high, dig it out or choose peat. For a Cellarer pair, place two sand beds side by side. Stow the Builder and point at either bed. Read moisture on the first line and supplies and any nursery warning on the second. Look through the case window to see both sleepers. At that bed, the host can press Shift+F to name the pair. Once the nursery is ready, Ctrl+E wakes both Cellarers or returns them to cold sleep.",
      picture: {
        src: "/home-habitat-beds.webp",
        alt: "A sunlit sand bed fills the near square of the room. Dark peat fills the square by the windows.",
      },
    },
    {
      // Runtime/HomeWheel.cs, HomeBuild.cs (Fit), HomeBoard.cs and HomeField.cs.
      heading: "Place a Foldray shutter and a pearl marker",
      keywords: ["pearl path marker", "no family", "unlit"],
      body: "On the Builder’s Habitat page, choose 3 for Foldray shutter or 4 for Pearl marker. Release Q and click bare ground near your home. Stow the Builder and press E at the shutter to look inside. Wild Foldrays store pearls under stone. Here the empty nest reads “No family” and “0 pearls”. Press E again to close it. The path marker reads “Unlit” and stays dark.",
      picture: {
        src: "/foldray-shutter-open.webp",
        alt: "A raised shutter with an orange handle reveals an empty nest between stones. The dark pearl marker sits to the left.",
      },
    },
    {
      // Runtime/HomeLedger.cs (GreenhouseEdge, SparePanels, JoinGreenhouse), Tools/Tests/Look/HeronJog.cs.
      heading: "Add a greenhouse from the pad",
      body: "In solo play, leave two squares of firm ground clear along an outside wall. Use Heron to lower the greenhouse beside it. A door replaces one wall panel and opens into the new room. Look for four windows and 75 kg of spare material back in home stock.",
      picture: {
        src: "/0291-greenhouse.webp",
        alt: "Heron’s frame lifts clear of the new room. The connecting door is visible through the end window.",
      },
    },
    {
      // Runtime/HomeBoard.cs, HomePearls.cs (HomeRaySurvey.Read, Air, Drains, Pocket, Inspect, RouteFault, SplitFood), FaunaFoldray.cs (RaySurvey, Spare).
      heading: "Check a Foldray meadow",
      keywords: ["Checking Knotbloom routes", "spare Knotbloom roots", "Meadow unavailable"],
      body: "On Vesper, keep looking at the open shutter. Air pressure must be 80 to 105 kPa and oxygen pressure 15 to 22 kPa. For a bedding warning, shape 1 m of dry ground to slope steadily downhill from the shutter. The shaded nest must stay within 6 to 24 °C by day and 4 to 18 °C at night. “Nearest shutter” flags a problem at the closest empty shutter here. Each site needs 40 sheltered routes, 40 spare Knotbloom roots after allowing for Wickwings and seed, and 40 full roots. “Split food here” means this shutter lacks full roots. Aim for 80 distinct full roots under “Both shutters”.",
      picture: {
        src: "/wickwing.webp",
        alt: "A gold-winged Wickwing feeds among the pink Knotbloom flowers that Foldrays also use.",
      },
    },
    {
      heading: "Check the supply",
      body: "In daylight place Machines 3 outside in full sun. At night connect Swift through a power post (Machines 5). Stow the Builder. At the home panel, read supply on the left and demand on the right. Press E to check each source. A rising battery reading means you have power to spare.",
      picture: photos.board,
    },
    {
      // Runtime/HomeWheel.cs, HomeFrames.cs and HomeOutline.cs.
      // Runtime/HomeShipOrder.cs (DrayBerth) and HomePad.cs.
      heading: "Order a Dray or plan a Turnstone",
      // Runtime/HomeShipOrder.cs (Start, Return), FreightBoard.cs (TurnstoneBars).
      body: "In solo play, hold Q with the Builder and choose Robots, then Dray outline. Release Q and click to place the free outline. Centre it on a finished 18 × 36 m deck with one continuous slope. At the beacon, E orders a Dray and F reserves 40 hard alloy bars for a Turnstone plan. Both save contributions. Only Dray can be built. Press E to open the tray. Load supplies, then press F to give them and earth from stock. Check “Missing” for what’s left. While the beacon offers Cancel, press Shift+F for a full refund. Earth returns to stock. Press E to take returns. If more are waiting, press F to refill the tray.",
      picture: {
        src: "/home-dray-hill.webp",
        alt: "A green outline of Dray towers over a single room among the trees.",
      },
    },
    {
      // Runtime/ShipDelivery.cs, JourneyRecord.cs (ParkedLimit), WayIn.cs (BoardParked),
      // HomeLedger.cs (Hose) and Expedition.cs (Use.Parked).
      heading: "Board your finished Dray",
      keywords: ["Parking full", "Dray complete", "home platform"],
      body: "Once a builder robot finishes the hull, wire it from the port hatch to the aft socket. Fit the port engines, starboard engines and helm in order. Step off the ship and have everyone clear the steps. If eight ships are already parked, the order waits. When “Dray ready” appears, keep both ships within 60 m of home. Stop your current ship’s engines, unplug it from home and put down any cargo. In a crew, guests must leave the current ship so the host can switch. Face Dray’s port door on the left as you look toward the nose. Press E at “Board Dray”, then connect the ship cable for power.",
      picture: {
        src: "/dray-ladder.webp",
        alt: "A pilot stands in Dray’s open port doorway above the ladder beside a landing leg.",
      },
    },
  ],
  drawing: flow,
  related: [
    "wickwing",
    "vesper-plants",
    "cellarer",
    "heron",
    "foldray",
    "dray",
    "turnstone",
    "soil-hose",
    "ochre",
    "pad",
    "room",
    "shelter",
    "air-unit",
    "home-panel",
    "solar-panel",
    "wind-turbine",
    "battery",
    "power-post",
    "robot",
    "swift",
    "vesper",
  ],
};
