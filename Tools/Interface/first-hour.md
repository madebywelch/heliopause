# One answer at the point of action

At the first unknown mark a pilot already digging can be taught to equip Dig. Eight seconds later the same mark can tell them to dig down. The pin only establishes proximity. Keep the mark on the map, show the Dig binding once if needed, then let the first sample answer with its name and destination.

## Rules for the interface

1. **Danger owns top centre.** Show the live cause and consequence while present, even over a wheel or an open pack. Most urgent first. Warn once per onset, update remaining air in place and clear on recovery. A changed risk can interrupt. Leave captions available. Stop repeating the same countdown.
2. **The answer belongs above the belt**, or in the active window beside the control. One result per action, including refusals. Replace the aimed action there for 3 visible seconds, then restore it only if still valid. Keep an unresolved obstacle on the preview instead. Combine repeated pickups into one count. Danger takes priority over a conflicting answer.
3. **Advice belongs in the tool, map or machine that can act on it.** One short sentence under the current choice while relevant. For a first encounter without a window, borrow the free action row for up to 6 visible seconds once. Yield to aim, answers and danger. Honour Hints. Cancel on success or departure. Never replay a stale queue.

Use sentence case and the name on the belt. State a fact, then one available action using the current binding. “Steel needs graphite.” Skip unexplained SITE, pronouns without a subject and “next” based only on a fixed list. Times are design choices for this pass.

## One delivery path

Route Expedition.Notify, Deny, CrewNotice, Cutter.Said, Tell, JourneyStart.Begin, JourneyNext.Ponder and Hunger through the same selection as Instruments.DrawHud, Dangers, DrawPad and the Avionics cue. Keep refusal sound independent. Give each candidate a cause, subject, priority and current validity. Let the visible surface acknowledge time and spend the existing clue bit. Have HomeField.Next, DrawNeeds, Fire and the build preview read the same targeted site, running batch and available power. Keep binding conversion in Hands.Say. No new save fields needed for this proposal.

## Reading the audit

Snapshot d3c0cbf4d, solo new journey, Swift, first Vesper valley including optional local flight, gathering, crafting and mishaps. Static candidates, not measured encounters. Excludes crew, other fleets, orbital trips, later specialist equipment and fixed labels. Shared expressions may contain alternatives for other hulls. Dynamic values and control tokens are shown before substitution. Ranges group alternatives, including branches of the same notice. Run `python3 Tools/Interface/notices.py` for this review or append `--all` for excluded calls and prompt assignments too. 277 matching lines include definitions and two matches on CrewGame line 36.

| Current place | Duration and competition today |
|---|---|
| Top plus seconds | Centre y 30. One slot in game time. A new call overwrites it. Solar heat, patch, leak and outage win in Dangers. Message beats low cabin oxygen. Map, book, pack, scope, exterior and hidden HUD can hide it. At helm only Greeted passes. Avionics can echo up to 35 characters after higher priority cues. |
| Top8 | Same slot. Ponder checks every half second when eligible. Last eligible offer wins and is saved before drawing. Held remembers discoveries. Top7 discovery also silences cutter feedback. |
| Danger, Look, Pad, PadLost | Danger while true at y 30 can paint over Look there during its 9 s window. Captions y 112. Pad y 72 for 7 real seconds, or while unplugged. Independent of the top slot. |
| Aim, Stuck | While focused, centre 128 above bottom on foot. Target beats Prompt. Scanner aim and wheels suppress both. Two lines use 130 and 110. Helm targets sit by the dot, Stuck at bottom minus 128 while embedded. Strips have no automatic wrapping. |
| Hold, Caption, Loss | Hold appears 48 below centre while charging. Caption at y 112 while terrain warning sounds. Loss replaces HUD at centre until restart or menu. |
| Life, Belt, Hand, Helm | Life lower left or upper left seated. Belt bottom centre. Hand and Helm on physical displays. While active or in view, readouts replace the preceding state. |
| Ring, Wheel, Card | Tool or parts wheel takes centre and replaces belt, card and aim until release. Wheel advice above, controls below. Card 740 wide above belt while placing, moves up 39 for Prompt but not Target. |
| Pack, Tray, Printer, Map | Open window replaces ordinary visor. Pack footer, furnace tray status, printer list left and needs right, map guide below list. Change with selection or close. Pack clock continues. |
| Panel, Answer | Panel on wall within 14 m, one page replaces another. Answer variants inherit caller location and time, including preview and timed refusal. |

Repairs routed under the players charter to hp-9hqx5, hp-snbvl, hp-g7dec and hp-v45hw. Builder text also noted on hp-tpm4x.
