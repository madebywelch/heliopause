# Ore across crew breaks

Run `python3 -B Tools/Tests/OreBreaks/run.py` in the game checkout after
hp-b0hnd and the crew recovery changes land. It uses the SDK, release libraries
and compiler of Tools/Tests/Logic. Add `--trial` to reproduce the January trial
from local Git objects before integration. That option builds dc85ad616 with
1a3bba930 in Temp, taking the schema 37 files and the ground refusal change
6e8894dfc and the original driver 94ed31849. It ignores later edits. The separate warning
change 44fd76fd2 conflicts in OreFlight.Settle, which this check cannot run.

The default is 10,000 independent histories starting at 88790000. To replay one
use `python3 -B Tools/Tests/OreBreaks/run.py --trial 88790000 1`.
Each run stops at its first imbalance. Failures go to stderr with their seed
and ordered steps. Exit 1 means an imbalance, 2 an exception in a history.
The deliberate extra lump before the series must be caught. The trial has
known failures tracked in hp-gbxaw, hp-puitr and hp-jsz1c.

Each Swift pilot cuts one-lump blocks of a different mineral. After every
step count the pack, pending ore, box, ship and that pilot's furnace tray,
plus successful withdrawals. Compare against cuts decided on the host.
A retained gear message and a saved record are recovery sources, never
additional inventory.

* LostCut breaks after the decision, before delivery. LostReply breaks
  after the furnace accepts the ore, before the guest empties the box.
  Save the numbered box before depositing its mirror. On rejoin, restore
  the reservation and deliver the saved receipt through CrewHomes.Receive.
* Report supplies a Gear snapshot. Save commits a guest checkpoint. Ack
  delivers its number separately. Line rejoins from a fresh checkpoint,
  Crash from the last committed one. Bye lands the flight, reports and
  rejoins through a Final record.
* Stow in the current checkout exercises hp-jsz1c. Reject the checkpoint,
  check that both ship slots and waiting ore roll back, then retry with a
  guest save in the same step. This keeps the random sequence unchanged.
  The pinned trial still stows without a checkpoint.
* Host restarts immediately after a host checkpoint. Both guests lose
  their gear reports. The host book round-trips through Capture and Restore,
  with furnace stock retained. No rollback of committed world history.

This exercises managed record boundaries. Reflection reaches the packet
writers and sets up managed fields on an Expedition without a scene.
The test supplies successful block yields, landing destinations, save fields
and message delivery. It calls the game's award, offer, receipt, gear resume,
return, manifest, store and unload code. It cannot run terrain contact,
OreFlight animation or Settle, reach and location checks, the Unity frame
loop, ship construction (native Quaternion), JsonUtility or the full scene restore. No sockets, disk writes to
Journey files, server journal replay, partial cuts, or furnace recipes run.
