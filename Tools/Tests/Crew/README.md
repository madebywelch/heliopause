# Two-player flight and freight check

On macOS with Python 3.9+ and the Unity version in `ProjectSettings/ProjectVersion.txt`, run

```sh
python3 Tools/Tests/Crew/run.py
```

Set `UNITY_EDITOR` to the Unity executable if it is installed outside Unity Hub. Set `CREW_REVERSE=1` to have the guest captain a premium freight run and the host work the shipment. Set `CREW_MATCHED=1` to give both players a Sounder.

The runner builds a disposable, muted, graphics-disabled copy with its own app identifier, save folders, two pilot identities, a fixed terrain seed and a temporary loopback port. The Sounder host and guest (Kestrel by default) exchange game data through the production transport. Empty marker files only synchronize assertions.

The host starts a rain front. The guest sees the same storm and cannot override it. Changing one pilot’s time acceleration must leave the shared weather and ecological clocks in sync.

Both pilots check hull damage history and contact geometry. The host makes a crater and the guest cuts a directional skid. Both check the changed surface underfoot. They share a moving herd, cut timber, browsed plants and freight clearings. A reconnect must recover world changes and the guest's inventory. The fixture also checks marine records, ship contacts, ice, malformed packets and transport timeouts.

The guest operates a galley drawer while aboard. Sending the same request twice must open the drawer once. Both pilots verify the latch, the handheld detector and the distinction between their own and the other ship's equipment.

The guest boards the host's Sounder, operates the galley tap and opens and closes the wet room. Both players must see the same water use. The guest's parked ship keeps its own supply. The fixture also rejects malformed tank, air and door snapshots.

The guest opens engineering and the cargo bulkhead, then closes the bulkhead from inside the hold and steps onto the ramp while it extends. Only the hold vents. The guest uses suit oxygen while the helm and wet room stay pressurized. The captain can switch the loading light off and on while the ramp is occupied. The captain cannot close the ramp or take off while someone stands on it. The fixture then places the guest beside the exterior control to seal and reopen the stern.

The guest opens the side hatch by looking at it and pressing E. The captain cannot seal the ship with someone in the doorway. Both players fly with the side hatch and stern open. The captain seals and locks the ship in flight. Touchdown must preserve that lock until the captain releases it. The guest then operates the hatch again, returns to their own ship and reconnects.

On Sounder, compare the parked trike, service hose, tank readings and dashboard on both clients. Boarding disconnects a live service line. Before connecting, each client checks the fuel cell ledger, its packets and the host's decisions when two guests ask for one cell, swap one in a stranded trike or disconnect while carrying. The transport checks also exercise service range and reject invalid scan readings.

The crew then books trade or premium freight on the generated terrain. The helper collects and secures a case, removes it and disconnects while carrying it. With `CREW_REVERSE=1` the host returns to their own ship instead. The guest captain completes the handoff to verify that the helper still earns credit for earlier work. The check requires the case to return to its rack, the helper to board again and both players to see the same shipment.

The fixture positions the helper at the actual rack and terminal. It skips the delivery cruise by parking at the receiver's surveyed landing. Duplicate collection and delivery requests must leave one payment to the captain and one share of net proceeds to the handler. A repeated receipt must be rejected.

After delivery, the helper vents the cabin. The fixture sets up an unobstructed departure orbit. J must refuse warp until the captain seals the cabin. The captain then presses J to warp and presses J again to drop out in deep space. Both players must see the same primary and altitude and be able to target that primary. The captain starts a new return warp. The runner kills its own host process during the crossing and requires the guest to reach the title and start a solo session.

The first line gives the directory containing `build.log`, `host.log` and `guest.log`. Check `CREW FAIL` and the last passing stage on each player. The runner removes its temporary project and app on exit.
