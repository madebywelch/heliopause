using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        internal bool CanOpenRoof => focus==Use.Roof && DoorChoices && !Skylight.Open && !RoofHeld && RoofCover<=.12f;
        internal bool AtSuit(Outfit suit) => focus==Use.Closet && !Dressing &&
            Outfits.Worn(aimed.Store.Slots[hanger].Item)==suit && (suit!=Outfit.None || Outfits.Suited(outfit));
        internal bool CanLiftCase => focus==Use.Freight && freightSlot>=0 && freightAction==FreightAction.Lift;
        internal bool CanHangCase => focus==Use.Freight && slinging==Slinging.Hang;
        internal bool CanTakeInCases => focus==Use.Freight && slinging==Slinging.TakeIn;
    }

    // Two players and the slings under the captain's ship. The guest hangs a box with his own hands, both
    // see the same, and he also sees it from his own ship.
    public sealed partial class TwoPilots
    {
        static bool Slinging=>Environment.GetEnvironmentVariable("CREW_SLINGS")=="1";

        static int Hanging(CourierManifest m)
        {
            int n=0;
            for(int i=0;i<m.Capacity;i++) if(m[i] is { Stage:FreightStage.Slung, Leaving:false, Haul:>=1 }) n++;
            return n;
        }
        static int Standing(CourierManifest m)
        {
            int n=0;
            for(int i=0;i<m.Capacity;i++) if(m[i]?.Stage==FreightStage.Ground) n++;
            return n;
        }
        static int Drawn(Transform slings)
        {
            int n=0;
            if(slings) foreach(Transform part in slings) if(part.name.StartsWith("Slung")) n++;
            return n;
        }

        // In a window the test's keyboard does not reach the walker, so what he sees and what E does are
        // asked for directly. Everything after that goes over the wire like any press of a key.
        void Hand(string what) => typeof(Expedition).GetMethod(what,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,null);
        string Offered() { Hand("Focus"); return game.Prompt; }

        IEnumerator RoofPlate()
        {
            var roof=game.Skylight;
            var aisle=game.transform.position;
            var panel=game.Model.Rig.Plan.Door(RoofWindow.Leaf).panels[0].position;
            if(!IsHost)
            {
                Place(new(-.15f,.04f,-2.45f));
                yield return AimControl(panel);
                yield return Wait("guest sees roof plate",()=>Offered().Length>0 && game.CanOpenRoof);
                typeof(Expedition).GetMethod("TurnHabit",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(game,new object[]{ShipAir.Control.Ramp});
            }
            yield return Wait("both see close behind me",()=>game.ClosesBehind(ShipAir.Control.Ramp));
            yield return Sync("roof-setting");
            if(!IsHost)
            {
                Verify(game.DoorChoices && game.DoorAutomatic,"guest can switch back to Stay open");
                Hand("Interact");
            }
            yield return Wait("both see the pane move",()=>roof.Aperture>0 && roof.Aperture<1);
            yield return Wait("both see the open roof",()=>roof.Aperture==1 && roof.Open);
            yield return Sync("roof-open");
            if(!IsHost) Place(roof.Middle+Vector3.down*1.2f);
            else
            {
                yield return Wait("captain sees guest below pane",()=>game.RoofBlocked);
                Verify(!game.MoveRoof(false),"guest blocks closing");
            }
            yield return Sync("roof-blocked");
            if(!IsHost) Place(aisle);
            yield return Wait("both see the roof close after passage",()=>!roof.Open && roof.Aperture==0);
        }

        IEnumerator SwiftSuits()
        {
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("back on one Swift",()=>Find(guest).Aboard==host && (IsHost || crew.Visiting));
            if(game.Seat!=Expedition.Station.Walking) Take(Expedition.Station.Walking);
            Place(new(-.2f,.05f,-2.75f));
            yield return Wait("standing by the bunk",()=>Inventory.OnFoot(game) && game.Feet.Grounded);
            var hook=ShipPlan.Load(game.Hull.Plan).suits.pegs[0]-Vector3.up*.68f;
            yield return AimControl(hook);
            yield return Wait("each sees a cabin suit",()=>Offered().Length>0 && game.AtSuit(Outfit.Cabin));
            yield return Sync("reach");
            Hand("Interact");
            yield return Wait("both wearing cabin suits",()=>game.Outfit==Outfit.Cabin &&
                crew.Get<CrewGear>().Worn(Other)==Outfit.Cabin && game.Closet.Slots[0].Empty);
            yield return Sync("suited");
            if(IsHost)
            {
                yield return AimControl(hook);
                Verify(Offered().Length>0 && game.AtSuit(Outfit.None),"the captain can return the suit");
                Hand("Interact");
                yield return Wait("captain back in clothes",()=>game.Outfit==Outfit.Clothes);
            }
            yield return Sync("hang");
            if(!IsHost)
            {
                crew.Disconnect();
                var save=Journey.Shelf(Role+".Guest").Latest;
                Verify(save.Stay.OwnRail && save.Stay.Aboard==host && save.Worn==1+(int)Outfit.Cabin &&
                    save.Suit>0 && save.Closet[0].Empty,"guest leaves wearing the only copy of their suit");
            }
            else
            {
                yield return Wait("suited guest left",()=>crew.Pilots.Length==1,60);
                yield return AimControl(hook);
                Verify(Offered().Length>0 && game.AtSuit(Outfit.Cabin),"captain still has a suit");
                Hand("Interact");
                Verify(game.Outfit==Outfit.Cabin && game.Closet.Slots[0].Empty,"captain can suit up alone");
            }
        }

        IEnumerator PairOfSlings()
        {
            // It runs in windows, where the game sets the volume itself.
            AudioListener.pause=true;
            crew.Shelf=Role+".";
            crew.OpenMenu();
            crew.Name=IsHost ? Captain : Visitor;
            crew.Address="127.0.0.1";
            if(IsHost) crew.Host(); else crew.Join();
            yield return Wait("connected",()=>crew.Active && !game.AtTitle && crew.Me!=null,60);
            if(crew.MenuOpen) crew.CloseMenu();
            if(IsHost) System.IO.File.WriteAllText(System.IO.Path.Combine(Run,"listening"),"");
            yield return Wait("both pilots connected",()=>crew.Pilots?.Length==2 && Find(0)!=null && Find(1)!=null,60);
            (host,guest)=(0,1);
            Verify(game.Hull.Slings!=null,"her plan has slings");
            yield return Wait("both landed",()=>Find(host).Frame.Landed && Find(guest).Frame.Landed);
            var bay=game.Hull.Slings;
            float side=bay.Side;
            if(IsHost)
            {
                var jobs=new Shipment[4];
                for(int i=0;i<4;i++)
                {
                    var job=jobs[i]=Box(i,FreightStage.Ground);
                    job.Spot=game.Ashore(new Pose(new Vector3(side*(bay.Flank+.6f),0,bay.Row(i)),Quaternion.Euler(0,90,0)));
                }
                Verify(game.Manifest.Restore(jobs,1000),"four boxes beside the captain's ship");
                Act(CrewAction.Invite,guest);
            }
            else
            {
                yield return Wait("invited",()=>crew.Can(CrewAction.Accept,host));
                Act(CrewAction.Accept,host);
            }
            yield return Wait("one party",()=>Find(host).Leader==Find(guest).Leader);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("guest aboard",()=>Find(guest).Aboard==host && (IsHost || game.Freight.Count==4 && game.FreightLanded));
            yield return Sync("aboard");
            if(game.Hull==ShipType.Swift) yield return RoofPlate();
            if(!IsHost)
            {
                yield return Wait("he has slings on this deck",()=>game.Cargo.Slings!=null);
                Verify(game.Freight[1].Spot.Locate(game,out var box),"the second box is here");
                Place(box.position+new Vector3(side*.85f,.02f,0));
                yield return null;
                yield return AimControl(box.position);
                yield return Wait("a box to pick up",()=>Offered().Length>0 && game.CanLiftCase,10);
                Hand("Interact");
                yield return Wait("box in his hands",()=>game.Freight.CarriedBy(guest)!=null);
                yield return AimControl(new Vector3(side*(bay.Flank-.6f),bay.Rim,bay.Row(1)));
                yield return Wait("the slings offer to take it",()=>Offered().Length>0 && game.CanHangCase,10);
                Hand("Interact");
            }
            yield return Wait("one box hangs for both",()=>Hanging(game.Freight)==1 && Drawn(GameObject.Find(game.ObservedHull.Name+" cargo/Slings")?.transform)==1,60);
            yield return Sync("one");
            if(!IsHost)
            {
                Place(new Vector3(side*(bay.Flank+2.2f),.02f+bay.Ground,bay.Row(2)));
                yield return null;
                yield return AimControl(new Vector3(side*(bay.Flank-.3f),bay.Rim+.35f,bay.Row(2)));
                yield return Wait("the rest is offered",()=>Offered().Length>0 && game.CanTakeInCases,10);
                Hand("Interact");
            }
            yield return Wait("all four hang for both",()=>Hanging(game.Freight)==4 && Standing(game.Freight)==0,60);
            yield return Sync("four");
            if(!IsHost) Act(CrewAction.Return,guest);
            yield return Wait("guest back on his own ship",()=>Find(guest).Aboard==guest);
            if(!IsHost)
                yield return Wait("he sees four below the other ship",()=>Drawn(GameObject.Find("Remote "+Find(host).Hull.Name+"/Slings")?.transform)==4);
            yield return Sync("seen");
            if(IsHost) Verify(game.Cargo.Slings.All(-1),"the captain lets them down");
            yield return Wait("four stand on the ground for both",()=>Standing(IsHost ? game.Manifest : Find(host).Mirror)==4,40);
            yield return Sync("down");
            if(game.Hull==ShipType.Swift) yield return SwiftSuits();
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
