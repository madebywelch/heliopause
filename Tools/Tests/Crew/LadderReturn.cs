using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static readonly string LadderPhase=Environment.GetEnvironmentVariable("CREW_LADDER_KEEP");
        static bool LadderRestart=>LadderPhase is "save" or "resume";

        static readonly string LoadKind=Environment.GetEnvironmentVariable("CREW_LOAD")??"kit";

        bool LadderLoad()=>crew.Get<CrewGear>().For(guest).OnBack && Loads(LoadKind)==1 &&
            Strapped(guest) is string shown && !shown.Contains(" and ") && (LoadKind!="kit" || shown=="Kit");

        IEnumerator LadderReturn()
        {
            AudioListener.pause=true;
            bool resume=LadderPhase=="resume";
            JourneyRecord Saved()=>Journey.Shelf(Role+(IsHost?".Host":".Guest"))?.Latest;
            var old=resume ? Saved() : null;
            yield return Connect(continuing:IsHost && resume);
            yield return Wait("both pilots connected",()=>crew.Pilots?.Length==2 && Find(0)!=null && Find(1)!=null,60);
            (host,guest)=(0,1);
            if(resume)
            {
                yield return Wait("first roster",()=>!game.Boarding && Find(host).Heard);
                yield return Sync("roster");
                Verify(Find(guest).Aboard==host,$"guest aboard captain after restart, aboard={Find(guest).Aboard} leader={Find(guest).Leader} ladder={game.steps.LadderReady}");
                if(!IsHost)
                {
                    float gap=Vector3.Distance(old.Now.Pilot.Feet,game.transform.position);
                    Verify(game.Feet.OnDoorLadder && game.Feet.OnBack && gap<.05f,$"saved rung, gap={gap:F3} climbing={game.Feet.OnDoorLadder}");
                    Verify(game.Pack.KitInHand==(LoadKind=="kit"),"only the kit stays in hand");
                }
                if(LoadKind=="kit")
                {
                    if(IsHost) yield return Wait("one kit on the guest's back",LadderLoad);
                }
                else
                {
                    if(LoadKind=="box")
                    {
                        yield return Wait("one box secured aboard",()=>game.Freight?.Count==1 && game.Freight[0]?.Stage==FreightStage.Secured);
                        Verify(game.Freight[0].Carrier==-1,"box has no carrier");
                        Verify(IsHost ? old.Cargo.Length==1 && old.Cargo[0].Id==game.Freight[0].Id :
                            old.Cargo.Length==0 && game.Manifest.Count==0,"only the captain owns the saved box");
                    }
                    else
                    {
                        var ledger=game.Cells.Ledger;
                        yield return Wait("both ships have cells",()=>ledger.At(CellPlace.Bay,guest,0)!=null && ledger.At(CellPlace.Bay,host,0)!=null);
                        var cell=ledger.At(CellPlace.Bay,host,0);
                        Verify(cell.Id==1 && cell.Home==host && CellLedger.Valid(ledger.All),"one captain's cell in the first trike bay");
                        var trike=ledger.At(CellPlace.Bay,guest,0);
                        var drover=ledger.At(CellPlace.Bay,guest,CellLedger.Bays);
                        Verify(cell.Charge==2 && ledger.All.Count==12 && trike.Id==9 && trike.Home==guest && trike.Charge==1 &&
                            drover?.Id==CellLedger.Fleet+CellLedger.Garage*CellLedger.Bays+CellLedger.Bays &&
                            drover.Home==guest && drover.Charge==3,"both ships kept their original cells and charges");
                        Debug.Log($"CREW READ returned cell {trike.Id} charge={trike.Charge} Drover={drover.Id} charge={drover.Charge} count={ledger.All.Count}");
                        Debug.Log($"CREW READ returned cell {cell.Id} charge={cell.Charge} count={ledger.All.Count}");
                    }
                    Verify(Loads(LoadKind)==0 && (!IsHost || Strapped(guest)==null),"no second load on the guest");
                }
                yield return Sync("resumed");
                finished=true;
                Debug.Log("CREW DONE "+Role);
                Application.Quit(0);
                yield break;
            }
            yield return Wait("both landed",()=>Find(host).Frame.Landed && Find(guest).Frame.Landed);
            if(LoadKind=="cell")
            {
                var ledger=game.Cells.Ledger;
                yield return Wait("both garages issued",()=>ledger.All.Count==12);
                if(!IsHost)
                {
                    ledger.At(CellPlace.Bay,guest,0).Charge=1;
                    ledger.At(CellPlace.Bay,guest,CellLedger.Bays).Charge=3;
                }
                else yield return Wait("guest meters both vehicles",()=>ledger.At(CellPlace.Bay,guest,0)?.Charge==1 &&
                    ledger.At(CellPlace.Bay,guest,CellLedger.Bays)?.Charge==3);
            }
            if(IsHost) Act(CrewAction.Invite,guest);
            else
            {
                yield return Wait("invited",()=>crew.Can(CrewAction.Accept,host));
                Act(CrewAction.Accept,host);
            }
            yield return Wait("one party",()=>Find(host).Leader==Find(guest).Leader);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("guest aboard",()=>Find(guest).Aboard==host);
            if(IsHost) yield return Wait("the captain is on his feet",()=>{ if(game.Seat!=Expedition.Station.Walking && !game.ChangingSeat) Hand("Interact"); return game.Seat==Expedition.Station.Walking && !game.ChangingSeat; });
            Verify(game.ObservedHull.Entry.Out!=0 && game.steps.Laddered,"her crew door has a ladder");
            var door=game.ObservedHull.Entry;
            if(IsHost)
            {
                var at=new Vector3(door.Out*(door.Seal+2.6f),0,door.Z+2.6f);
                Verify(Physics.Raycast(at+Vector3.up*1.5f,Vector3.down,out var ground,9,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),"ground beside the ladder");
                Place(ground.point+Vector3.up*.05f);
            }
            if(IsHost)
            {
                // Opened from outside it stays open. A captain who steps out shuts it behind him.
                yield return Wait("the captain stands outside",()=>game.Outside && game.Feet.Grounded);
                if(!game.HatchRequested) typeof(Expedition).GetMethod("ToggleHatch",Inside).Invoke(game,new object[]{false});
            }
            yield return Wait("the ladder hangs",()=>game.steps.LadderReady && game.steps.Deployment==1,40);
            yield return Sync("ladder");
            if(IsHost && LoadKind=="box")
            {
                var box=Box(0,FreightStage.Carried);
                box.Carrier=guest;
                box.Rest=SharedFloor;
                Verify(game.Manifest.Restore(new[]{box},1000),"guest carries the captain's box");
            }
            if(IsHost && LoadKind=="cell")
            {
                var ledger=game.Cells.Ledger;
                var cell=ledger.At(CellPlace.Bay,host,0);
                cell.Charge=2;
                Verify(cell.Id==1 && ledger.Take(cell.Id,cell.Revision,guest),"guest carries the captain's first cell");
            }
            if(!IsHost)
            {
                Place(new Vector3(door.Out*(door.Seal-.94f),.045f,door.Z));
                if(LoadKind=="kit")
                {
                    game.Pack.Store.Clear();
                    Verify(game.Pack.Store.Add(Inventory.Tool.Kit),"a building crate picked up aboard");
                    game.Pack.Use(game,0);
                }
                yield return Wait(LoadKind+" in hand",()=>LoadKind switch
                {
                    "kit"=>game.Pack.KitInHand,
                    "box"=>game.Freight?.CarriedBy(guest)!=null,
                    _=>game.Cells.Held?.Id==1
                });
                LookAt(game.eyes.transform.position+new Vector3(door.Out,-.3f,0));
                yield return Wait("the guest takes the ladder",()=>{ KeyState(Key.W); return game.Feet.OnDoorLadder; },15);
                var way=game.steps.Rungs();
                var middle=way.Root(Mathf.Round(way.Most/2));
                yield return Wait("half way down",()=>{ KeyState(Key.W); return game.transform.position.y<=middle.y+.03f; },15);
                KeyState();
                // With no input the boots finish the step to the nearest rung.
                yield return Wait("settled on a middle rung",()=>
                {
                    var feet=game.transform.position;
                    float rung=Mathf.Round(way.Find(feet.y));
                    return rung>0 && rung<way.Most && Vector3.Distance(feet,way.Root(rung))<.001f;
                });
                Verify(game.Feet.OnDoorLadder && game.Feet.OnBack,"the guest stopped on the ladder");
            }
            else yield return Wait("the captain sees one load on the guest's back",LadderLoad,25);
            yield return Sync("climbing");
            if(IsHost) crew.Disconnect();
            yield return Title();
            var saved=Saved();
            Verify(saved!=null && (IsHost ? saved.Stay.Climbers is { Length:1 } && saved.Stay.Climbers[0]==guest :
                saved.Stay.Aboard==host && saved.Now.Pilot.Ladder==1),"saved guest on captain's ladder");
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
