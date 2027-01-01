using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Tool=Heliopause.Inventory.Tool;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    internal sealed partial class CrewServer
    {
        internal CrewSession Session => session;
    }

    internal sealed partial class CrewHomes
    {
        internal IHomeWorld ServerYard => world;

        // A paid job near completion. A fitted cell runs life support, but
        // only a battery or a generating source can feed the printer.
        internal void PrepareServerPrint()
        {
            var site=Ledger.Sites.Single();
            void Place(HomeKind kind,short x,short z,byte yaw)
            {
                var edit=new HomeEdit { Peer=site.Owner, Site=site.Id, Revision=site.Revision, Action=HomeAction.Place, Kind=kind,
                    Spot=new HomeFitting { Kind=kind, Mount=HomeMount.Floor, X=x, Z=z, Yaw=yaw } };
                var result=Ledger.Commit(edit,new TwoPilots.Flat(),out _);
                if(result!=HomeRefusal.None) throw new InvalidOperationException($"{kind} refused: {result}");
            }
            Place(HomeKind.Battery,20,-18,0);
            Place(HomeKind.Printer,0,19,12);
            site.Power.Set(site.Power.Batteries.Single().Id,true,9);
            ushort id=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Printer).Id;
            Benches.Restore(site,id,(int)Tool.FieldSuit,.9f,false);
        }
    }

    internal sealed partial class CrewFoam
    {
        IEnumerable<FoamClump> ForGuest(int peer)
        {
            foreach(var pair in history)
            {
                if(pair.Key==peer) continue;
                var deck=pair.Value.Age();
                if(deck.Count==0) continue;
                long after=0, last=deck[deck.Count-1].Order;
                while(NextLump(deck,after,last) is FoamClump c)
                {
                    after=c.Order;
                    yield return c;
                }
            }
        }

        internal bool ReplayRepairs()
        {
            // Same hole on every hull, with a dry weld on each face.
            const int ships=301;
            var seal=new FoamSeal { Any=true, Wide=.1f, Into=Vector3.back, Inner=Vector3.back*.1f,
                Hole=HullDamage.Hole(Vector3.zero,Vector3.forward,HullDamage.Pane.None,false) };
            for(int owner=1;owner<=ships;owner++)
                for(int side=0;side<2;side++)
                {
                    var c=new FoamClump { Ship=owner, Seal=seal, Age=FoamClump.Dry,
                        Outer=side==1, At=side==1 ? seal.Hole.Point : seal.Inner };
                    using var input=new BinaryReader(new MemoryStream(Lump(c)));
                    if(Receive(owner,input)!=Verdict.Applied) return false;
                }

            // Overflow one deck. Its neighbour keeps even its loose spray.
            FoamYard.Keep(On(2),new FoamClump { Ship=2, At=Vector3.up });
            for(int i=1;i<=91;i++) FoamYard.Keep(On(1),new FoamClump { Ship=1, At=Vector3.right*i });
            if(On(1).Count!=92) return false;
            var guest=new List<FoamClump>();
            foreach(var c in ForGuest(ships+1))
            {
                using var input=new BinaryReader(new MemoryStream(Lump(c)));
                if((Word)input.ReadByte()!=Word.Lump) return false;
                var tint=(FoamTint)input.ReadByte();
                var copy=FoamClump.Read(input);
                if(copy==null) return false;
                copy.Tint=tint;
                FoamYard.Replace(guest,copy);
            }
            // Between slices the first face tears, its neighbour remains
            // and a fresh owner record goes live outside the replay.
            var yard=On(3);
            long first=yard[0].Order, last=yard[1].Order;
            yard.RemoveAt(0);
            FoamYard.Keep(yard,new FoamClump { Ship=3 });
            if(NextLump(yard,first,last)!=yard[0] || NextLump(yard,last,last)!=null) return false;
            yard.Clear();
            if(NextLump(yard,first,last)!=null) return false;
            return guest.Count==2*ships+91 && guest.Count(c=>c.Ship==2 && !c.Seal.Any)==1 &&
                guest.Where(c=>c.Seal.Any).Select(c=>(c.Ship,c.Outer)).Distinct().Count()==2*ships &&
                ForGuest(1).All(c=>c.Ship!=1);
        }
    }

    public sealed partial class TwoPilots
    {
        IEnumerator ServerHost()
        {
            var server=FindAnyObjectByType<CrewServer>();
            Verify(server && !FindAnyObjectByType<Camera>(FindObjectsInactive.Include) &&
                !FindAnyObjectByType<Expedition>(FindObjectsInactive.Include) &&
                !FindAnyObjectByType<KestrelModel>(FindObjectsInactive.Include),"server has no camera, expedition or ship");
            crew=server.Session;
            yield return Wait("empty listener",()=>crew.IsHost && crew.Me==null && crew.Pilots.Length==0);
#if CREW_ORE_RESTART
            if(Part=="orerestart") { yield return OreServer(); yield break; }
#endif
            if(Part=="keepers") PreparePasture();
            File.WriteAllText(Path.Combine(Run,"listening"),"");
            yield return Wait("guest 1 gear received",()=>Find(1)!=null && crew.Get<CrewGear>().For(1).Pack!=null,60);
            if(Part=="keepers")
            {
                yield return Wait("both keepers left",()=>crew.Pilots.Length==0,180);
            }
            else if(Part=="sedge")
            {
                yield return SedgePair();
                yield return Wait("both gardeners left",()=>crew.Pilots.Length==0,60);
            }
            else if(Part=="serverpair")
            {
                yield return Wait("only two guests with gear",()=>crew.Pilots.Length==2 && Find(2)!=null &&
                    crew.Get<CrewGear>().For(2).Pack!=null && crew.Me==null,60);
                yield return Wait("second seat reserved during interruption",()=>crew.Absent(2),60);
                File.WriteAllText(Path.Combine(Run,"absent"),"");
                yield return Wait("first guest took a cell during interruption",()=>crew.Get<CrewCells>().Ledger.Held(1)!=null);
                Verify(crew.Absent(2) && !crew.Absent(1) && crew.Pilots.Length==2,"only the second link broke");
                yield return Wait("second guest resumed",()=>!crew.Absent(2) && Find(2)!=null,45);
                yield return Wait("both guests departed",()=>crew.Pilots.Length==0,60);
            }
            else
            {
                Verify(new CrewFoam(crew,null).ReplayRepairs(),"301 ships replay both weld faces and keep separate spray limits");
                yield return ServerArrays();
                yield return Sync("shelter-powered");
                var sockets=crew.Get<CrewHomes>();
                sockets.PrepareServerPrint();
                // The reserve went over the first connection, before the loaded Dray returned.
                int foamSlot=CrewMeter.Channels+crew.Get<CrewFoam>().Channel;
                var beforeSpray=crew.ParkedMeter.CountIn[foamSlot];
                yield return Sync("cut-paid");
                yield return Wait("server finished sifting the single cut",()=>GroundJudge.Idle);
                yield return Wait("server let go of the ground that the cut replaced",()=>GroundLedger.Retired.Count==0 &&
                    GroundLedger.For(0) is {} ground && ground.sliding.Count==0 && ground.news.Count==0 && ground.dirty.Count==0);
                yield return Sync("foam");
                yield return Wait("ground spray received",()=>crew.ParkedMeter.CountIn[foamSlot]>beforeSpray);
                crew.CutGuest();
                yield return Wait("guest departed",()=>crew.Pilots.Length==0,60);
                Verify(crew.Get<CrewCells>().Ledger.Count(CellPlace.Home,-1)==1,"empty server kept the shelter cell");
                foreach(var cell in crew.Get<CrewCells>().Ledger.All)
                    if(cell.Place==CellPlace.Home)
                        Verify(sockets.Socket(1,cell.Slot,3)==CellRefusal.Reach && sockets.Socket(1,cell.Slot^1,3)==CellRefusal.Moved,
                            "server distinguishes an absent pilot from a missing socket");
            }
            double left=BinarySystem.Time;
            yield return Wait("server still ticking empty",()=>BinarySystem.Time>left+1);
            Verify(crew.IsHost && crew.Me==null && crew.Pilots.Length==0,"empty listener survived departure");
            finished=true;
            Debug.Log("CREW DONE host");
            Application.Quit(0);
        }

        IEnumerator ServerGuest()
        {
#if CREW_ORE_RESTART
            if(Part=="orerestart") { yield return OreGuest(); yield break; }
#endif
            if(Part=="keepers") yield return KeeperPair();
            else if(Part=="sedge") yield return SedgePair();
            else if(Part=="server2")
            {
                yield return Wait("second Dray landed",()=>!game.Boarding && crew.LocalPeer==2 && game.FreightLanded);
                Verify(game.ToggleCargoRamp(true),"lower second ramp");
                yield return Wait("second ramp clear",()=>game.Cargo.SolarClear(true,out _));
                yield return Sync("second");
                yield return Sync("second-checked");
                Verify(game.Cargo.Solar.Where==SolarPallet.Place.None,"second ramp stays empty");
            }
            else if(Part=="serverpair")
            {
                yield return ServerPair();
            }
            else
            {
                yield return Wait("guest 1 in flight",()=>!game.Boarding && crew.Trip(0)>0 && crew.Pilots.Length==1,60);
                double first=BinarySystem.Time;
                yield return Wait("clock advances",()=>BinarySystem.Time>first+3);
                Verify(crew.Active && !crew.Returning && crew.LocalPeer==1 && !FindAnyObjectByType<CrewServer>() &&
                    game.Model && game.eyes,$"guest 1 flies with camera and ship, clock {first:F2} to {BinarySystem.Time:F2}");
                if(game.Seat!=Expedition.Station.Walking) yield return Tap(Key.E);
                yield return Wait("guest standing",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
                yield return Sync("open-ramp");
                Verify(game.ToggleCargoRamp(true),"lower the guest Dray ramp");
                SolarPallet load=default;
                yield return Wait("clear ramp",()=>game.Cargo.SolarClear(true,out load));
                var prior=game.transform.position;
                Place(load.Foot+Vector3.up*.05f);
                yield return new WaitForSecondsRealtime(1.3f);
                Verify(!game.Cargo.SolarClear(true,out _),"pilot blocks the open ramp");
                yield return Sync("blocked");
                yield return Sync("refused");
                Place(prior);
                yield return Wait("captain sees packed pallet",()=>game.Cargo.Solar.Where==SolarPallet.Place.Ramp);
                yield return Sync("packed");
                yield return Wait("loaded Dray disconnected",()=>crew.Returning,90);
                yield return Wait("pallet restored",()=>!crew.Returning && game.Cargo.Solar.Where==SolarPallet.Place.Ramp);
                if(!game.RampRequested) Verify(game.ToggleCargoRamp(true),"reopen loaded ramp");
                yield return Wait("captain sees empty ramp",()=>game.Cargo.Solar.Where==SolarPallet.Place.None);
                var cells=crew.Get<CrewCells>();
                var spare=cells.Ledger.At(CellPlace.Dock,1,0);
                Verify(spare!=null,"server issued a docked spare");
                Place(game.Hull.Garage.Cells+new Vector3(1.1f,-1.2f,0));
                yield return new WaitForSecondsRealtime(.5f);
                int id=spare.Id, revision=spare.Revision;
                cells.Request(new CellRequest { Action=CellAction.Take,Id=id,Revision=revision });
                yield return Wait("server handed spare to guest",()=>cells.Ledger.Held(1)?.Id==id);
                cells.Request(new CellRequest { Action=CellAction.Fit,Id=id,Revision=revision+1,Place=CellPlace.Dock,Ship=1,Slot=0 });
                yield return Wait("server docked the same spare",()=>cells.Ledger.At(CellPlace.Dock,1,0)?.Id==id &&
                    cells.Ledger.Find(id).Revision==revision+2 && cells.Ledger.Held(1)==null);
                yield return ServerShelter(cells,id,revision+2);
                yield return ServerSingleCut();
                // Only send the impact. The sole way it can appear here is replay.
                var foam=crew.Get<CrewFoam>();
                yield return Sync("foam");
                foam.Tell(FoamClump.Planet,new FoamYard.Drop { At=Vector3.right*20, Normal=Vector3.up,
                    Outer=true, Seconds=.06f, Tint=FoamTint.Coral });
                foam.Flush();
                yield return Wait("foam line interrupted",()=>crew.Returning);
                yield return Wait("one coral lump replayed on return",()=>!crew.Returning && game.Foam.All.Count==1 &&
                    game.Foam.All[0] is { Ship:FoamClump.Planet, Tint:FoamTint.Coral, Outer:true } && game.Foam.All[0].Blobs.Count==1);
            }
            crew.Disconnect();
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }

        IEnumerator ServerSingleCut()
        {
            var plot=Plot(0,12);
            StandBy(plot,Vector3.zero);
            yield return Wait("sole guest on dry ground",()=>crew.Pilots.Length==1 && game.Outside && game.Feet.Grounded);
            yield return new WaitForSecondsRealtime(1);
            DrawDigTool();
            double x=plot.East+1.8,z=plot.North;
            var cut=new GroundChange(GroundKind.Dig,x,OceanWorld.Height(x,z)-.2,z,default,.8f);
            int before=GroundLog.Order.Count;
            float held=game.Cutter.Hopper;
            var terrain=crew.Get<CrewTerrain>();
            uint submitted=terrain.Submitted;
            Verify(GroundLedger.Submit(cut),"sole guest submits one cut");
            terrain.LetGo();
            yield return Wait("single cut paid after release",()=>game.Cutter.Hopper>held);
            yield return Wait("single cut returned from server",()=>GroundLog.Order.Skip(before).Any(r=>r.World==plot.World && r.Change.Same(cut)));
            Verify(terrain.Submitted==submitted+1,"no further stroke needed for payment or ground");
            yield return Sync("cut-paid");
        }

        IEnumerator ServerPair()
        {
            bool first=Role=="first";
            if(first) File.WriteAllText(Path.Combine(Run,"first.joined"),"");
            int seat=first?1:2;
            bool Together()=>crew.Active && !crew.IsHost && !crew.Returning && crew.LocalPeer==seat &&
                crew.Me?.Aboard==seat && crew.Pilots.Length==2 && Find(1)?.Name==Captain && Find(2)?.Name==Visitor &&
                GameObject.Find(RemoteName);
            yield return Wait("two guests see each other's Dray",()=>!game.Boarding && crew.Trip(0)>0 && Together(),60);
            double start=BinarySystem.Time;
            yield return Wait("clock advances",()=>BinarySystem.Time>start+3);
            Verify(!FindAnyObjectByType<CrewServer>() && game.Model && game.eyes,$"guest {seat} flies with camera and ship");
            var cells=crew.Get<CrewCells>();
            var ledger=cells.Ledger;
            yield return Wait("both docked spares",()=>ledger.At(CellPlace.Dock,1,0)!=null && ledger.At(CellPlace.Dock,2,0)!=null);
            var spare=ledger.At(CellPlace.Dock,seat,0);
            int id=spare.Id, revision=spare.Revision, count=ledger.All.Count;
            var other=ledger.At(CellPlace.Dock,3-seat,0);
            int otherId=other.Id, otherRevision=other.Revision;
            if(game.Seat!=Expedition.Station.Walking) yield return Tap(Key.E);
            yield return Wait("guest standing",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
            Place(game.Hull.Garage.Cells+new Vector3(1.1f,-1.2f,0));
            yield return new WaitForSecondsRealtime(.5f);
            yield return Sync("ready");
            void Take()=>cells.Request(new CellRequest { Action=CellAction.Take,Id=id,Revision=revision });
            if(!first) Take();
            yield return Wait("both see guest 2 holding the spare",()=>ledger.Held(2)?.Id==(first?otherId:id));
            yield return Sync("interrupt");
            if(first)
            {
                yield return Wait("server keeping seat 2",()=>File.Exists(Path.Combine(Run,"absent")));
                Take();
            }
            else
            {
                yield return Wait("guest 2 interrupted",()=>crew.Returning);
            }
            yield return Wait("both guests back with both cells",()=>Together() &&
                ledger.Held(seat)?.Id==id && ledger.Held(3-seat)?.Id==otherId,45);
            yield return Sync("resumed");
            Verify(ledger.All.Count==count && ledger.Find(id).Revision==revision+1 &&
                ledger.Find(otherId).Revision==otherRevision+1,$"seat {seat} kept, each spare taken once");
            yield return Sync("checked");
            cells.Request(new CellRequest { Action=CellAction.Fit,Id=id,Revision=revision+1,Place=CellPlace.Dock,Ship=seat,Slot=0 });
            yield return Wait("both spares docked exactly once",()=>ledger.At(CellPlace.Dock,seat,0)?.Id==id &&
                ledger.At(CellPlace.Dock,3-seat,0)?.Id==otherId && ledger.Find(id).Revision==revision+2 &&
                ledger.Find(otherId).Revision==otherRevision+2 && ledger.Held(1)==null && ledger.Held(2)==null);
            yield return Sync("docked");
        }

        IEnumerator ServerArrays()
        {
            var world=crew.Get<CrewHomes>().ServerYard;
            HomeSite Yard(int peer)
            {
                var at=Heliopause.Place.Of(Find(peer).Frame);
                return new HomeSite { Anchor=new HomeAnchor { World=at.World,East=at.East,North=at.North,Heading=37 } };
            }
            var site=Yard(1);
            var array=new HomeFitting { Kind=HomeKind.SolarArray,Mount=HomeMount.Ground };
            bool Transfer(bool pack) => world.TransferArray(1,site,array,pack);
            Verify(!Transfer(true),"closed ramp refuses the pallet");
            yield return Sync("open-ramp");
            yield return Sync("blocked");
            Verify(Find(1).Frame.RampProgress==1 && !Transfer(true),"blocked ramp refuses the pallet");
            yield return Sync("refused");
            yield return Wait("server packs one array",()=>Transfer(true));
            Verify(!Transfer(true) && !Transfer(false),"one transfer per ramp report");
            yield return Sync("packed");
            yield return Sync("second");
            yield return Wait("second captain on listener",()=>Find(2)?.Frame.RampProgress==1);
            var crane=crew.Get<CrewCrane>();
            Verify(!world.TransferArray(2,Yard(2),array,false) && crane.ArrayOn(2).Where==SolarPallet.Place.None &&
                crane.ArrayOn(1).Where==SolarPallet.Place.Ramp && ShipCargo.ArrayLift.Dry==900,"one 900 kg pallet on the first Dray");
            yield return Sync("second-checked");
            yield return Wait("second captain left",()=>Find(2)==null);
            crew.CutGuest();
            yield return Wait("loaded captain absent",()=>crew.Absent(1));
            Verify(!Transfer(false),"absent captain cannot deploy");
            yield return Wait("loaded captain back",()=>!crew.Absent(1) && crane.ArrayOn(1).Where==SolarPallet.Place.Ramp);
            array.Set(Vector3.right*(HomeLedger.Hose+5),0);
            Verify(!Transfer(false),"array beyond ship reach stays aboard");
            array.Set(Vector3.right*10,0);
            yield return Wait("server takes the released array",()=>Transfer(false));
            Verify(!Transfer(false) && crane.ArrayOn(1).Where==SolarPallet.Place.None,"empty ramp refuses a second deployment");
        }

        IEnumerator ServerShelter(CrewCells cells,int id,int revision)
        {
            cells.Request(new CellRequest { Action=CellAction.Take,Id=id,Revision=revision });
            yield return Wait("guest carries spare to shelter",()=>cells.Ledger.Held(1)?.Id==id);
            var plot=Plot(37);
            StandBy(plot,new Vector3(0,0,4));
            yield return new WaitForSecondsRealtime(.5f);
            game.Home.Submit(new HomeEdit { Action=HomeAction.Bundle,Kind=HomeKind.FieldFloor,Key=HomeShape.Origin,Anchor=plot,Amount=2 });
            yield return Wait("server accepted shelter",()=>Land.Sites.Count==1 && Land.Sites[0].Parts.Count==6);
            var site=Land.Sites[0];
            var door=site.Parts.Values.Single(p=>p.Kind==HomeKind.FieldDoor);
            int slot=site.Slot(HomeShape.Socket(door.State));
            Verify(game.Home.Seat(slot,out _,out _),"shelter door has a socket");
            StandBy(plot,Vector3.zero);
            yield return new WaitForSecondsRealtime(.5f);
            cells.Request(new CellRequest { Action=CellAction.Fit,Id=id,Revision=revision+1,Place=CellPlace.Home,Ship=-1,Slot=slot });
            yield return Wait("server fitted spare into shelter door",()=>cells.Ledger.At(CellPlace.Home,-1,slot)?.Id==id);
            double fitted=cells.Ledger.Find(id).Charge;
            yield return Wait("shelter draws power for air and lights",()=>site.Power.Now.Air>0 && site.Power.Now.Lights>0 && site.Power.Now.Draining>0);
            yield return new WaitForSecondsRealtime(.6f);
            cells.Request(new CellRequest { Action=CellAction.Take,Id=id,Revision=revision+2 });
            yield return Wait("server returned spare from shelter door",()=>cells.Ledger.Held(1)?.Id==id && cells.Ledger.Find(id).Revision==revision+3);
            Verify(cells.Ledger.Find(id).Charge<fitted,"returned cell has spent charge on the shelter");
            cells.Request(new CellRequest { Action=CellAction.Fit,Id=id,Revision=revision+3,Place=CellPlace.Home,Ship=-1,Slot=slot });
            yield return Wait("guest left spare in shelter",()=>cells.Ledger.At(CellPlace.Home,-1,slot)?.Id==id);
            yield return Sync("shelter-powered");
            yield return Wait("server printer draws from the bank",()=>site.Has(HomeKind.Printer) && site.Power.Now.Heat>0);
            ushort printer=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Printer).Id;
            yield return Wait("one finished field suit in the guest's view of the tray",()=>
                Benches.State(site,printer).Finished && site.Lockers[printer].Holds(Tool.FieldSuit)==1);

            void SetDoor(byte flag) => game.Home.Submit(new HomeEdit { Action=HomeAction.SetState,Site=site.Id,
                Revision=site.Revision,Key=door.Key,Amount=flag,State=flag });
            bool Open() => site.Parts[door.Key].Is(HomePart.Open);
            var threshold=HomeShape.Centre(door.Key);
            var outside=threshold.normalized*4;
            StandBy(plot,outside);
            yield return new WaitForSecondsRealtime(.5f);
            SetDoor(HomePart.Open);
            yield return Wait("guest opened shelter door",Open);
            yield return new WaitForSecondsRealtime(2.5f);
            Verify(Open() && !site.Parts[door.Key].Is(HomePart.AutoClose),"unattended door stays open by default");
            StandBy(plot,threshold);
            yield return new WaitForSecondsRealtime(.5f);
            SetDoor(HomePart.AutoClose);
            yield return Wait("guest enabled close behind",()=>site.Parts[door.Key].Is(HomePart.AutoClose));
            yield return new WaitForSecondsRealtime(2.5f);
            Verify(Open(),"guest in the doorway holds it open");
            StandBy(plot,outside);
            yield return Wait("server closes behind guest",()=>!Open());
            Verify(site.Parts[door.Key].Is(HomePart.AutoClose),"door keeps the guest's setting");
        }
    }
}
