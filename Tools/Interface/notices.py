"""Static inventory for hp-5k6im. Python 3, no Unity or packages needed.

Default prints the solo review. --all includes excluded paths and forwarding
calls. Source ranges and decisions refer to d3c0cbf4d. Review them after edits.
"""
import argparse
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2] / 'Assets/Heliopause/Runtime'
CALL = re.compile(r'\b(Notify|Deny|CrewNotice)\s*\(')
METHOD = re.compile(r'^        (?:(?:public|internal|private|static|override|async|sealed) )*[\w.<>?\[\]]+ (\w+)\(')
# Strings can include inline expressions. Only split arguments at outer depth.
def arguments(source):
    depth, quoted, start = 0, False, 0
    for i, ch in enumerate(source):
        if ch == '"' and source[i-1] != '\\':
            quoted = not quoted
        if quoted:
            continue
        if ch == ')' and depth == 0:
            yield source[start:i].strip()
            return
        if ch == ',' and depth == 0:
            yield source[start:i].strip()
            start = i+1
        elif ch in '([{':
            depth += 1
        elif ch in ')]}':
            depth -= 1
    raise ValueError(source[:80])


def scope(file, number, line):
    if 'void Notify(' in line or 'void Deny(' in line or (file, number) in {
            ('Expedition',403), ('CrewGame',36), ('JourneyNext',199)} or 'KeeperVisit.Notify(' in line:
        return 'forwarder or definition'
    if file.startswith('Crew') or 'if(Guest' in line or (file, number) in {
            ('HomeBuild',119), ('Expedition',1134), ('GroundTripod',228), ('OpenDoor',173), ('OpenDoor',186), ('OpenDoor',197), ('Expedition',821),
            ('Dressing',237), ('OreBox',357), ('Expedition',1409)}:
        return 'crew'
    if file.startswith(('Keeper','Trike','Crane','Robot','Vehicle','Freight','PadSurvey')) or file in {
            'Garage','CargoTrike','LoadSlings','ShipDelivery','HomePad','LashStraps','WayIn',
            'GroundTripod','GroundPump','LeftBehind','FlightRecord','RollerBlind'}:
        return 'other equipment, fleet or return'
    if file == 'Expedition' and (number in {396,807,1008,1012,1036,1092,1097,1148,1265,1270,1278,
            1397,1404,1414,1450,1453,1548,1593} or 1080<=number<=1087 or 1466<=number<=1470 or
            1520<=number<=1540 or 1866<=number<=1868):
        return 'stern, other hull, transfer or space'
    if file == 'HomeBoard' and (619<=number<=653 or number==737) or file=='HomeField' and number==580:
        return 'later construction'
    if (file,number) in {('HomeBoard',809), ('HomeBoard',881), ('FuelCells',220), ('FuelCells',517),
            ('FuelCells',519), ('ShipCargo',814), ('ShipCargo',821), ('WreckExit',82),
            ('WreckExit',105), ('Expedition',1113), ('Expedition',1125), ('OpenHold',253)}:
        return 'other equipment'
    if file=='OpenDoor' and number in {79,188,198,202,210,224}:
        return 'space or remote flight'
    return ''


# Exceptions to the ordinary, immediate answer to a pilot input.
REVIEWS = {
    'Expedition:306': 'GroundHand and GroundTool below. Discovery mutes even refusals for 7 s.',
    'HomeField:555': 'Keep capacity on build card. Cut unsolicited relocation.',
    'HomeField:560': 'Keep capacity on build card. Cut unsolicited relocation.',
    'HomeFrames:264': 'Keep missing materials on waiting frame. Avoid repeating card.',
    'HomeFrames:162': 'Late. Show nonrecoverable cloth before taking back.',
    'Expedition:998': 'Keep climb if reachable. Long stacked prompts can clip.',
    'Expedition:999': 'Prefer one climb action for current contact.',
    'Expedition:818': 'Keep name by helm pointer only.',
    'Expedition:835': 'Keep switch state. Suppresses other aimed actions.',
    'OpenDoor:130': 'Keep brace while needed. Merge with pressure.',
    'OpenDoor:146': 'Keep cancellation while available. Can outlive venting.',
    'HomeBoard:746': 'Use fitting variants above. Keep action before status.',
    'RoofWindow:251': 'When shut, repeats Prompt at top. Keep at window only.',
    'JourneyStart:77': 'Keep iron landmark. Move map controls into map. Hints off ignored.',
    'JourneyNext:65': 'Wrong after recovery. Recheck busy, distance and heat before showing. hp-v45hw',
    'HomeBoard:729': 'Cut. Looking at an outside door alone says nothing about actual heat loss.',
    'HomeBoard:203': 'Keep actual fault and deadline. Merge repeated heater panel text.',
    'HomeBuild:356': 'Duplicate when Describe already shows Explain(Why). Keep it on card.',
    'HomeFrames:284': 'Keep closure once. Distinguish sealed from breathable.',
    'HomeFrames:298': 'Keep exact open count on frame card while editing.',
    'HomeField:537': 'Keep conversion and quantity in storage. Loss can expire behind pack.',
    'HomeYard:213': 'Move yield to press. Returning home need not interrupt current action.',
    'Crafting:99': 'Keep ore name. Cut printer itinerary. Learned recipe does not mean affordable.',
    'Crafting:394': 'Keep away from printer only. At machine prompt already offers Take.',
    'Crafting:284': 'Keep space cost for suits only.',
    'Inventory:893': 'Vague. Show actual failing transfer or space on pack.',
    'PlaceMap:304': 'Keep mark result. Remove Name it unless editing.',
    'OreBox:242': 'Keep destination. Merge grade with GroundTool.Receipt.',
    'ShipMass:198': 'Keep actual lift consequence. Replaces 95% tip above 102%.',
    'Expedition:708': 'HatchHint can duplicate aimed hatch. Keep motion result only.',
    'Expedition:1298': 'Same HatchHint as aimed hatch. Show there once.',
    'Expedition:1359': 'Keep deceleration fact. Offer cruise at helm only. Use sentence case.',
    'Expedition:1431': 'Merge with drive lock warning. Show correct repair for this fault.',
    'Expedition:1436': 'Merge with isolator cue. Name the switch at the helm.',
    'Expedition:1491': 'Keep cruise speed. Cut unsolicited leave prompt.',
    'Expedition:1800': 'Cut once altitude and lift make clearance apparent.',
    'Expedition:2051': 'Danger. Clear on recovery. Check ventilation before promising refill.',
    'Expedition:2052': 'Danger. Keep live time in gauge. Avoid second countdown.',
    'FlightControls:101': 'Useful on first idle boost only. Drop on thrust.',
    'Burden:44': 'Keep changed pace once. Pack already shows it while open.',
    'Elements:58': 'Live danger. Keep cause until safe.',
    'OpenDoor:329': 'Merge with low air and open hatch. May outlast closure.',
    'DoorHabits:108': 'Combine with live air loss. No second door lesson.',
    'WreckExit:128': 'Use Dig for grip owners. DigHint names a separate hose.',
}


TRIGGERS = {
    'Burden:44': 'Walking pace falls to half, resets above 75%',
    'Crafting:99': 'New loose item teaches first use or recipes',
    'Crafting:289': 'Home printer item transferred',
    'Crafting:374': 'Ship printer item transferred',
    'DoorHabits:108': 'Door open under 60 kPa, once until closed',
    'Dressing:133': 'Opening into unsafe conditions',
    'Dressing:171': 'Recovery after collapse',
    'Expedition:92': 'Gear down and load reaches caution',
    'Expedition:101': 'Descending below 40 m with gear up',
    'Expedition:708': 'Ramp control pressed',
    'Expedition:860': 'Frame braced at hatch',
    'Expedition:870': 'Plate repair succeeds',
    'Expedition:1298': 'Trying hatch when steps cannot open',
    'Expedition:1599': 'Lift rejected for mass',
    'Expedition:1800': 'Leaving ground',
    'Expedition:2041': 'Reserve opens',
    'Expedition:2052': 'Suit air crosses warning threshold',
    'FoamYard:201': 'Foam colour changed',
    'FoamYard:209': 'First spray with empty can',
    'HomeBoard:203': 'New heater fault, one per quarter second poll',
    'HomeBoard:729': 'First aim at external home door, even shut',
    'HomeField:555': 'Fittings reach 7/8 capacity',
    'HomeField:560': 'Building parts reach 7/8 capacity',
    'HomeFrames:264': 'Insufficient materials to finish frames',
    'Inventory:893': 'Thread transfer failed in pack',
    'JourneyNext:65': 'Busy unplugged furnace within 60 m under 3 kW for over 2 s, deferred behind pack or message',
    'JourneyStart:77': 'First cabin on new journey',
    'OpenDoor:92': 'First risky opening at speed',
    'OpenDoor:130': 'Open again during venting',
    'OpenDoor:146': 'Normal vent starts',
    'OpenDoor:241': 'Venting cancelled',
    'OpenHold:32': 'Open door approaching speed limit',
    'OreBox:177': 'No room for sample',
    'ShipMass:198': 'Over 102% rated load, resets below 90%',
}


def calls():
    for path in sorted(ROOT.rglob('*.cs')):
        file = path.stem
        lines = path.read_text().splitlines()
        method = ''
        if not any(CALL.search(line) for line in lines) and file not in PROMPTS:
            continue
        for n, line in enumerate(lines, 1):
            if match := METHOD.match(line):
                method = match[1]
            if line.lstrip().startswith('//'):
                continue
            key = f'{file}:{n}'
            skip = scope(file,n,line)
            for m in CALL.finditer(line):
                name = m[1]
                args = list(arguments(line[m.end():]+'\n'+'\n'.join(lines[n:n+30])))
                seconds = args[1].rstrip('f') if len(args)>1 else '4' if name=='CrewNotice' else '3'
                condition = line[:m.start()].strip().rstrip('.')
                if not condition or condition in {'game','user','user?'}:
                    prev = lines[n-2].strip()
                    if prev == '{':
                        prev = lines[n-3].strip()
                    condition = prev if prev.startswith(('if','else')) else ''
                condition = re.sub(r'\s*\{?\s*\b(?:game|user)\??$', '', condition)
                why = REVIEWS.get(key, 'Keep save failure visible until read.' if file=='Journey' else
                    'Keep in open transfer view. Top can expire unseen.' if file in {'Crates','Crafting'} else
                    'Keep live risk or recovery.' if file in {'OpenHold','OpenDoor'} else
                    'Keep immediate result or obstruction.')
                yield key, TRIGGERS.get(key, method+' '+condition), name+' '+args[0], 'Top '+seconds+' s', why, skip
            if m := re.search(r'\b(?:TreePrompt|Prompt|Target)\s*(?:=>|\+?=(?!=))',line):
                if file not in PROMPTS:
                    continue
                value = (line[m.end():]+'\n'+'\n'.join(lines[n:n+12])).split(';')[0]
                if value.strip() in {'""','null'}:
                    continue
                yield key, method+' '+line[:m.start()], value, 'Aim', REVIEWS.get(key,
                    'Keep action at focus. Trim appended shortcuts before action.'), skip


PROMPTS = set('CargoDoor CargoTrike Crafting CraneFreight CraneGreenhouse Dressing Engineering EngineeringDoor Expedition FaunaDung FaunaShells FloraPasture FoamFiller FreightSatellite FuelCells Garage GroundHand GroundPump HomeBoard KeeperCase KeeperTray LeftBehind LoadSlings OreBox RollerBlind RoofWindow ShipCargo TrikeFilling TrikeFlood VehicleBed WreckExit'.split())

# Additional producers and the branches behind dynamic call arguments.
# Each range groups variants with a common trigger, location and decision.
SURFACES = """
JourneyNext 180 180 Top8 Outside with ore, kit and no home | Keep at crate only. A remembered find can trigger long after unloading.
JourneyNext 181 181 Top8 Any idle iron furnace without graphite | Duplicate. HomeFire already names the missing ingredient. Keep at that furnace.
JourneyNext 182 182 Top8 Ever held material | Cut. Can fire with empty pack and no antecedent for it.
JourneyNext 183 183 Top8 Plugged furnace, stock under 60 kg | Cut. Plugged need not mean powered. Ship plus pack count omits local stock. SITE is unexplained.
JourneyNext 185 185 Top8 Within 9 m of Unknown ore | Pin alone cannot prove depth or remaining ore. Join Dig, avoid claiming buried.
JourneyNext 189 189 Top8 Grip on belt near shelter without furnace | Skip if building. Replace with Builder binding under hp-tpm4x.
JourneyNext 191 191 Top8 No remembered ore, facing ore or near mark | Skip active Dig. Combine with pin fact. hp-9hqx5
JourneyNext 193 193 Top8 Idle in cut over 2 m deep for over 5 s | Keep ramp escape once if still stuck. Clear on climbing.
JourneyNext 194 194 Top8 At least 95% rated load | Move to cargo. Suppress once Weigh reports actual overload.
JourneyNext 25 25 Wheel No standing home | Check crate ownership. Omit first. Floor fact suffices.
JourneyNext 31 32 Wheel First standing owned site lacks furnace or post | Wrong site possible. Use target home, real heat and actual shortfall. Drop next when already selected.
JourneyNext 238 238 Card Draft beyond cable, landed | Keep distance before placing. Optional power, no veto.
JourneyNext 295 323 Printer Unaffordable recipe | Keep real deficit and tray. Red rock reminder duplicates arrival.
JourneyNext 339 342 Printer Short oil | Keep missing grams. Put refill choices on canister.
JourneyNext 369 372 Printer Match named mark or unknown fallback | Keep Follow with distance. Unknown is a lead only.
JourneyNext 407 415 Printer Default or bars in tray | Keep tray pickup. Drop ship return for home printer.
JourneyNext 425 435 Printer Missing oven or power | Crate, tool, post and loading compete. Give one applicable action. Makers count cannot prove current output.
MakerDisplay 20 28 Tray Furnace open | Keep power or blockage and remaining time. Replace All of it with Batch time if appropriate.
MakerDisplay 95 95 Printer First known unowned item from helpful list | Cut Next. Order ignores chosen goal and affordability.
MakerDisplay 101 107 Printer Empty list | Wrong tool for starter Grip. Show Dig once. Remove duplicate dig directions.
MakerDisplay 114 117 Printer Costs and exit | Keep material sources and live world reminder in footer.
MakerDisplay 202 217 Printer Pending job | Keep missing cost, power or countdown on job.
Crafting 112 112 Top7 New ore, first matching recipe | Keep material link. Cut repeated printer routing.
Crafting 259 262 Aim Large printer in reach | Keep progress or take. Replace ready toast here.
Crafting 437 439 Aim Ship printer in reach | Keep progress or take. Replace ready toast here.
Inventory 702 707 Belt Tool held | Keep mode visible. Suppress matching equip lesson.
Inventory 823 823 Pack Quick access | Match active device. Omit number lesson on pad.
Inventory 847 847 Pack Combine marked tools | Recheck four after Builder split.
Inventory 853 860 Pack Hover or drag | Keep current operation and exit. Drop second drag lesson while moving.
Inventory 885 890 Pack Coating and thread | Keep costs on selected recipe.
Inventory 932 932 Pack Restricted storage | Keep destination on blocked move.
PlaceMap 980 981 Map Ore guide controls | Keep scan binding here.
PlaceMap 1008 1043 Map Find ore open | Keep sample and tracking. Use Scan and Dig for Grip. STEER and NEXT need matching helm labels.
OreDisplay 97 109 Helm Ore scan state | Keep range and pulse availability.
OreDisplay 132 150 Helm Selected fix | Keep bearing or obstruction. Explain mineral vein as ore.
Instruments 372 374 Look First helm until looked | Remove scan lesson repeated on map. Keep look action while idle.
Instruments 409 417 Danger Solar, damage, outage, message, cabin in order | Move low oxygen before ordinary answers. Suppress duplicate hatch repair controls.
SessionDisplay 244 262 Life Suit or low cabin, good outside for 7 s | Keep source and recovery. Avoid second refill line.
HandsDisplay 200 202 Pad Context changes, first 14 greetings | Repeat risk on seat changes. Once per unfamiliar context with hints enabled.
HandsDisplay 214 214 PadLost Pad unplugged | Keep fallback while disconnected.
HandsTools 284 297 Ring Mode selection | Keep release and cancel. Centre repeats highlighted mode.
HomeWheel 185 201 Wheel Hover part | Keep part cost. Replace blocks with matching stock unit.
HomeWheel 239 239 Wheel Select page and release | Keep current input. Avoid matching Q line on other surfaces.
HomeFrames 562 584 Card Placement preview | Keep specific obstacle or shortfall. No second refusal above.
HomeFrames 626 638 Card Frame or joined home | Keep unfinished count and cost. Defer alternate home shortcut.
HomeFrames 650 667 Card Placement controls | Keep primary action and cancel. Move rare edits behind explicit help.
HeldTools 838 848 Hand Build tool | Keep fit indicator. Stock repeats card.
HandheldScanner 41 47 Hand Failed or moving scan | Keep reason and limit. Reticle already indicates state.
HomeBoard 196 202 Top4 Heater fault | Keep local diagnosis. Escalate only live risk.
HomeBoard 245 261 Panel Thermostat | Keep blocked outlet or deadline on unit.
HomeBoard 405 415 Panel Sources | Keep absent generation and actual contribution.
HomeBoard 438 449 Panel Without ship | Keep forecast explicitly conditional. Distinguish workshop idle from current outage.
HomeBoard 456 474 Panel Ship | Keep direction and repair cost. Omit unused isotope fuel.
HomeBoard 476 498 Panel Room state | Keep actual air change. Avoid generic door lesson.
HomePower 358 364 Panel Power trend | Keep estimate and direction. Replace Closed air holds with sealed room retains air.
HomeBoard 701 710 Aim Fitting under pointer | Keep enabled switch and blockage. Trim secondary help.
HomeBoard 714 725 Aim Locker, furnace, printer, panel or door | Keep action first. F on doors shows current state as the opposite action.
HomeBoard 788 800 Aim Post socket or lever | Keep distinct action and current direction.
HomeYard 946 954 Aim Carrying lead | Keep length and bearing until socket takes over.
HomeFire 59 66 Aim Furnace aimed | Keep specific missing ingredient here. Supersedes Graphite.
HomeBoard 769 778 Aim Air, battery or press | Keep actual supply, cause and stock at unit.
HomeSources 124 127 Aim Generator status | Keep cause and wind at source. Avoid repeating in visor.
HomeLedger 1776 1781 Answer Home supply, cable or frame refusal | Keep local correction once. Avoid first when an action suffices.
HomeLedger 1784 1784 Answer Cable reach or settling | Keep actual distance if known.
MakerDisplay 49 59 Tray Idle oven | Keep ingredient or loading direction here. Cut ambient Graphite tip.
OpenDoor 100 105 Aim Opening cost | Keep consequence before repeat press.
OpenDoor 114 117 Aim Vent in progress | Keep pressure until open. Avoid second vent toast.
JourneyStore 169 169 Top4 Write failure | Keep failure persistent in save view.
HomeLedger 1753 1765 Answer Placement or transfer refusal by reason | Keep local specific reasons. Avoid double on preview.
FuelCells 381 385 Answer Fuel cell refusal | Keep solo reach and hands reasons.
BoardingSteps 44 50 Aim Ramp unavailable or moving | Keep this reason here. No repeated toast.
DoorHabits 25 25 Aim Door behaviour | Wrong as action. F toggles to the opposite. Reverse both door labels.
Expedition 81 82 Top3 Gear strain or approach | Keep live risk. Merge with gear indicator.
GroundHand 194 194 Top3 Seep missed | Keep aim correction.
GroundHand 283 283 Top3 Dig or pour misses | Keep obstruction or distance at tool.
GroundHand 508 508 Top3 Empty pour | Keep empty state beside tool.
GroundTool 122 126 Top3 Pour veto | Keep clearance correction.
GroundTool 193 194 Top3 Yield or full canister | Keep loss before grade. Discovery currently mutes both.
ShipCargo 443 443 Top3 Cargo fell | Keep named loss.
WreckExit 54 61 Stuck Embedded at helm | Keep recovery step and progress. Remove parallel buried cue at helm.
Avionics 1234 1247 Helm Frame, isolator or impact | Keep risk and one available response. Captions may repeat.
TerrainWarning 18 18 Caption Predicted impact, escalates with urgency | Keep caption synced with spoken cue.
HelmPointer 322 326 Map Inspect route while landed | Keep climb height only after route choice.
Avionics 1255 1264 Helm Insufficient lift or urgent braking | Keep action ahead of notices.
Avionics 1272 1276 Helm Gear strain | Keep live load. Avoid second gear lesson.
Avionics 1297 1303 Helm Steep descent or levelling | Keep drop and brake before ordinary answers.
Avionics 1306 1320 Helm Stopping, upset, limit or cruise | Prioritise recovery over cruise. Avoid second boost lesson.
Avionics 1333 1337 Helm Aground, afloat or taking off | Keep one available lift control.
Avionics 1340 1351 Helm Approach or ordinary flight | Keep landing risk. Trim idle shortcut list.
HandsDisplay 244 246 Hold Controller hold | Keep progress only while held.
Instruments 312 315 Loss Hull lost | Keep reason and restart after loss.
Instruments 328 328 Caption Captions enabled and warning text present | Keep accessible caption. Merge matching visual warning.
Avionics 1280 1295 Helm Leak, ventilation, short message or engine | Long responses silently lost. Use one answer path.
"""


def extra():
    for row in SURFACES.strip().splitlines():
        file, start, end, lane, rest = row.split(maxsplit=4)
        trigger, review = rest.split(' | ')
        lines = (ROOT / (file+'.cs')).read_text().splitlines()[int(start)-1:int(end)]
        words = re.findall(r'"((?:[^"{}\n]|\{(?:[^{}]|\{[^{}]*\})*\})*)"', '\n'.join(line.split('//')[0] for line in lines))
        value = ' / '.join(dict.fromkeys(x.strip() for x in words if x.strip()))
        if not value:
            value = lines[0].strip()
        yield f'{file}:{start}-{end}', trigger, value, lane, review, ''


def table(rows):
    print('| Runtime | When | Words or source expression | Where and how long | Decision |')
    print('|---|---|---|---|---|')
    for key, trigger, value, lane, review, skip in rows:
        if skip.startswith('forwarder'):
            lane = 'Indirect'
        cells = [key, trigger, value, lane, 'Outside scope. '+skip if skip else review]
        print('| '+' | '.join(' '.join(s.split()).replace('|','&#124;').replace('\x60','&#96;') for s in cells)+' |')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--all', action='store_true')
    args = parser.parse_args()
    print(Path(__file__).with_name('first-hour.md').read_text())
    print('## Advice, displays and expanded wording\n')
    table(extra())
    print('\n## Notices and prompt assignments\n')
    table(r for r in calls() if args.all or not r[-1])
