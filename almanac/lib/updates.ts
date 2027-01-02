import { builds } from "./builds";
import { entries } from "./entries";

const buildPictures: Record<string, [string, string]> = {
  "0553": ["multi-tool", "/cut-iron.webp"],
  "0552": ["vesper", "/0552-fog.webp"],
  "0551": ["reedhart", "/0551-stripes.webp"],
  "0550": ["swift", "/0552-door.webp"],
  "0549": ["home", "/home-panel-tabs.webp"],
  "0548": ["vesper-plants", "/0548-sunroof.webp"],
  "0547": ["getting-started", "/0547-orbit.webp"],
  "0546": ["vesper", "/0518-basalt.webp"],
  "0545": ["first-flight", "/0545-hold.webp"],
  "0544": ["ores", "/0544-copper.webp"],
  "0543": ["first-flight", "/0543-drop.webp"],
  "0542": ["ores", "/0542-quartz.webp"],
  "0541": ["ferndiver", "/ferndiver-tail.webp"],
  "0540": ["furnace", "/0529-furnace.webp"],
  "0539": ["getting-started", "/0486-socket.webp"],
  "0538": ["multi-tool", "/0533-iron.webp"],
  "0535": ["getting-started", "/0486-socket.webp"],
  "0534": ["first-flight", "/0470-door.webp"],
  "0533": ["multi-tool", "/0533-iron.webp"],
  "0532": ["ores", "/0500-graphite.webp"],
  "0531": ["ferndiver", "/ferndiver-tail.webp"],
  "0528": ["ores", "/0528-copper.webp"],
  "0527": ["reedhart", "/reedhart-face.webp"],
  "0526": ["vesper-plants", "/0526-roots.webp"],
  "0525": ["ferndiver", "/ferndiver-tail.webp"],
  "0524": ["swift", "/start-door.webp"],
  "0523": ["liquids", "/oil-pump-cable.webp"],
  "0522": ["ores", "/0522-iron.webp"],
  "0521": ["sealing-foam", "/0384-gun-holder.webp"],
  "0520": ["vesper-plants", "/0520-litter.webp"],
  "0519": ["swift", "/cabin.webp"],
  "0518": ["vesper", "/0518-basalt.webp"],
  "0517": ["swift", "/swift-fans.webp"],
  "0516": ["vesper-plants", "/0516-fronds.webp"],
  "0515": ["swift", "/0515-porch.webp"],
  "0514": ["ores", "/drawing-0514-aim.webp"],
  "0512": ["ores", "/0512-dig.webp"],
  "0511": ["getting-started", "/0511-carbon.webp"],
  "0510": ["shelter", "/0486-socket.webp"],
  "0508": ["getting-started", "/0486-socket.webp"],
  "0507": ["swift", "/0507-blocked.webp"],
  "0506": ["getting-started", "/0437-quartz.webp"],
  "0505": ["vesper", "/0505-surf.webp"],
  "0504": ["getting-started", "/0504-launcher.webp"],
  "0503": ["vesper", "/0503-surf.webp"],
  "0502": ["getting-started", "/0437-copper.webp"],
  "0501": ["multi-tool", "/tool-ring.webp"],
  "0500": ["ores", "/0500-graphite.webp"],
  "0499": ["swift", "/0499-tear.webp"],
  "0498": ["getting-started", "/0486-socket.webp"],
  "0497": ["first-flight", "/drawing-0491-brake.webp"],
  "0496": ["first-flight", "/0496-name.webp"],
  "0495": ["getting-started", "/drawing-0491-level.webp"],
  "0494": ["vesper", "/0494-grove.webp"],
  "0493": ["swift", "/drawing-0493-descent.webp"],
  "0492": ["vesper", "/0492-woods.webp"],
  "0491": ["swift", "/drawing-0491-level.webp"],
  "0490": ["getting-started", "/tool-box-ground.webp"],
  "0489": ["power-post", "/0458-post.webp"],
  "0487": ["getting-started", "/start-door.webp"],
  "0486": ["getting-started", "/0486-socket.webp"],
  "0485": ["getting-started", "/drawing-0466-survey.webp"],
  "0484": ["first-flight", "/ground-grid.webp"],
  "0483": ["vesper", "/0462-mist.webp"],
  "0482": ["getting-started", "/0458-craft.webp"],
  "0481": ["freight", "/tool-box-ground.webp"],
  "0480": ["first-flight", "/hand-lamp.webp"],
  "0479": ["swift", "/swift-roof.webp"],
  "0478": ["first-flight", "/0478-locker.webp"],
  "0477": ["getting-started", "/0416-entrance.webp"],
  "0473": ["first-flight", "/drawing-0473-belt.webp"],
  "0472": ["ores", "/0472-scope.webp"],
  "0471": ["furnace", "/0471-wheel.webp"],
  "0470": ["heron", "/0470-leak.webp"],
  "0469": ["first-flight", "/0469-air.webp"],
  "0468": ["swift", "/drawing-0468-cruise.webp"],
  "0467": ["first-flight", "/start-suit.webp"],
  "0466": ["ores", "/drawing-0466-survey.webp"],
  "0465": ["getting-started", "/0437-quartz.webp"],
  "0464": ["dray", "/dray-ladder.webp"],
  "0463": ["swift", "/0463-door.webp"],
  "0462": ["ores", "/0462-graphite.webp"],
  "0460": ["first-flight", "/0460-autopilot.webp"],
  "0459": ["swift", "/0459-door.webp"],
  "0458": ["getting-started", "/0458-craft.webp"],
  "0457": ["first-flight", "/0457-legs.webp"],
  "0456": ["first-flight", "/0456-steps.webp"],
  "0455": ["ores", "/0455-quartz.webp"],
  "0454": ["swift", "/0454-door.webp"],
  "0453": ["getting-started", "/0453-quests.webp"],
  "0452": ["ores", "/0452-ore.webp"],
  "0451": ["getting-started", "/0451-iron.webp"],
  "0450": ["getting-started", "/oil-tank.webp"],
  "0449": ["first-flight", "/0413-continue.webp"],
  "0448": ["power-post", "/power-port-open.webp"],
  "0447": ["soil-press", "/0447-press.webp"],
  "0445": ["soil-hose", "/0445-rim.webp"],
  "0444": ["soil-hose", "/0444-iron.webp"],
  "0443": ["liquids", "/tripod-oil.webp"],
  "0442": ["soil-hose", "/dig-pit.webp"],
  "0439": ["soil-hose", "/dig-pit.webp"],
  "0438": ["first-flight", "/0435-quests.webp"],
  "0437": ["getting-started", "/0437-copper.webp"],
  "0435": ["getting-started", "/home-lived-hearth.webp"],
  "0434": ["first-flight", "/0435-quests.webp"],
  "0432": ["getting-started", "/home-lived-hearth.webp"],
  "0431": ["ores", "/0431-ore.webp"],
  "0430": ["getting-started", "/hose-iron.webp"],
  "0429": ["first-flight", "/swift.webp"],
  "0428": ["getting-started", "/0413-menu.webp"],
  "0427": ["first-flight", "/0435-quests.webp"],
  "0425": ["swift", "/0420-steps.webp"],
  "0424": ["soil-hose", "/dig-tunnel.webp"],
  "0421": ["first-flight", "/swift.webp"],
};

// Keep earlier screenshots in the archive when the live guides change.
function illustration(id: string, src?: string) {
  if (src === "/0472-scope.webp")
    return {
      src,
      alt: "In build 0472, three stripes beside IRON mark a turn of 30° to the right.",
    };
  if (src === "/0356-willow.webp")
    return {
      src,
      alt: "In build 0356, long fronds hang beside bare branches and tufts of leaves.",
    };
  if (src === "/0507-steps.webp")
    return {
      src,
      alt: "Two orange-edged steps unfold below Swift’s open side door in build 0507.",
    };
  if (src === "/0420-steps.webp")
    return { src, alt: "Two orange-edged steps below Swift’s open door, seen from the side." };
  if (src === "/0503-surf.webp")
    return {
      src,
      alt: "A thin streak of foam fades beside a longer white curve around a sandy point on Vesper.",
    };
  if (src === "/drawing-0493-descent.webp")
    return {
      src,
      alt: "Descend and coast with the legs tucked in. Brake when prompted, then lower the legs for touchdown.",
    };
  if (src === "/0492-woods.webp")
    return {
      src,
      alt: "In Vesper’s terrain preview, a sunlit strip of bare ground runs beneath drooping branches beside a patch of ferns.",
    };
  if (src === "/0451-iron.webp")
    return { src, alt: "A gold diamond marks a rust-red rock beneath the label “Iron 8 m”." };
  if (src === "/0452-ore.webp")
    return {
      src,
      alt: "The red outline marks banded iron 537 m away. The white outline marks a quartz reef 798 m away.",
    };
  if (src === "/0455-quartz.webp")
    return {
      src,
      alt: "A line joins “Quartz reef 245 m” to a white outline left of Swift’s window pillar.",
    };
  if (src === "/0462-graphite.webp")
    return { src, alt: "In build 0462 the quest arrow points to Graphite, 2.7 km away." };
  if (src === "/0416-entrance.webp")
    return {
      src,
      alt: "To the right of the shelter doors, the round rain cap sits above the power socket.",
    };
  if (src === "/0459-door.webp")
    return { src, alt: "In build 0459, Swift’s window shows E for Open and F for Auto-close." };
  if (src === "/0431-ore.webp")
    return { src, alt: "An arrow below Find graphite points towards Unknown ore in 0431." };
  if (src === "/0454-door.webp")
    return { src, alt: "Open and Auto-close appear below the aiming dot on Swift’s door window." };
  if (src === "/0453-quests.webp")
    return { src, alt: "First iron gives way to A room of your own on the visor in 0453." };
  if (src === "/0435-quests.webp")
    return {
      src,
      alt: "First steel is marked Current. Seat or oil canister is next in the quest list.",
    };
  return entries[id]?.sections.find((section) => section.picture.src === src)?.picture;
}

export function buildPicture(number: string) {
  const choice = buildPictures[number];
  if (!choice) return;
  const [id, src] = choice;
  return illustration(id, src);
}

// Pick the picture of the action when the entry cover shows something else.
const illustrations: [string, string, string?][] = [
  ["Climb back into a friend", "swift", "/start-door.webp"],
  ["Climb aboard Swift", "swift", "/start-door.webp"],
  ["A wary Ferndiver", "ferndiver", "/ferndiver-tail.webp"],
  ["Meet Ferndivers near", "ferndiver", "/ferndiver-cover.webp"],
  ["The work light reaches", "soil-hose", "/0444-iron.webp"],
  ["Hear the oil pump cable", "liquids", "/oil-pump-cable.webp"],
  ["The tool warns you", "soil-hose", "/0522-soil.webp"],
  ["Pit walls show", "soil-hose", "/0522-soil.webp"],
  ["Banded iron has", "ores", "/0522-iron.webp"],
  ["Up close, a Reedhart", "reedhart"],
  ["Copper ore is bright", "ores"],
  ["Swift's helm shows", "first-flight", "/0522-helm.webp"],
  ["Aim at the foam socket", "sealing-foam", "/0384-gun-holder.webp"],
  ["A fabric skirt", "shelter", "/0521-skirt.webp"],
  ["Tap jump against the rim", "soil-hose", "/dig-pit.webp"],
  ["The scan says how deep", "ores", "/0512-dig.webp"],
  ["Hear the oil pump", "liquids", "/oil-pillow.webp"],
  ["Dry fronds", "vesper-plants", "/0520-litter.webp"],
  ["Ferndivers dive", "ferndiver", "/ferndiver-tail.webp"],
  ["Swift's cabin wall", "swift", "/cabin.webp"],
  ["Loose basalt stones", "vesper", "/0518-basalt.webp"],
  ["Swift's engine supports", "swift", "/swift-fans.webp"],
  ["Ore guidance works", "ores", "/drawing-0466-survey.webp"],
  ["Neighbouring Tidewillows", "vesper-plants", "/0356-willow.webp"],
  ["Print an oil pump", "liquids", "/oil-pillow.webp"],
  ["The power quest names", "power-post", "/power-port-open.webp"],
  ["Dead low Tidewillow", "vesper-plants", "/tidewillow-bare.webp"],
  ["Hanging Tidewillow", "vesper-plants", "/0516-fronds.webp"],
  ["Tidewillow fronds", "vesper-plants", "/0516-fronds.webp"],
  ["Swift's porch lights", "swift", "/0515-porch.webp"],
  ["The loose cable", "shelter", "/0486-socket.webp"],
  ["Hold C or L2", "swift", "/drawing-0493-descent.webp"],
  ["Each battery now", "battery"],
  ["Guests now see home power", "home-panel"],
  ["Ore quests show where", "ores", "/drawing-0514-aim.webp"],
  ["Swift's quest shows Connect", "shelter", "/0486-socket.webp"],
  ["Your last dig", "soil-hose", "/dig-pit.webp"],
  ["Hold for one second", "first-flight", "/drawing-0514-call.webp"],
  ["Ore quests keep showing", "ores", "/0512-dig.webp"],
  ["Tipping an ore box", "furnace", "/0484-copper.webp"],
  ["Copper by air marks", "getting-started", "/0472-iron.webp"],
  ["A dropped power cable", "shelter", "/0486-socket.webp"],
  ["Take the carbon", "getting-started", "/0511-carbon.webp"],
  ["Swift's scanner follows", "ores", "/0499-pulse.webp"],
  ["When Swift is too far", "shelter", "/0486-socket.webp"],
  ["First steel tells you", "getting-started", "/0486-socket.webp"],
  ["The shelter shows the pickup", "shelter", "/0486-socket.webp"],
  ["Swift's door sill", "swift", "/0507-blocked.webp"],
  ["Your lit belt lamp", "first-flight", "/hand-lamp.webp"],
  ["Loose ore drops", "ores", "/hose-iron.webp"],
  ["Dig past tight corners", "ores", "/hose-iron.webp"],
  ["A loaded ore box", "freight", "/tool-box-ground.webp"],
  ["Visor oxygen time", "first-flight", "/0499-air.webp"],
  ["The lamp quest marks", "swift", "/0507-steps.webp"],
  ["The hand lamp quest", "getting-started", "/0437-copper.webp"],
  ["Follow quartz and copper", "getting-started", "/0437-quartz.webp"],
  ["Walk into Swift's open door", "swift", "/0507-blocked.webp"],
  ["Quests tell you to stow", "shelter", "/0486-socket.webp"],
  ["Swift's quest guide calls", "first-flight", "/drawing-0491-brake.webp"],
  ["Find graphite no longer asks", "swift", "/drawing-0505-gear.webp"],
  ["Surf fades into wisps", "vesper", "/0505-surf.webp"],
  ["Sign in from the Windows launcher", "getting-started", "/0504-launcher.webp"],
  ["Report review", "first-flight", "/0504-report.webp"],
  ["Hold Dig on a copper vein", "getting-started", "/0437-copper.webp"],
  ["Air slows your ship", "swift", "/0503-coast.webp"],
  ["Smaller waves", "vesper", "/0503-surf.webp"],
  ["Your flight now saves", "first-flight", "/0413-continue.webp"],
  ["Sign in to see your reserved", "first-flight", "/0496-name.webp"],
  ["Marked graphite", "multi-tool", "/tool-ring.webp"],
  ["Graphite stands above", "ores", "/0500-graphite.webp"],
  ["Fill the oil canister anywhere", "liquids", "/0500-seep.webp"],
  ["In Vesper’s terrain preview, herds", "vesper", "/0494-grove.webp"],
  ["Hear steel the moment", "furnace", "/0417-furnace.webp"],
  ["Multiplayer explains", "first-flight", "/0500-join.webp"],
  ["Swift's door shows", "swift", "/0499-tear.webp"],
  ["See your oxygen reserve", "first-flight", "/0499-air.webp"],
  ["Hear Vesper's rivers", "vesper", "/0499-bank.webp"],
  ["Ferns and tall grass", "vesper", "/0499-iron.webp"],
  ["Ore quests keep", "ores", "/0499-pulse.webp"],
  ["Power the furnace lists braking", "getting-started", "/power-port-open.webp"],
  ["Getting started shows where to land Swift", "getting-started", "/0486-socket.webp"],
  ["Sign in to use your reserved", "first-flight", "/0496-name.webp"],
  ["In the terrain preview, Swift lands", "vesper", "/0494-grove.webp"],
  ["Building a shelter near Pocketbills", "pocketbill"],
  ["The quest shows how to level Swift", "getting-started", "/drawing-0491-level.webp"],
  ["In the terrain preview, Swift’s ramp", "vesper", "/0494-grove.webp"],
  ["Prompts and the Almanac now call", "power-post", "/power-port-open.webp"],
  ["Swift's ground grid", "first-flight", "/ground-grid.webp"],
  ["Power the furnace warns", "getting-started", "/power-port-open.webp"],
  ["Swift's quests guide you down", "swift", "/drawing-0493-descent.webp"],
  ["Swift's first low flight", "first-flight"],
  ["In the terrain preview only, ferns", "vesper", "/0492-woods.webp"],
  ["When Swift is upside down", "swift", "/drawing-0491-level.webp"],
  ["The quest now says to brake", "first-flight", "/drawing-0491-brake.webp"],
  ["After the hand lamp, fly copper", "getting-started", "/0484-copper.webp"],
  ["Holding E to take the helm", "swift", "/helm.webp"],
  ["The power post recipe", "power-post", "/0458-post.webp"],
  ["Power posts show", "power-post", "/power-port-open.webp"],
  ["The quest shows how to fly Swift home", "getting-started", "/start-door.webp"],
  ["Plug your shelter into Swift", "getting-started", "/0486-socket.webp"],
  ["Brace an overturned Swift", "first-flight", "/0377-hatch.webp"],
  ["Brake once", "swift", "/start-door.webp"],
  ["Quests opens from Pause", "first-flight", "/0456-quests.webp"],
  ["Tab shows the ground grid", "first-flight", "/ground-grid.webp"],
  ["You can see copper fall", "furnace", "/0484-copper.webp"],
  ["Quests guide you from crafting", "getting-started", "/0458-craft.webp"],
  ["Wall thermometers", "room", "/0479-thermometer.webp"],
  ["Move Swift's roof window", "swift", "/swift-roof.webp"],
  ["Tap Use to tend plants", "vesper-plants", "/0479-plant.webp"],
  ["Press Use to switch", "first-flight", "/hand-lamp.webp"],
  ["Split stacks", "first-flight", "/0478-locker.webp"],
  ["One click places", "getting-started", "/0416-entrance.webp"],
  ["Quests and the visor", "first-flight", "/drawing-0473-belt.webp"],
  ["The furnace and its prompt", "furnace", "/0417-furnace.webp"],
  ["Swift's arrow and distance", "places", "/0394-ground.webp"],
  ["The suit gauge", "first-flight", "/0522-helm.webp"],
  ["Each ore and liquid", "ores", "/0472-scope.webp"],
  ["Short of blocks", "home", "/drawing-0471-blocks.webp"],
  ["Hold Use at home machines", "furnace", "/0471-wheel.webp"],
  ["Cruise keeps your speed", "swift", "/drawing-0468-cruise.webp"],
  ["Soil settles as you pull", "first-flight", "/drawing-0468-recovery.webp"],
  ["Your visor groups", "first-flight", "/start-suit.webp"],
  ["Woodland haze", "vesper", "/0462-mist.webp"],
  ["Swift's first scan", "ores", "/drawing-0466-survey.webp"],
  ["Lamp and graphite", "getting-started", "/0437-quartz.webp"],
  ["Your first building gets", "getting-started", "/0416-entrance.webp"],
  ["Look up from below", "dray", "/dray-ladder.webp"],
  ["Tap Use for a door", "swift", "/0463-door.webp"],
  ["Pack recipes", "furnace", "/0458-craft.webp"],
  ["Press Tab at the helm", "ores", "/0462-graphite.webp"],
  ["Quests name the ore", "power-post", "/power-port-open.webp"],
  ["Morning mist", "vesper", "/0462-mist.webp"],
  ["Safe autopilot brakes", "first-flight", "/0460-autopilot.webp"],
  ["New Vesper flights", "vesper", "/drawing-0460-inlet.webp"],
  ["Prompts by your aim", "swift", "/0459-door.webp"],
  ["Hear landing legs break", "first-flight", "/power-port-open.webp"],
  ["Craft a furnace", "furnace", "/0458-craft.webp"],
  ["Direct3D 12 prepares", "getting-started", "/0413-menu.webp"],
  ["Hear a warning before fast airflow", "first-flight", "/0457-legs.webp"],
  ["The selected ore label", "swift", "/0457-pillar.webp"],
  ["Machine and cargo prompts", "freight", "/swift.webp"],
  ["Quest steps tick off", "first-flight", "/0456-steps.webp"],
  ["You can see crewmates sitting", "getting-started", "/home-lived-room.webp"],
  ["Guests keep their last few kilos", "first-flight", "/home-shelter.webp"],
  ["Ore names stay clear", "ores", "/0455-quartz.webp"],
  ["The selected ore arrow", "ores", "/0455-arrow.webp"],
  ["Smoother outside view", "first-flight", "/swift-fans.webp"],
  ["Swift's controls appear", "swift", "/0454-door.webp"],
  ["Oil canisters show", "liquids", "/0500-seep.webp"],
  ["Your visor follows", "getting-started", "/0453-quests.webp"],
  ["Ore shows its name", "ores", "/0452-ore.webp"],
  ["First iron marks", "getting-started", "/0451-iron.webp"],
  ["The multi-tool ring now shows only", "multi-tool", "/tool-ring.webp"],
  ["After the hand lamp, try the optional quest Oil at home", "getting-started", "/oil-tank.webp"],
  [
    "On Apple silicon Macs, a light circles while Continue loads",
    "first-flight",
    "/0413-continue.webp",
  ],
  ["The Almanac explains pit lighting", "power-post", "/power-port-open.webp"],
  ["The Builder and Almanac show", "soil-press", "/0447-press.webp"],
  ["Your work light", "soil-hose", "/0445-rim.webp"],
  ["Swift stays plugged in", "power-post", "/power-port-open.webp"],
  ["Iron bands stay visible", "soil-hose", "/0444-iron.webp"],
  ["The oil canister card", "liquids", "/tripod-oil.webp"],
  ["You no longer see through the rim of the first iron pit", "soil-hose", "/dig-pit.webp"],
  ["Completed quests", "first-flight", "/0435-quests.webp"],
  ["A light to carry", "getting-started", "/0437-copper.webp"],
  ["First steel remembers", "first-flight", "/0435-quests.webp"],
  ["Pickup messages wait", "first-flight", "/0435-quests.webp"],
  ["You no longer fall through the far wall of the first iron pit", "soil-hose", "/dig-pit.webp"],
  ["Power the furnace counts", "getting-started", "/home-lived-hearth.webp"],
  ["Ore markers and distances", "ores", "/0431-ore.webp"],
  ["First iron shows", "getting-started", "/hose-iron.webp"],
  ["The furnace quest", "getting-started", "/home-lived-hearth.webp"],
  ["Switching between parked ships", "first-flight", "/swift.webp"],
  ["New journeys skip the long pause", "getting-started", "/0413-menu.webp"],
  ["Blocked landing pads", "pad", "/home-robots-charging.webp"],
  ["The quest list now names", "getting-started", "/oil-canister.webp"],
  ["Stepping out of the Swift", "swift", "/0420-steps.webp"],
  ["Looking around in trenches", "soil-hose", "/dig-tunnel.webp"],
  ["Walk into the Swift", "swift", "/0420-steps.webp"],
  ["Hold Touchpad", "first-flight", "/0418-touchpad.webp"],
  ["Paused flight hints", "first-flight", "/0417-pause.webp"],
  ['"Joining your crew"', "first-flight", "/0500-join.webp"],
  ["Shorter hints in settings", "furnace", "/0417-furnace.webp"],
  ["Placement prompts", "home", "/tool-builder.webp"],
  ["Quests guide building", "getting-started", "/home-lived-hearth.webp"],
  ["Open Attributes", "first-flight", "/0414-attributes.webp"],
  ["Printers show what you need", "furnace", "/large-printer.webp"],
  ["See your flight beside Continue", "first-flight", "/0413-continue.webp"],
  ["First iron and First steel", "getting-started", "/hose-iron.webp"],
  ["Quests guides", "first-flight", "/0435-quests.webp"],
  ["Open Quests", "first-flight", "/0435-quests.webp"],
  ["Loading animals", "getting-started", "/0413-menu.webp"],
  ["Switch on terrain radar", "first-flight", "/terrain-radar.webp"],
  ["The furnace is electric", "furnace"],
  ["The flight guide explains aimed digging", "soil-hose", "/dig-tunnel.webp"],
  ["The main menu", "getting-started", "/0413-menu.webp"],
  ["Point at a Builder part", "home", "/0406-wheel.webp"],
  ["The Builder ring", "home", "/0406-wheel.webp"],
  ["Walk out of Swift", "swift", "/start-door.webp"],
  ["Mine loose ore", "multi-tool", "/claw-hand-dig.webp"],
  ["Maps show", "places", "/0393-globe.webp"],
  ["Map spots", "places", "/0394-ground.webp"],
  ["Marked places", "places", "/0393-globe.webp"],
  ["The Almanac hint", "first-flight", "/tool-scanner.webp"],
  ["The cabin suit card", "first-flight", "/start-suit.webp"],
  ["See furnace progress", "furnace", "/0417-furnace.webp"],
  ["On foot, the map", "places", "/0394-ground.webp"],
  ["Ground map labels", "places", "/0394-ground.webp"],
  ["On foot, Circle", "places", "/0394-ground.webp"],
  ["The map pointer", "places", "/0394-ground.webp"],
  ["Report notes", "first-flight", "/0379-report.webp"],
  ["Choose a controller button", "first-flight", "/terrain-radar.webp"],
  ["The field suit card", "first-flight", "/start-suit.webp"],
  ["Click a globe", "places", "/0393-globe.webp"],
  ["Place Foldray nests", "foldray", "/0368-family.webp"],
  ["Hear from your ship if the tripod", "tripod-drill"],
  ["See Ribbon Sedge", "vesper-plants", "/sedge-case.webp"],
  ["Watch oil climb", "turnstone", "/oil-canister.webp"],
  ["Follow WELL", "wells"],
  ["Follow the printer", "furnace", "/0346-print.webp"],
  ["Place a robot charger", "charger"],
];

// Prefer new things to do, across different subjects. Keep the full log below.
const days = Map.groupBy(
  builds.filter((b) => b.changes.length),
  (b) => b.date,
);
export const updates = Array.from(days, ([date, group]) => {
  const notes = group
    .flatMap(({ number, changes }) =>
      changes.map(({ text, ids }) => {
        const choice = illustrations.find(([start]) => text.startsWith(start));
        const id = choice?.[1] ?? ids[0];
        const entry = entries[id];
        const picture = illustration(id, choice?.[2]) ?? entry?.hero;
        const action =
          /^(After the hand lamp, fly copper|Click|Place|Fly|Build|Craft|Grow|Plant|Meet|Watch|Explore|Warp|Make|Ride|Drive|Use|Take|Feed|Land|Dig|See|Hear|Call|Print|Climb|Scan|Start|Carry|Follow|Open)\b/.test(
            text,
          );
        return { number, text, id, picture, score: Number(action) * 2 + Number(!!picture) };
      }),
    )
    .sort((a, b) => b.score - a.score);
  const seen = new Set<string>();
  const picks = notes
    .filter(({ id, text }) => {
      const subject = id ?? text;
      if (seen.has(subject)) return false;
      seen.add(subject);
      return true;
    })
    .slice(0, 6);
  if (picks.length === 1 && notes.length > 1) picks.push(notes[1]);
  return {
    date,
    title: date
      ? new Date(date).toLocaleDateString("en-GB", {
          day: "numeric",
          month: "long",
          year: "numeric",
          timeZone: "UTC",
        })
      : "Date unavailable",
    picks,
  };
}).slice(0, 3);
