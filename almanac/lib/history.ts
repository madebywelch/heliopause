import type { Entry } from "./catalog";
import { SourceError } from "./game";

type Change = { text: string; ids: string[] };
type Build = { number: string; date?: string; changes: Change[] };

// Words the notes use for an entry other than its full name.
const heavyShip = /\b(?:cargo.*ladders|ladders.*cargo)\b|^Every ship has a foam gun/i;
const subjects: Record<string, RegExp> = {
  system:
    /\b(?:Browse planets and moons|map centres the system|star's surface|Cinder|planets on rings|planet, its moon|circles close to the sun|planets, moon and star|four planets of different size)\b/i,
  "multi-tool":
    /\b(?:The scan prompt now|track cuts on the tool|digging beam|On long digs|The detector lights|The life detector labels|You can dig out of a buried Swift|Holding left click or R2 with Scan|The beam catches exposed ore|Friends tuck the claw|Friends grip the rim|See hold progress|stops digs that would undermine a floor|Inside Swift, the Builder|Mine loose ore|Builder ring|forked beam|mining beam|Hold the beam|new Builder|Digging tips|Combine four tools in your pack|tool ring)\b/i,
  "first-flight":
    /\b(?:New crew flights|Crew servers keep homes|Pack and storage rows|The spare air valve|XP taps|Friends wear their colour|With empty hands, type|Earn XP|Ask for help in Nearby chat|Storage fits its rows|Drop items from your pack|Pack tabs stay put|Read oxygen time|You wake in your own suit|Hear items land|Drop a stack|Dropped items|Open your inventory|Refill your suit|Stuck on foot|After fainting|Wake up cold|Dedicated servers|Nearest pilots|Your pack shows how|Swift sounds a warning|Door switches|Start in everyday clothes|You see your pace|Aim prompts fit|Swift's quest guide counts down|Swift's fan arms|Ore names match|A crewmate's graphite|Friends join your shelter|A crewmate's first iron|Left adrift|Your lamp lights the cave floor|See who needs to update|Join a session|hand lamp's rear light|New Swift guests|in a low hover|Swift's helm shows speed|field pack|Press E too far|Empty hands hang|Your hand pulls back|Boots sound like soil|Swift's engine supports|Hold C or L2|At the helm, Home and ore|You can stay on foot|Tools and fuel cells left|Hold for one second to call the ship|Visor oxygen time|Your lit belt lamp|Swift's quest guide calls|Find graphite no longer asks|Report review|Sign in from the Windows launcher|Air slows your ship|Your flight now saves|reserved pilot name|Multiplayer explains|Hear steel the moment|See your oxygen reserve|Swift's quests guide you down|When Swift is upside down|The quest now says to brake|Tab shows the ground grid|Brace an overturned Swift|Brake once|Quests opens from Pause|Flying low from the helm|Stepping in and out|The pickup prompt|Your suit lights|Split stacks|Friends start a new journey|New crews land|Press Use to switch your hand lamp|Find graphite shows|The suit gauge|DualSense belt button|Turn off heating|damaged ship's side door|flight panel shows door damage|Door prompts now|Inner doors show|The air page draws|Joining a friend warns|Soil settles as you pull|Your visor groups|Pause buttons|The outside camera|The end of your ship|Tap Use for a door|Safe autopilot brakes|Prompts by your aim|Hear landing legs break|Hear a warning before fast airflow|Machine and cargo prompts|Quest steps tick off|Guests keep their last few kilos|Smoother outside view|Your visor follows the first eight quests|The multi-tool ring now shows only|Completed quests|First steel remembers|Pickup messages wait|First iron shows|Switching ships|Paused flight hints|Joining your crew|Shorter hints in settings|The quest list now names the oil canister|Open Attributes in Quests|First iron and First steel|beside Continue|Quests guides|Open Quests|Quests remember|cabin suit card|Almanac hint|flight display warns|Apple silicon Macs|Windows now reads|Enlarge an Almanac photo|Flight panel now shows|sky loads|account page shows|Flight shows boarding steps|Almanac opens to Getting started|Report notes stay|field suit card|Locker, ship and furnace slots|Jump, zoom photos|parked Kestrel|Review crate purchases|Almanac search|Terrain alerts|Read speed, gear|Hold Shift alone|Power and cabin air|launcher sign-in|browse the Almanac|belt folds away|launch cues|Keys leave the dash|reopen a saved report|Warnings stay above windows|whole pack and belt|Hatch warnings|Open the Almanac from menus|Point at an item|brace a broken frame|awake Thimblebacks|builder shows SITE|Tap Use for a door|Door and Swift roof|old Intel drivers|ground shaders|D-pad left seals|local crew servers?|Late arrivals see how much oil|saved tripod pour|Ground refreshes|Animal deaths are remembered|Friends who join later|New flights start with one multi-tool|Guest pilots can form a party|Mac sign-out|Steep moon rock landings|Lamp, spare air|Let go to coast|landing gear locks|landing gear at any speed|Only R levels|Stay signed in to the mega server|host changes ships at home|Guest fuel cells|fuel cell you held before reconnecting|Join mega server|(?:Rejoin|Sign out of) the mega server|Your breath hangs|Cabins lose heat|Without a suit|parked ships|host's fuel cells|idle controller|shiver in the cold|Quit stays selected|monocular|life detector and foam gun|report (?:a problem|problems)|ask the Almanac|unanswered questions|older Almanac|suit closets|ship doors stay open|sprint along walls|review a (?:saved )?shot|passenger on their last air|footsteps and earth|footsteps soften|closing a bulkhead|match the screen|ship's hatch opens|Almanac pictures|full screen reset|F1|PS5 controller light|controller vibrates only|run uphill|brief controller taps)\b/i,
  freight:
    /\b(?:Your lit belt lamp|Swift lowers your ore box|A loaded ore box|After the hand lamp, fly copper|You can see copper fall|the ore box|winch holds cargo|Hold Use at home machines|Machine and cargo prompts|Review crate purchases|Ship panels warn|building crate and ore box|swap the ore box|oil canister rides|cargo.*ladders|ladders.*cargo|same ladder rung|bottom rung|ladder for you and your cargo|secure cargo|reusable straps|sew twice as many straps|old freight orders|trade a Dray load of iron|Lumen nickel|captain's ladder|straps pull)\b/i,
  furnace:
    /\b(?:Printer screens show|Swift's printer shows|Quests count bars|The power quest names|Furnace quests|Take the carbon|Tipping an ore box|First steel tells you|Hear steel the moment|The quest shows how to level Swift|After the hand lamp, fly copper|Plug your shelter into Swift|Printers go dark|Hold Use at home machines|Pack recipes|The lamp quest|Printers show what you need|coil hum|powered furnaces|Builder wheel shows how many blocks|machines now run on power|large printer|order a suit|Print stays selected)\b/i,
  places:
    /\b(?:The map card stays|the Home label stays clear|on the local star map|Swift's arrow and distance|Ore markers and distances|Shorter hints in settings|Maps show|Map spots|Marked places|map centres the system|map pointer|Ground map labels|closes the map|Warp to closer marks|polar landing marks|Click a globe|map opens around you|Warp around a world|star map shows each satellite|track satellites|same satellites|last satellite pass|satellite home|satellite silence)\b/i,
  "getting-started":
    /\b(?:Lamp off in a pit|The pit work light|The hand lamp no longer|a cool white hand lamp|Two optional quests|Door prompts show|Print a field suit|Wake in Swift|After the lamp|Copper by air guides|Quest hints match|Printer quests guide|Short power cable prompts|The shelter and Swift|Swift sounds a warning|Start in everyday clothes|Swift's first Iron marker|Swift's printer shows|Swift's quest guide counts down|Swift's ore markers|The power cable tells you|Swift's socket tells you|The beam catches exposed ore|The multi-tool shows ore names|Ore names match|A crewmate's graphite|Friends join your shelter|A crewmate's first iron|Quests say what you lack|Step closer clears|Swift scans keep quests clear|Quests keep iron|Quests use pack ore|Quests show where to stow|hand lamp's rear light|The hand lamp dims|Press E too far|Tap or hold E|Swift's quest keeps guiding|The power quest names|The loose cable|Early quests use|Furnace quests|At the helm, Home and ore|Ore quests show where|Swift's quest shows Connect|Copper by air marks|A dropped power cable|Take the carbon|Swift's scanner follows|Ore quests keep showing|Tipping an ore box|The hand lamp quest|Follow quartz and copper|Quests tell you to stow|The shelter shows the pickup|Dig past tight corners|A loaded ore box|First steel tells you|When Swift is too far|Swift's quest guide calls|Find graphite no longer asks|Sign in from the Windows launcher|Hold Dig on a copper vein|Power the furnace lists braking|Fill the oil canister anywhere|Marked graphite|Graphite stands above|Sign in to see your reserved|Hear steel the moment|Ore quests keep to one find|Aiming beside Swift|The quest shows how to level Swift|Swift's quests guide you down|When Swift is upside down|The quest now says to brake|After the hand lamp, fly copper|The quest shows how to fly Swift home|Plug your shelter into Swift|Quests opens from Pause|Brake once|The ore quest shows|One click places|The arrow guides|Quests guide you from crafting|Swift's ore quests|step back to dig|Find graphite shows|Short of blocks|Your first building gets|Lamp and graphite|Swift's first scan|Quests name the controller|The lamp quest|Pack recipes|Press Tab at the helm|Quests name the ore|Direct3D 12 prepares|Craft a furnace or power post|Quest steps tick off|crewmates sitting in chairs|Your visor follows the first eight quests|First iron marks|Oil at home|A light to carry|First steel remembers|Power the furnace (?:counts|warns)|First iron shows|The furnace quest|New journeys skip the long pause|The quest list now names the oil canister|Open Attributes in Quests|First iron and First steel|beside Continue|Quests guides|Placement prompts|Quests guide building|Open Quests|Loading animals uses less temporary memory|main menu|launcher shows the download|On Windows, see|Windows now prepares|download page explains|shelter door|Builder ring)\b/i,
  creative:
    /\b(?:another ship with F4|Place and undo a whole Galekite colony|place Vesper wildlife|Placed ships)\b/i,
  stitchcase: /\bTiny animals cast soft shadows\b/i,
  thimbleback: /\b(?:choose cold sleep|cold sleep window)\b/i,
  lumen: /\bTuftlings\b/i,
  "lumen-plants": /\bThawfold\b/i,
  "vesper-plants":
    /\b(?:Burrowbushes|New trees, fruit|Nine new trees|Sunroofs|Felled willows|Keepnut shrubs|a trunk cracks|Low plants on Vesper|Tidewillow|Cold sleep hand cases|Tap Use to tend plants|sedge is taking root|choose cold sleep|Carry plants (?:palm up )?with their soil|cold sleep window|Cold sleep cases click|Recharge plant cases|recharge cold sleep cases|Pipereed|Keepnuts?|Knotbloom|plant and harvest sedge|carry sedge|sealed sedge cases|cut sedge|sedge cuts|Spread compost|lift sedge|Ribbon Sedge|Short sedge|Tidewillows|meadow ferns|Hollowheath|lantern mats?)\b/i,
  rime: /\bTidefelt\b/i,
  ochre: /\bPanewort\b/i,
  vesper:
    /\b(?:Deep snow looks brighter|Morning fog|Undermined rocks|loose basalt|Basalt rocks drop|Vesper animals|Stones and sedge|Surf fades into wisps|Distant trees cast shadows|Distant Tidewillows|Woodland haze|wet willow leaves|fallen willow leaves|Grazers can leave dung|Wet leaves collect|Animals in caves|Foldrays fly|shower clouds|lava tubes?|Grazer dung|footsteps again once thunder fades|oil seep|clouds rush past)\b/i,
  "tripod-drill":
    /\b(?:saved tripod pour|Resume tripod drilling|Power the tripod|tripod power plug|tripod unfold)\b/i,
  "compost-bin":
    /\b(?:pellets for compost|Grazers can leave dung|Pick up dung|into compost|dry (?:cuttings|Pipereed) for compost|(?:dung|bread) for compost|Spread compost|Grazer dung is a heap)\b/i,
  "soil-press": /Review crate purchases/i,
  "solar-panel": /\bsolar arrays?\b/i,
  battery: /\bbatteries\b/i,
  charger: /\b(?:chargers?|Builder robots stop charging)\b/i,
  cellarer:
    /\b(?:Twin cold sleep cases|choose cold sleep|Guests can take Cellarbread|Cold sleep cases click|Sand beds (?:show supplies|collect rainwater|tell you)|Check sand and tray moisture|Duskflakes?)\b/i,
  trike: /\bhost's fuel cells\b/i,
  drover: /\b(?:host's fuel cells|Cellarers asleep through their case window)\b/i,
  // Match the title here too so “tripod drilling” cannot lead to Turnstone.
  drilling: /Turnstone's tanks lie flat|(?<!tripod )\bdrill(?:s|ing)?\b/i,
  frost: /\b(?:hull|drive) frost\b/i,
  "home-panel": /\b(?:Guests now see home power demand|last the night without ship power)\b/i,
  shelter:
    /\b(?:The shelter has soft white light|The power cable tells you|Swift's socket tells you|a closed shelter|Friends join your shelter|The power cable bends|Connecting a shelter|socket taken by a shelter|Fold up appears|Swift drops the plug|stow the cable before unplugging|shelter walls|shelter lamp lights|shelter door|fabric skirt|Rain taps on the shelter|The loose cable|The cable clicks free|Swift's quest shows Connect|A dropped power cable|Quests tell you to stow|The shelter shows the pickup|When Swift is too far|Less stutter as your first shelter unfolds|Plug your shelter into Swift|One click places the whole shelter|Placement prompts|shelter door|Build shelters|Shelters and machines)\b/i,
  home: /\b(?:L2 slips|The Builder offers to draw|The Builder shows how much more steel|free wall frame swaps|their unfinished room|quest diamond|Friends start a new journey|New crews land|Short of blocks|The Builder wheel shows which part|Placement prompts|Point at a Builder part|Builder ring|build free in Creative|Builder wheel shows how many blocks|Blocked placements|builder shows SITE|printer, furnace and builder wheel|choose cold sleep|Guests can take Cellarbread|Settle nearby Thimblebacks and Cellarers|Old Foldray shutters|Cellarer beds|Kept Cellarers|rocks now block building|home placement|Dray berth|case window, also at home|Board your finished Dray|at the sand bed|two Foldray families|Fit both Dray engines|Wire the Dray|Sand beds (?:show supplies|collect rainwater|tell you)|crawler builds the Dray|Leaving Build|sand bed to see|Foldray shutter|animal beds on the Habitat page|supplied Dray|Bank soil against a home|After switching tools|Order a Dray|Dray outlines?|Builder and the Soil Hose|(?:your|closed|torn|each) home|home (?:parts|frames|doors)|homes)\b/i,
  pad: /\b(?:The Builder shows the whole greenhouse|robots can finish home frames|Vesper rocks now block building|Dray berth|tilted pad plates|(?:join|return) a greenhouse|Dray outlines stand on sloped pads|greenhouse on a finished pad)\b/i,
  room: /\b(?:free wall frame swaps|Room lamps|Place a table|Aim at a home locker|Base windows|Wall thermometers|Heater and cooler|Home doors need power|Hold Use at home machines|Door and Swift roof|Wall heaters glow|home doors (?:stay open|respect Close behind me)|suit closets)\b/i,
  "air-unit": /\bhomes lose air\b/i,
  "oil-tank":
    /\b(?:Hold Use at home machines|Oil at home|draw oil from a home tank|oil canister and the foam refill)\b/i,
  liquids:
    /\b(?:Pumps stop shaking|Each ore and liquid|Ore ready to scan|oil|brine|Seep bubbles|The pump knocks)\b/i,
  ores: /\b(?:Scan within 12 km|Freshly cut graphite|Loose quartz|Rocks fall into the hole|A full pack|Keep mined ore|collect whole ore|Ore names match|Loose copper|Swift scans keep quests clear|Quests keep iron|graphite ledges|Rust washes downhill|The ore your quest|The scan says how deep|Ore and building sounds|Early quests use|Swift's printer shows the full name|At the helm, Home and ore|Ore quests show where|Swift's scanner follows|Follow quartz and copper|Hold Dig on a copper vein|Marked graphite|Graphite stands above|the scanner shows how far|Ore quests keep to one find|Dig catches exposed graphite|step back to dig|A light to carry|Each ore and liquid|Find graphite shows|graphite marker|Swift's first scan|Lamp and graphite|Press Tab at the helm|Quests name the ore|mining beam|belt folds away|hull plate|ore|banded iron|load of iron|reusable straps|print a satellite)\b/i,
  // A bare "builder" can also mean the hand tool or Heron's ship role.
  robot:
    /\b(?:Wire the Dray|crawler builds the Dray|robots?|builders|(?:a|one|each|free|lone|second|your) builder(?! part)|builder hose)\b/i,
  "sealing-foam":
    /\b(?:The air page draws|Hull scans now end|Hold O to see hull damage|windows of your Swift|hull tear|puncture|(?<!trails of |wisps of )foam|oil trickle into the ship printer|hull holes)\b/i,
  "power-post":
    /\b(?:The power cable tells you|Swift's socket tells you|The power quest names|A dropped power cable|Quests tell you to stow|First steel tells you|When Swift is too far|The quest shows how to level Swift|Prompts and the Almanac now call it a power cable|Power the furnace warns|Power posts show|The power post recipe|Quests guide you from crafting|Pack recipes|Quests name the ore|Swift stays plugged in|Swift's power cable)\b/i,
  "soil-hose":
    /\b(?:Grass clears as you dig|Nearby ground updates|Digging slows|On long digs|both your hands hold the rim|rock at the foot of a pit wall|Basalt rocks drop|The work light reaches|Large rocks stay solid|Loose basalt stays|stops digs that would undermine a floor|Pit walls show|Tap jump against the rim|Broken gravel|Your last dig|You can quit safely while another pilot is mining|The dig prompt|Soil settles as you pull|The multi-tool ring now shows only|pit lighting|Your work light|Iron bands stay visible|(?:fall through the far wall|see through the rim) of the first iron pit|Looking around in trenches|aimed digging|Loose earth falls in|Dirt falls onto the ceiling|whole pack and belt|Combine four tools in your pack|switch one claw|late pour|claw mode|Bank soil against a home|After switching tools|Dig by a living Cellarer|Dig beside a Panewort|earth moving through the hose|dig outside|digging now give brief controller taps)\b/i,
  wells: /\b(?:tap oil|well screen|Turnstone's mast)\b|\bWELL\b/,
  dray: heavyShip,
  turnstone: heavyShip,
  kestrel: /^Every ship has a foam gun/,
  heron: /^Every ship has a foam gun/,
  swift:
    /^(?:The scanner sweeps|Your pack shows how|Swift sounds a warning|Door switches|Press E anywhere on Swift's helm door|At the helm, Home and ore|You can stay on foot|Swift's quest guide calls|Find graphite no longer asks|Air slows your ship|Swift's quests guide you down|When Swift is upside down|The quest now says to brake|Tab shows the ground grid|The pickup prompt|Stepping in and out|Door prompts now|Cruise keeps your speed|Tap Use for a door|Prompts by your aim|Hear a warning before fast airflow|Start a new journey with Ore|Every ship has a foam gun|Hold O to see hull damage|Step out in orbit|Only R levels|Hear clouds rush past|All five ships have|Board on folding steps or climb out through the roof|Ridges between the landing legs)/i,
};

// The site is built just before the newest build is committed, so that one takes `today`.
export function history(
  notes: string,
  log: string,
  entries: Record<string, Entry>,
  today?: string,
) {
  const dates = new Map<string, string>();
  for (const [, date, number] of log.matchAll(/^(\d{4}-\d\d-\d\d) .* in (\d{4})$/gm)) {
    dates.set(number, date);
  }
  // The first change list (0045) included five builds between two same-day commits.
  if (dates.get("0039") === dates.get("0045") && dates.has("0045")) {
    for (let i = 40; i < 45; i++)
      dates.set(String(i).padStart(4, "0"), dates.get("0045") as string);
  }
  const builds: Build[] = [];
  const names = Object.entries(entries).map(([id, entry]) => ({
    id,
    since: entry.since,
    helm: id === "first-flight" || !!entry.ship,
    pattern:
      id === "room"
        ? /(?<!drill |more |leave |air page draws your )\brooms?\b/i
        : new RegExp(`\\b${entry.name.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}s?\\b`, "i"),
  }));
  for (const raw of notes.split("\n")) {
    const line = raw.trim();
    if (!line) continue;
    const current = builds.at(-1);
    if (/^\d{4}$/.test(line) && (!current || current.number > line)) {
      builds.push({ number: line, date: dates.get(line), changes: [] });
    } else if (current && line.startsWith("- ")) {
      let text = line.slice(2);
      // CragField.Update and Draw require CragRule.Trial, set only by test views.
      if (current.number === "0522" && /^(Basalt columns meet|Vesper's basalt shows)/.test(text))
        continue;
      // FloraMats.Matted requires terrain revision 4.
      if (current.number === "0521" && text.startsWith("Low plants on Vesper"))
        text =
          "Low plants on Vesper grow in mats with open ground between them in the terrain preview";
      if (current.number === "0518" && text.startsWith("The Almanac follows")) continue;
      // IslandStream.DrawStones requires terrain revision 4 (LandingSite.PreviewTerrain).
      if (current.number === "0518" && text.startsWith("Loose basalt stones"))
        text = "Loose basalt stones dot bare ground in Vesper’s terrain preview";
      if (current.number === "0517" && text.startsWith("A friend without a suit"))
        text = "Without a suit, you stay visible to friends";
      // CragField.Update needs CragRule.Trial, set only by test views.
      if (
        current.number === "0515" &&
        /^(Added a guard against a rain crash|Broken basalt|Vesper's preview basalt)/.test(text)
      )
        continue;
      // These describe guide edits. JourneyQuests.cs still has one SeatOrCanister quest.
      if (
        current.number === "0455" &&
        (text.startsWith("The Almanac shows") || text.startsWith("Getting Started now covers"))
      )
        continue;
      // HullPlating.ReadShapes and HullLinings.Read finish before background work starts.
      if (current.number === "0421" && text.startsWith("Switching ships"))
        text = "Switching ships now ends all reads of the previous ship’s hull data";
      if (current.number === "0417" && text.startsWith("The Almanac shows")) continue;
      if (current.number === "0276") {
        // Only test views enable KeepnutPair.Arrived. CrewStay still starts a host pilot.
        if (text.startsWith("Gather half the Keepnuts")) continue;
        if (text === "Guest pilots can form a crew without a host ship")
          text = "Guest pilots can form a party without inviting the host";
      }
      if (current.number === "0278") {
        // KeepnutPair is still off. No live flight calls Patch.Sip, and FloraPasture
        // can cut sedge or hay despite the Pipereed hint in HomeCompost.
        if (text.startsWith("Char 400 Keepnuts")) continue;
        if (text.startsWith("Each Knotbloom feeds"))
          text = "Each Knotbloom feeds one Wickwing per day and refills at dawn";
        if (text.startsWith("Dry cuttings for compost"))
          text = "Dry cuttings for compost come from rooted Ribbon Sedge";
      }
      // KeepnutPair.Arrived is set only in test views, never in a flight.
      if (current.number === "0287" && text.startsWith("Lift a knee-high Keepnut"))
        text = "Wild Keepnuts are unavailable in this build, so you cannot transplant one.";
      if (current.number === "0286" && text.startsWith("Sand beds collect rainwater"))
        text = text.replace("30 Panewort skins", "30 g of Panewort skins");
      // No flight calls FoldrayFamily.JoinMate, so KeeperSleep.AtCradle cannot offer a case.
      if (current.number === "0298" && text.startsWith("A departing Foldray family"))
        text = "Wild Foldrays stay at the nest. You cannot take a family home in a Hand case.";
      // No flight creates LeafturnerAudio or places a Leafturner in 0353.
      if (current.number === "0353" && text.startsWith("Up close, hear Leafturners"))
        text = "Leafturners cannot be heard in flight in this build.";
      if (current.number === "0301" && text.startsWith("A Turnstone plan reserves"))
        text =
          "At the Dray berth, a new Turnstone plan reserves 40 hard alloy bars until cancelled";
      // In 0378 OrePreview.Mining stays at default. Only OreBox.Knock plays on landing.
      if (current.number === "0378" && text.startsWith("Hear each piece of ore"))
        text = "Hear each lump of ore land in your pack or ore box";
      // Only FaunaPlacementViews calls PlaceAnimal in 0380. No flight offers placement or undo.
      if (current.number === "0380" && text.startsWith("Place a whole Stonepip colony")) continue;
      // FloraShy.Hides selects only the Brook Lantern Mat.
      if (current.number === "0381" && text.startsWith("Plant lids"))
        text = text.replace("Plant lids", "Brook Lantern Mat lids");
      // CreativePlacement.cs first connects PlaceAnimal to the catalog in 0388.
      if (
        current.number >= "0382" &&
        current.number < "0388" &&
        /^Place (sea animals|a Cellarer town|Hearthkeeper families|Menders,)/.test(text)
      )
        continue;
      if (current.number === "0388" && text.startsWith("Use the new Builder"))
        text = "Use the new Builder, browse the Almanac, place animals and build free in Creative";
      if (current.number === "0389" && text.startsWith("The flight guide"))
        text = "Look above the crates on Swift’s porch for the foam gun beside the socket";
      // PilotEffects.cs has no implementation of ReadPilotRanks in 0405. All ranks stay at zero.
      if (current.number === "0405" && text.startsWith("Keep pace longer")) continue;
      // HomeFire.DrawFire has no caller in 0406. Time and output are visible in MakerDisplay.
      if (current.number === "0406" && text.startsWith("The furnace shows"))
        text = "Open the furnace to check missing ore, batch time and finished bars";
      // Preview terrain is outside the playable journey. The two guide edits describe existing controls and signing.
      if (
        current.number === "0470" &&
        /^(Afternoon haze|Preview terrain|Both download guides|The flight guide)/.test(text)
      )
        continue;
      // LandingSite.Varied is preview only. ReliefMap.DefaultTerrain is 2 in a normal
      // journey. Strata.Regional (and the natural seep target in OreSweep) requires 4+.
      if (
        current.number === "0472" &&
        /^(Swift can find natural oil|River beds on Vesper|Broken rock ledges)/.test(text)
      )
        continue;
      // LandingSite.Varied gates terrain 4. See IslandStream (_SunFloor, _BiomeLand),
      // FloraPipereed.DrawMargins and OceanWorld.RiverTree. Terrain 3 saves retain the inlet.
      if (
        current.number >= "0477" &&
        current.number <= "0484" &&
        /^(Hot dry basins|Young Tidewillows|Vesper 4's|Pipereed grows in sheltered|Dark soil and gravel|Low banks stand out|Fewer deep trenches|More of Vesper's riverbanks|Vesper's rivers stay|Vesper's river forks|Vesper's inland rivers)/.test(
          text,
        )
      )
        continue;
      // FloraRunners.AimClump callers, OceanWorld.RiverTree and IslandStream._SunFloor
      // all require the preview terrain for these inland beds, banks and valleys.
      if (
        current.number === "0486" &&
        /^(Low flights over preview|Lift and replant Pipereed runners at inland|Surf washes farther|Vesper's wide tributaries|Dry valleys have)/.test(
          text,
        )
      )
        continue;
      // IslandStream enables _SunFloor only on preview terrain 4 (ReliefMap.DefaultTerrain).
      if (current.number === "0490" && text.startsWith("Gravel lies")) continue;
      // Both changes in 0488 require _RiverTreeOn in Horizon and Breakers.
      // Keep the sole release note in the archive with its terrain restriction.
      if (current.number === "0488" && text.startsWith("Vesper's rivers"))
        text =
          "In the terrain preview only, Vesper’s rivers blend into the sea as seafoam trails thin out";
      // FloraField.Recruit applies BrushCover only on Vesper terrain 4.
      if (current.number === "0492" && text.startsWith("Ferns and bushes"))
        text =
          "In the terrain preview only, ferns and bushes grow in clumps along the edges of Vesper’s woods, leaving winding paths between them";
      // LandingSite.SurveyHome only uses LandingPlaces with Varied on preview terrain.
      if (current.number === "0491" && text.startsWith("Vesper crew hosts"))
        text =
          "In the Vesper terrain preview, crew hosts and solo pilots with the same seed start in the same clearing";
      // CragRule.Grow requires Trial, set only by test views.
      if (current.number === "0495" && text.startsWith("Vesper's basalt walls")) continue;
      if (current.number === "0494" && text.startsWith("Vesper preview starts"))
        text = "In the terrain preview, Swift’s ramp looks out onto fuller groves on Vesper";
      // The guides describe existing door repairs and digging.
      if (["0503", "0504"].includes(current.number) && text.startsWith("The Almanac shows"))
        continue;
      // Two homes here means separate networks, not shelters.
      if (current.number === "0500" && text.startsWith("Multiplayer explains"))
        text = "Multiplayer explains how to join friends on different networks";
      // Journey.Start sets StandingSchist for solo terrain 2 and 3. Preview clearings use 4.
      if (current.number === "0500" && text.startsWith("Graphite stands"))
        text = "Graphite stands above the soil on new solo journeys in Vesper’s western bay";
      if (current.number === "0500" && text.startsWith("Vesper preview starts"))
        text = "In Vesper’s terrain preview, herds graze beside the landing clearing";
      // Strata.Regional limits the offset to the terrain preview.
      if (current.number === "0499" && text.startsWith("The scanner shows how far"))
        text =
          "In Vesper’s terrain preview, the scanner shows how far your aim is from a nearby vein";
      // 0498 updated the guide. HomeLedger.cs (HomeCable.Length) still allows 30 m.
      if (current.number === "0498" && text.startsWith("The Almanac shows how to land Swift"))
        text =
          "Getting started shows where to land Swift so the 30 m power cable reaches from the shelter socket to the ship’s left side";
      // LandingBake.Rate rejects a start without a visible tree within 32 m of the ramp.
      if (current.number === "0496" && text.startsWith("Vesper preview starts"))
        text =
          "In the terrain preview, Swift lands on Vesper with trees in view within 32 m of her ramp";
      // The preview paths shipped in 0492. Only their Almanac picture changed here.
      if (current.number === "0497" && text.startsWith("The Almanac shows winding paths")) continue;
      const ids = names
        .filter(
          ({ id, since, pattern, helm }) =>
            since <= current.number &&
            ((helm && /\b(?:terrain|ship) radar\b/i.test(text)) ||
              (id !== "drilling" && pattern.test(text)) ||
              subjects[id]?.test(text)),
        )
        .map(({ id }) => id);
      text = text
        .replace("Choose a world", "Choose a planet or moon")
        .replace("Warp around a world", "Warp around a planet or moon")
        .replace("Change worlds", "Switch planets or moons")
        .replace("worlds start empty", "planets and moons start empty")
        .replace("on a world", "on a planet or moon")
        .replace("Four planets of", "Three planets and a moon of")
        .replace("on all four planets", "on three planets and Rime");
      current.changes.push({ text, ids });
    } else throw new SourceError(`Unexpected change list line: ${line}`);
  }
  if (!builds.length) throw new SourceError("Empty change list");
  if (dates.size) builds[0].date ??= today;
  // Entries also point to builds from before the change lists.
  // The first commit of the game and 0008 are of the same day, so 0007 is too.
  dates.set("0007", "2026-12-24");
  dates.set("0008", "2026-12-24");
  const newest = builds[0].number;
  const listed = new Set(builds.map((b) => b.number));
  for (const number of new Set(Object.values(entries).flatMap((e) => [e.since, e.changed]))) {
    if (number < newest && !listed.has(number))
      builds.push({ number, date: dates.get(number), changes: [] });
  }
  return builds.sort((a, b) => b.number.localeCompare(a.number));
}
