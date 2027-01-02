// Runtime/HomeCraft.cs (HomeRecipe.Choices, Destination), HomeBuild.cs. Substance.cs (Print.Table), Crafting.cs (Begin, Take), HomeCraft.cs (Destination).
// Runtime/HomeBoard.cs, HomeFrames.cs, HomeShape.cs, HomeWheel.cs, HomeLedger.cs, JourneyStart.cs.
import { flow, photos } from "../../lib/home";
import { blocks, weight } from "../../lib/stock";

// Runtime/Substance.cs (Bars), CrewHomes.cs.
const shell = ["Deck", "Roof", "Wall", "Wall", "Wall", "Door"];
const powered = [...shell, "AirUnit", "Lamp", "Panel", "Battery"];
export default {
  name: "First home",
  keywords: ["Builder", "base building", "house", "habitat"],
  since: "0047",
  changed: "0537",
  summary:
    "In a journey, build a home from blocks and bars in your ship or pack. In Creative, every part is free.",
  action: "Step outside Swift and select the Builder with 2 in New journey or 8 in Creative.",
  hero: photos.house,
  facts: [
    ["Building parts per home", "2,048", "parts"],
    ["Fittings per home", "1,024", "fittings"],
    ["Creative", "Free", "all parts and materials"],
    ["New journey", "180", "blocks"],
    ["Ship supply range", "60", "m"],
    // Runtime/HomeShape.cs (Kg and HomeCost.Of share the same cost for both beds).
    blocks("PeatBed", "Sand or peat bed"),
    weight("One cell with a door", shell),
    weight("With air, lamp, panel and battery", powered),
    weight("With a solar panel too", [...powered, "Solar"]),
  ],
  sections: [
    {
      // Runtime/ToolCasting.cs and HeldTools.cs (Builder), HandsTools.cs, CrewGear.cs (CanBuild), CrewHomes.cs (Build).
      heading: "Draw one square with the Builder",
      body: "After switching tools, release the button and press again to build or dismantle. At “STEP OUTSIDE TO BUILD”, leave Swift through the side door. Choose flat ground near the ship. Hold Q and scroll to the Shell page. When a pinned quest needs a Builder part, follow the diamond to its page, then to the part. Point to Room and release Q. Aim at open ground. At “Hold click to draw”, hold the left mouse button and move until the card reads 1 × 1 cells. At “Let go to set it”, release to raise six frames. As a guest, carry your own bars. Keep the Builder in hand until the part appears. Switching away cancels a delayed placement and saves the materials. With the Builder out, press Z or tap L2 to undo the last placement. To take down the part you’re aiming at, hold L2 instead.",
      picture: {
        src: "/tool-builder.webp",
        alt: "A circled check on the Builder shows the wall fits. The screen lists the blocks and steel it needs.",
      },
    },
    {
      // Runtime/CrewHomes.cs (Blocked, Standing), OceanWorld.cs (OverlapsRock), Groundwork.cs (GeneratedOverlap).
      // Runtime/HomeBuild.cs (Blocked), HomeFrames.cs (Describe, Hints), HomeLedger.cs (Explain).
      heading: "When the Builder blocks placement",
      keywords: ["blocked placement", "building card", "warning", "missing prompt"],
      body: "When a part fits, the Builder shows “Click set” for a new part or “Click set down” for one you’re moving. If the prompt is missing, check the Builder card. A warning shown there appears only once. On any planet, “Rock in the way” can block a ground-floor deck or a ground fitting. Move the outline clear of the rock or build the deck one storey higher.",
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
      // Runtime/HomeWheel.cs (WheelPart, WheelCentre), HomeShape.cs (HomeCost), HomeLedger.cs (Hose).
      heading: "Check the cost before you build",
      keywords: ["Builder wheel", "building stock", "missing materials"],
      body: "Aim the Builder at your site and hold Q. In Creative the wheel reads Free. On a journey the centre shows how many blocks are in reach. Dim parts need more materials than you have in reach. Point at a part to see the name and count of each material in the centre. Highlighted rows show how much you’re short. Check the highlighted part before you release Q to preview it for free. Move back to the centre before releasing to cancel. For a room, draw the outline to see the full cost. A new cell on its own needs 30 steel bars for six frames. If you’re short, the card shows how many frames you can afford. Bring Swift closer if prompted or make the missing steel in the furnace. Draw the room again.",
      picture: photos.weld,
    },
    {
      // Runtime/QuestWindow.cs (plan.Missing), QuestText.cs (Short), HomeLedger.cs (Hose).
      // Runtime/JourneyNext.cs (StockOffer), FreightEconomy.cs, FreightBoard.cs, Items.cs (KitKg), CourierManifest.Reach.
      heading: "Short of blocks",
      keywords: ["SITE distance", "building crates", "stock"],
      body: "Hold E to close the frames. If work stops, the Builder lists the missing materials and how many frames are waiting. The count stays on the Builder while you read the block offer. At “Your ship is too far away” or “Bring Swift closer”, land on dry ground within 60 m of home to use the blocks aboard.\nIf the Builder or quest sends you to SITE, land on dry ground within 150 m of your first landing spot. In a crew, ask the host to buy the blocks. At the helm, open the map, choose Ship, then Review purchase. Select Confirm purchase to buy 10 crates (300 blocks) for 360 credits.",
      picture: {
        src: "/drawing-0471-blocks.webp",
        alt: "Park within 60 m of home to use blocks aboard Swift or within 150 m of SITE to buy more.",
      },
    },
    {
      // Runtime/GroundLedger.cs (Retain).
      heading: "Leave a way in",
      body: "Hold Q. Click to change pages until you see Shell. Choose Door, release Q and aim at a wall frame. At “Free now”, click to swap the frame. You pay for the panels when you close it. Hold E to close the panels. If you run short, read the missing materials on the card. Bring the blocks or bars and hold E again. Once the wall is complete, you can bank soil against it with the soil hose. Keep the whole pour outside so the floor stays level.",
      picture: photos.builder,
    },
    {
      heading: "Bring the room to life",
      body: "Stow the Builder, then E to open the door. It stays open. With power at home, face it, hold E and release over “Auto-close on”. At Swift’s printer, select Air unit and choose Print. When it’s ready, choose Take. If it went into your pack, move it to your belt. Equip it and click a clear patch of floor.\nPrint a Battery for the floor, a Home panel for the wall and a Lamp for light. For furniture, carry steel in your pack and open Craft. Choose a Bunk, Table, Chair or Shelf. Equip each piece from your belt to place it.",
      picture: photos.inside,
    },
    {
      // Runtime/HomeWheel.cs, HomeBuild.cs and HomeLedger.cs (TestFit, BedPit).
      // Runtime/HomeBoard.cs (NameHome, BedRefused), CrewHomes.cs (TakeBread), KeeperSupply.cs (Stock), KeeperTransport.cs (MoveFounders).
      heading: "Choose an animal bed",
      // Runtime/KeeperFounders.cs (LocalFounders), KeeperTransport.cs (FounderPrompt).
      body: "In a closed room, hold Q with the Builder and turn to Habitat. Choose Sand bed or Peat bed. Release Q and click a clear deck square. Sand needs 1 m below deck. For Cellarers, join two sand beds. Stock home lockers with Panewort skins. Stow the Builder and press F at each empty bed to reserve 30 g. On Ochre, aim at a ready bed within 16 m of a claimed pair’s tray. Press N or D-pad left to settle both awake. The host holds that button to put them to sleep or wake them, and can name them with J or “Name Cellarers” on the controller menu. Guests can also take Cellarbread with R or D-pad right. If a bed refuses skins, check the message for a shortage or a full locker.",
      picture: {
        src: "/home-habitat-beds.webp",
        alt: "A sunlit sand bed fills the near square of the room. Dark peat fills the square by the windows.",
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
      heading: "Check the supply",
      body: "Print a Solar panel aboard Swift. Equip it from your belt and place it in full sun. For night power, craft a Power post in your pack and connect it to Swift. Aim at Sources on the home panel and press E or Square to check generation. Choose Forecast to see if the battery will last the night without Swift.",
      picture: photos.panel,
    },
    {
      // Runtime/HomeWheel.cs, HomeFrames.cs and HomeOutline.cs.
      // Runtime/HomeShipOrder.cs (DrayBerth) and HomePad.cs.
      heading: "Order a Dray or plan a Turnstone",
      // Runtime/HomeShipOrder.cs (Start, Return), FreightBoard.cs (TurnstoneBars).
      body: "In solo play, hold Q with the Builder and choose Dray outline on the Yard page. Release Q and click to place the free outline. Centre it on a finished 18 × 36 m deck with one continuous slope. At the beacon, E orders a Dray and F reserves 40 hard alloy bars for a Turnstone plan. Both save contributions. Only Dray can be built. Press E to open the tray. Load supplies, then press F to give them and earth from your blocks. Check “Missing” for what’s left. While the beacon offers Cancel, press Shift+F for a full refund. Earth returns as blocks. Press E to take returns. If more are waiting, press F to refill the tray.",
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
      body: "Once a builder robot finishes the hull, wire it from the port side door to the aft socket. Fit the port engines, starboard engines and helm in order. Step off the ship and have everyone clear the steps. If eight ships are already parked, the order waits. When “Dray ready” appears, keep both ships within 60 m of home. Stop your current ship’s engines, unplug it from home and put down any cargo. In a crew, guests must leave the current ship so the host can switch. Face Dray’s port side door on the left as you look toward the nose. Press E at “Board Dray”, then connect the power cable.",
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
