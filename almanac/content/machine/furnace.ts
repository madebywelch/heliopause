// HomeCraft.cs, HomeShape.cs (HomeCost), HomeSources.cs, HomePower.cs (PanelKW), Maker.cs (Deliver, Pass, Benches.StartOrders).
// Crafting.cs (PromptAt, Begin, Take), MakerDisplay.cs, HomeLedger.cs (Print), Substance.cs (Print.Table: 3 s a bar).
// Runtime/HomeShape.cs, Maker.cs, MakerFurnace.cs, HomeBoard.cs, HomePower.cs.
import { highPort, photos } from "../../lib/home";
import { blocks, fitting } from "../../lib/stock";
export default {
  name: "Furnace",
  keywords: ["smelter", "smelting", "large printer", "print suits"],
  since: "0098",
  changed: "0553",
  hero: photos.furnace,
  summary: "An electric furnace melts ore into bars for building and printing.",
  action: "Craft it in your backpack and place it on a finished floor clear of the door.",
  facts: [
    blocks("Furnace"),
    ["Maximum draw", "20", "kW"],
    // Runtime/Substance.cs (Smelt.Table, Output), Maker.cs (Furnace.Start, Run).
    ["Steel from iron", "0.08", "kWh per melt"],
    ["Glass from quartz", "0.06", "kWh per melt"],
    ["Wire from copper", "0.04", "kWh per melt"],
    ["Battery reserve", "25", "%"],
    ["Delivery per furnace", "1", "bar every 2 s"],
    fitting("Printer", "Large printer"),
    // Runtime/HomeSources.cs (Lights), Maker.cs (Benches.Load). Printing also draws power for the recipe.
    ["Large printer at idle", "20", "W"],
    ["Field suit at full power", "42", "s"],
    ["Deep cold suit at full power", "93", "s"],
  ],
  sections: [
    {
      // Runtime/Inventory.cs (DrawPackCraft), HomeCraft.cs, HomeLedger.cs (Fit), HomeBuild.cs.
      heading: "Craft from nearby supplies",
      body: "On foot, press Tab or D-pad up. Choose Craft if you see storage. Select Furnace. The recipe shows the cost separately from available blocks. These include supplies in your pack, at home and aboard a nearby parked ship. The shelter socket can power your furnace from Swift.\nChoose Craft furnace. If the belt slot left by the Building crate is free, look there first. Otherwise move the furnace from your pack to the belt. Equip it, aim at the floor and left-click or press R2. Placing it costs no more blocks.",
      picture: {
        src: "/0458-craft.webp",
        alt: "Furnace is selected in Craft. It costs 110 of Swift’s 180 blocks. A gold diamond marks Craft furnace.",
      },
    },
    {
      // Runtime/HomeBoard.cs (TipBox prompt), OreBox.cs (Unload), CrewHomes.cs (ServeTip).
      // Runtime/OreBox.cs (FinishTip, FurnaceHands), HomeBoard.cs.
      heading: "Tip an ore box into the tray",
      keywords: ["copper", "hands full", "no power"],
      body: "Carry a loaded ore box up to the furnace. When you see “Tip in” and the weight, tap E or Square. Any pilot carrying the box can do this. Tipping copper into the tray completes “Copper by air” for the crew.\nWatch the ore fall beside your glove into the tray on the right. Keep aiming at the furnace with the box in hand. For three seconds the prompt shows how many kilograms went in. At “Tray full”, the rest stays in the box. If you disconnect mid-pour, check the tray and the box when you rejoin. The same ore only counts once. You can fill the tray even when the prompt says “No power”.",
      picture: {
        src: "/0484-copper.webp",
        alt: "Green copper drops into the tray on the right. The message below the coil reads “18 kg into the furnace”.",
      },
    },
    {
      // Runtime/HomeShape.cs (HomeCost), HomeFire.cs (FireReading), MakerFurnace.cs, MakerDisplay.cs.
      // JourneyQuests.cs (CheckWorkshop, CheckPower), HomeFire.cs (Cold), QuestWindow.cs (furnaceFollowUp).
      // QuestText.cs (ReturnHome), HomeLedger.cs (HomeCable.Length).
      // Runtime/QuestWindow.cs (FurnaceEntrance), QuestText.cs (Charge), HomeBoard.cs.
      heading: "Power the furnace",
      body: "Placing the furnace completes “A furnace at home”. “Power the furnace” completes with the tray empty as soon as the home has power to spare for a melt. If Swift is plugged in and the quest still waits, check her battery. After the graphite flight, park with Swift’s left socket within 30 m of the shelter socket or power post. If the visor says the cable can’t reach, lift off and park closer.\nFree your hands and aim at the loose end. Press E or Square at “Take the power cable”. Follow “Ship socket” and press again at “Connect the power cable”. If the quest marks “Power post lever”, press E or Square twice from off or once at “Let the ship charge your home”.",
      picture: photos.port,
    },
    {
      // Runtime/QuestText.cs (StillToMake), Maker.cs (Pending), Inventory.cs (MachineQuest).
      heading: "From ore to bars",
      body: "At “Door around corner”, walk around the shelter to the door. Step inside and the mark moves to the furnace. Empty your hands and press E or Square at the furnace. Read “You still need” in Quests for missing ingredients. The quest at the bottom of the furnace window tells you how much more to make. It counts bars in the tray and the batch already melting. Collect the bars from “Bars out” before crafting or printing. If you lose the connection while loading ore, check the tray and your pack when you rejoin.\nEach melt uses one lump of ore. For steel, add one lump of Graphite for every four lumps of Iron. The furnace uses a quarter of the graphite per melt and keeps the rest. Better ore yields more bars for the same energy. To take down a working furnace, empty both trays first. If a batch is still melting, the first attempt puts the ore back in the tray. Take it out and try again.\nWithout power, the drawer stops. Ore waits in the tray on the right. With power, it slides down a chute into the open pot. The more power the furnace gets, the brighter the copper coil glows.\nThe furnace glass above the pot shows what’s being made, a progress bar and the seconds left. At “No coil power”, melting pauses. You can still read the finished bar counts and take the bars. If the lights lose power too, the glass goes dark. Check the cable to Swift. When the pot fills, molten metal pours into the mould below. The drawer slides out with the finished bars.",
      picture: photos.hearth,
    },
    highPort,
    {
      // HomeFire.cs (ReadyBars, DrawFire).
      // HomeBoard.cs (prompt), HomeFire.cs (FireReading), Crafting.cs (PrinterPrompt), HomeYard.cs (Supply), MakerSound.cs, MakerPrinter.cs.
      heading: "Check furnace and printer progress",
      keywords: ["hand prompt", "cable", "drawer", "missing ore"],
      body: "With empty hands, aim at the furnace to see what it’s making or what it needs. If you placed a post, follow the floor cable to it when Swift feeds the furnace. On home power the cable runs into the floor. Listen for the hum and the pour. Watch the batch progress and seconds left on the furnace glass. When you hear the ring, check the drawer contents above “Ready to take”. The furnace lists counts for up to two materials. At “+ more”, check the lower rows of “Bars out” for the rest.\nLook inside the printer. The print grows layer by layer and the work light gets brighter. When the light turns white, the bed slides out. At “Take”, press E or Square.",
      picture: photos.printer,
    },
    {
      // Runtime/OreBox.cs (Tipping, HandleBox), HomeBoard.cs (TipBox), DoorHabits.cs (ReadUse).
      heading: "Tip in an ore box",
      body: "Stow the Builder. Carry a loaded box to the furnace and tap E or Square. Watch the box tilt and the ore pour into the tray.\nIf the box is standing within 2.6 m of the furnace, aim at the furnace with empty hands. Tap to open it or hold E or Square, point down to “Tip in” and release. If you joined a friend’s flight, pick up the box first. Ore that won’t fit stays in the box.",
      picture: {
        src: "/tool-box-ground.webp",
        alt: "A heap of ore rises above the rim of the box on the left.",
      },
    },
    {
      // Runtime/Inventory.cs, MakerDisplay.cs, HomeFire.cs (Waits), Maker.cs (Next, Spare), Substance.cs (Smelt.Table).
      heading: "Read the furnace beside your pack",
      // HomeLedger.cs, Maker.cs (Unload, WirePercent, CopperForWire), MakerDisplay.cs, HomeFire.cs.
      body: "If a melt won’t start, look below “Bars out” for what to add and how much. At “Load ore to start”, put ore under “Ore in”. In Creative, the empty tray also shows recipe tips. “Batch loaded” means the furnace has taken the ore. Wait for “Making” before adding more. Once a batch starts, the strip shows the product, ore and power supplied out of 20 kW. Close the window to see the progress bar and seconds left on the furnace glass.\nFor steel, load Iron first. Graphite alone can melt into carbon. At “Put 1 Graphite in the furnace for Steel”, move one lump of Graphite to “Ore in”. Without a quest prompt, the furnace says “Add 1 Graphite for Steel”. The furnace glass reads “Needs graphite”. If it needs power, check the power cable at the shelter door or power post. At “Make room in Bars out”, move finished bars to your pack.\n“Next Wire” shows how much of the next piece you’ve made. If the first lump of Copper leaves only a percentage, melt a second lump in the same furnace. Take the finished Wire from “Bars out”.",
      picture: {
        src: "/0529-furnace.webp",
        alt: "Iron is in the tray. A gold diamond marks “Ore in”. Below “Bars out”, First steel says “Put 1 Graphite in the furnace for Steel.”",
      },
    },
    {
      // Substance.cs (Print.Table), Crafting.cs (Begin, Take), HomeCraft.cs (Destination), HomeLedger.cs (Fit), Maker.cs (Deliver), HomeBoard.cs, HandsTools.cs.
      heading: "Print and place a large printer",
      body: "At Swift’s printer, choose Large printer, then Print. In a crew, each captain can start the job aboard their own ship. When it finishes, anyone aboard can choose Take.\nCheck the belt slot your shelter crate left free. If the printer went into your pack, move it to the belt. Select it, aim at a finished floor in the same home as the furnace and left-click or press R2 to place it.\nWith empty hands, aim at the powered printer. The weight beside Storage rises as bars arrive. Tap E or Square to open the printer or take a finished print. To reach the bars, hold E or Square, move the mouse or right stick down to Storage and release.",
      picture: {
        src: "/0471-wheel.webp",
        alt: "The lower half of the wheel highlights Storage, 0 kg, below Open printer.",
      },
    },
    {
      heading: "Print a suit",
      keywords: ["field suit", "deep cold suit"],
      body: "Press E at the large printer and choose a field suit or a deep cold suit. Choose Print to use bars from the printer, your pack and a nearby ship. Short of bars? Choose Order from furnace. The printer lists the bars it needs and starts once they’re all inside. Leave two pack slots free and press E at the printer to collect the finished suit.",
      picture: photos.suit,
    },
    {
      // Runtime/MakerDisplay.cs (DrawPrinter, DrawPrint), JourneyNext.cs (DrawNeeds), HandsMenu.cs (On, Offer).
      heading: "From Print to Take",
      keywords: ["controller", "ship printer"],
      body: "At Swift’s printer, the recipe for your pinned Hand lamp, Ore box or Oil canister quest comes first. Use Page Up and Page Down or L1 and R1 to turn pages. You can also scroll with the mouse wheel and choose with the up and down arrows.\n“Nothing to print yet”? Collect one of the materials in a recipe or the ore it comes from. At the ship printer or the large printer, choose a recipe and check “Have / need” for each material. For your next task, open Quests.\nOn a controller, select Print. Leave the selection on the progress bar. As the part grows, the screen shows the time left and power draw. When “Printing” changes to “Take”, press again to collect the item. If you moved the selection elsewhere, return to Take first.",
      picture: {
        src: "/0346-print.webp",
        alt: "Hand lamp is first in the list. Steel, glass and wire each show 1 / 1 in the pack.",
      },
    },
    {
      // Runtime/CrewHomes.cs (ServerWorld.Run), HomePower.cs (Keep, Heat).
      // Runtime/HomeFire.cs (PowerTip), JourneyNext.cs (Hunger, ClearHunger).
      heading: "If the printer or furnace stalls",
      body: "If a printer goes dark and stops moving, check its power. A new shelter starts dark. Plug its cable into Swift. A door cell alone can run the light and air unit but cannot power the printer. The printer and furnace use spare power and leave the last 25% of battery charge alone. Add solar panels in daylight or plug the power cable into your ship. Set the post to charge your home. If the printer still says “Waits for power”, check the ship’s power. If power returns or work stops, you won’t get a late “Almost no power” reminder.",
      picture: photos.post,
    },
  ],
  drawing: {
    src: "/furnace-feed.svg",
    alt: "Ore goes into the furnace. With no orders waiting, the 2 kg printer gets the bar before the 8 kg printer.",
    caption:
      "Printers with an order waiting for that bar get priority. Otherwise the bar goes to a printer without a pending order. In either group, the lightest load wins. Printers skip deliveries while printing or when out of room.",
  },
  related: ["shelter", "ores", "freight", "home", "power-post", "battery", "room"],
};
