using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // A guest takes a box, a cell and a building crate down and up the ladder of the
    // captain's ship. The captain sees each on his back. CREW_SEE keeps one picture.
    public sealed partial class TwoPilots
    {
        static bool Laddering=>Environment.GetEnvironmentVariable("CREW_LADDER")=="1";

        // What hangs on the back of a friend, or null.
        static string Strapped(int peer)
        {
            var body=GameObject.Find("Crew "+peer);
            if(!body) return null;
            foreach(var part in body.GetComponentsInChildren<Transform>())
            {
                if(part.name!="Ladder load") continue;
                string shown=null;
                foreach(Transform item in part) if(item.gameObject.activeSelf) shown=shown==null?item.name:shown+" and "+item.name;
                return shown;
            }
            return null;
        }

        int Loads(string load)
        {
            int n=0;
            if(load=="box") for(int i=0;i<game.Freight.Capacity;i++) if(game.Freight[i]?.Carrier==guest) n++;
            if(load=="cell") foreach(var cell in game.Cells.Ledger.All) if(cell.Place==CellPlace.Hands && cell.Ship==guest) n++;
            if(load=="kit") foreach(var slot in crew.Get<CrewGear>().For(guest).Pack??Array.Empty<ItemStack>()) if(slot.Item==Inventory.Tool.Kit) n+=slot.Count;
            return n;
        }

        IEnumerator PairOnLadder()
        {
            AudioListener.pause=true;
            bool pictures=IsHost && Environment.GetEnvironmentVariable("CREW_SEE") is { Length:>0 };
            if(pictures) yield return Wait("shaders ready",()=>{ Pipelines.Hurry(); return Pipelines.Ready; },120);
            crew.Shelf=Role+".";
            crew.OpenMenu();
            crew.Name=IsHost ? Captain : Visitor;
            crew.Address="127.0.0.1";
            if(IsHost) crew.Host(); else crew.Join();
            yield return Wait("connected",()=>crew.Active && !game.AtTitle && crew.Me!=null,60);
            if(crew.MenuOpen) crew.CloseMenu();
            if(pictures) yield return Wait("the captain sees the cabin",()=>!game.Boarding && !TitleView.Covers,90);
            if(IsHost) System.IO.File.WriteAllText(System.IO.Path.Combine(Run,"listening"),"");
            yield return Wait("both pilots connected",()=>crew.Pilots?.Length==2 && Find(0)!=null && Find(1)!=null,60);
            (host,guest)=(0,1);
            yield return Wait("both landed",()=>Find(host).Frame.Landed && Find(guest).Frame.Landed);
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
            foreach(string load in new[]{"box","cell","kit"})
            {
                if(!IsHost)
                {
                    Place(new Vector3(door.Out*(door.Seal-.94f),.045f,door.Z));
                    LookAt(game.eyes.transform.position+new Vector3(door.Out,-.3f,0));
                }
                yield return Sync(load+"-placed");
                if(IsHost && load=="box")
                {
                    var box=Box(0,FreightStage.Carried);
                    box.Carrier=guest;
                    Verify(game.Manifest.Restore(new[]{box},1000),"a box in the guest's hands");
                }
                if(IsHost && load=="cell")
                {
                    Verify(game.Manifest.Restore(new Shipment[0],1000),"the box is gone");
                    var ledger=game.Cells.Ledger;
                    if(ledger.All.Count==0) ledger.Issue(host);
                    var cell=ledger.All[0];
                    int revision=cell.Revision;
                    Verify(ledger.Take(cell.Id,revision,guest) && !ledger.Take(cell.Id,revision,host),"the guest has the cell and the captain does not");
                }
                if(IsHost && load=="kit")
                {
                    var held=game.Cells.Ledger.Held(guest);
                    Verify(game.Cells.Ledger.SetDown(held.Id,held.Revision,guest,new FuelCell { Place=CellPlace.Deck,Ship=host,Position=new(0,.12f,0),Rotation=Quaternion.identity }),"the cell is down");
                }
                if(!IsHost && load=="kit")
                {
                    yield return Wait("free hands",()=>game.Cells.Held==null);
                    game.Pack.Store.Clear();
                    Verify(game.Pack.Store.Add(Inventory.Tool.Kit),"a building crate");
                    game.Pack.Use(game,0);
                }
                yield return Wait("the guest has the "+load+" for both",()=>Loads(load)==1 && (IsHost || (load=="kit" ? game.Pack.KitInHand : load=="cell" ? game.Cells.Held!=null : game.Freight.CarriedBy(guest)!=null)));
                yield return Sync(load+"-held");
                if(!IsHost)
                {
                    LookAt(game.eyes.transform.position+new Vector3(door.Out,-.3f,0));
                    yield return Wait("the guest takes the ladder",()=>{ KeyState(Key.W); return game.Feet.OnDoorLadder; },15);
                    double until=now+2.2;
                    yield return Wait("half way down",()=>{ KeyState(Key.W); return now>until; },6);
                    KeyState();
                    Verify(game.Feet.OnDoorLadder && game.Feet.OnBack,"it hangs on his own back");
                }
                else yield return Wait("the captain sees the "+load+" on his back",()=>crew.Get<CrewGear>().For(guest).OnBack && Strapped(guest)!=null,25);
                yield return Sync(load+"-climbing",30);
                if(IsHost)
                {
                    var body=Find(guest).Frame.Feet+Vector3.up;
                    for(int i=0;i<40;i++) { LookAt(body); yield return null; }
                    string seen=Strapped(guest);
                    Verify(seen!=null && !seen.Contains(" and "),$"one load on his back, {seen}, and one in the books, {Loads(load)}");
                    Verify(Loads(load)==1,"nothing twice");
                    if(pictures)
                    {
                        yield return new WaitForEndOfFrame();
                        var image=ScreenCapture.CaptureScreenshotAsTexture();
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(Environment.GetEnvironmentVariable("CREW_SEE"),"ladder-guest-"+load+".png"),image.EncodeToPNG());
                        Destroy(image);
                    }
                }
                yield return Sync(load+"-seen",30);
                if(!IsHost)
                {
                    // W still means down for as long as it is held, so he lets go first.
                    yield return new WaitForSeconds(.3f);
                    yield return Wait("the guest is up again",()=>{ KeyState(Key.W); return !game.Feet.OnRungs && game.Feet.Grounded && !game.Outside; },20);
                    KeyState();
                }
                yield return Wait("it is off his back for both",()=>!crew.Get<CrewGear>().For(guest).OnBack && (!IsHost || Strapped(guest)==null) && Loads(load)==1);
                yield return Sync(load+"-up",30);
            }
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
