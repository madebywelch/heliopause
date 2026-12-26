# Two-player flight and freight check

On macOS with Python 3.9+ and the Unity version in `ProjectSettings/ProjectVersion.txt`, run

```sh
python3 Tools/Tests/Crew/run.py
```

Set `UNITY_EDITOR` to the Unity executable if it is installed outside Unity Hub. Set `CREW_REVERSE=1` to have the guest captain the freight run and the host work the shipment.

The runner builds a disposable, muted copy with its own app identifier, save folders, two pilot identities, a fixed terrain seed and a temporary loopback port. The Sounder host and Kestrel guest exchange game data through the production transport. Empty marker files only synchronize assertions.

The check covers independent ships, invitations, rejection, boarding, hatch control, walking, shared flight, landing and reconnecting. The crew then books trade freight on the generated terrain. The helper collects and secures a case, removes it and disconnects while carrying it. With `CREW_REVERSE=1` the host returns to their own ship instead. The guest captain completes the handoff to verify that the helper still earns credit for earlier work. The check requires the case to return to its rack, the helper to board again and both players to see the same shipment.

The fixture positions the helper at the actual rack and terminal. It skips the interplanetary cruise by parking at the receiver's surveyed landing. Duplicate collection and delivery requests must leave one payment to the captain and one share of net proceeds to the handler. A repeated receipt must be rejected. The runner finally kills its own host process and requires the guest to reach the title and start a solo session.

The first line gives the directory containing `build.log`, `host.log` and `guest.log`. Check `CREW FAIL` and the last passing stage on each player. The runner removes its temporary project and app on exit.
