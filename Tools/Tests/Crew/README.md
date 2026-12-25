# Two-player flight check

Run on a Mac with Python 3.9+ and the Unity version in `ProjectSettings/ProjectVersion.txt`. Set `UNITY_EDITOR` to the Unity executable if it is installed outside Unity Hub.

```sh
python3 Tools/Tests/Crew/run.py
```

The runner builds a disposable copy with its own app identifier, two pilot identities and a temporary loopback port. It leaves the open editor and game preferences alone. The copy starts with zero master volume and verifies the mute before each connection. Both players use the game's real transport on one Mac. Empty marker files synchronize the assertions. No ship or pilot data passes through those files.

The check covers separate ships, both invitation directions, rejection, boarding, hatch control, walking, shared flight and landing. The guest leaves, reconnects and boards again. The runner then kills its own host process and requires the guest to reach the title and start a solo session.

The first line gives the directory containing `build.log`, `host.log` and `guest.log`. Look for `CREW FAIL` and the last passing stage on either player. A successful run exits zero and prints `PASS Crew flight, rejoin and host loss`. The runner removes its temporary project and player build.
