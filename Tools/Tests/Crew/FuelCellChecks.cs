using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static bool Near(double a,double b) => Math.Abs(a-b)<1e-9;

        static double Stored(CellLedger ledger)
        {
            double sum=0;
            foreach(var cell in ledger.All) sum+=cell.Charge;
            return sum;
        }

        // Ledger arithmetic and handovers. No scene, transport or clock.
        internal static void CheckCells()
        {
            CheckCellRange();
            CheckCellLedger();
            CheckCellReturn();
            CheckCellPackets();
        }

        static void CheckCellRange()
        {
            const double full=FuelCell.Capacity;
            // About half an hour at full throttle, and less with a load, on a
            // climb or with one cell. All of it inside one trip's air.
            static double Minutes(double kWh,bool loaded,float strength,float rise) =>
                60*kWh/CargoTrike.LoadKW(1,loaded,strength,rise);
            Verify(Minutes(2*full,false,1,0) is >25 and <35 && Minutes(2*full,true,1,0)<Minutes(2*full,false,1,0) &&
                Minutes(2*full,false,1,1)<.85*Minutes(2*full,false,1,0) && Minutes(full,false,.64f,0) is >15 and <25 &&
                CargoTrike.LoadKW(0,false,1,-3)<1,"a pair of cells lasts one hard outing and a hill costs extra");
        }

        static void CheckCellLedger()
        {
            const double full=FuelCell.Capacity;
            var ledger=new CellLedger();
            ledger.Issue(0);
            FuelCell Bay(int i) => ledger.At(CellPlace.Bay,0,i);
            FuelCell Dock(int i) => ledger.At(CellPlace.Dock,0,i);
            Verify(ledger.All.Count==4 && Bay(0)!=null && Bay(1)!=null && Dock(0)!=null && Dock(1)!=null && Dock(2)==null &&
                (float)ledger.Stored(CellPlace.Bay,0)==CargoTrike.BatteryKWh && CellLedger.Valid(ledger.Snapshot()),
                "a new ship has two fitted cells and two full spares");
            ledger.Issue(0);
            Verify(ledger.All.Count==4,"issuing twice mints nothing");

            Bay(1).Charge=1.2;
            Verify(Near(ledger.Drain(0,3),3) && Near(Bay(0).Charge,2.4) && Near(Bay(1).Charge,.6),"two cells drain in proportion to charge");
            Verify(Near(ledger.Drain(0,9),3) && Bay(0).Charge==0 && Bay(1).Charge==0 && ledger.Drain(0,1)==0,
                "both reach empty together and deliver no more than they held");
            Verify(ledger.Drain(1,1)==0 && ledger.Drain(0,double.NaN)==0 && ledger.Drain(0,-1)==0,"another ship and bad demands draw nothing");

            var flat=Bay(0);
            var fresh=Dock(0);
            double before=Stored(ledger);
            Verify(ledger.Take(fresh.Id,fresh.Revision,0) && !ledger.Take(flat.Id,flat.Revision,0),"one pair of hands holds one cell");
            Verify(!ledger.Fit(fresh.Id,fresh.Revision,0,CellPlace.Bay,0,0) && ledger.Held(0)==fresh &&
                ledger.Fit(fresh.Id,fresh.Revision,0,CellPlace.Bay,0,0,flat.Id,flat.Revision) && Bay(0)==fresh && ledger.Held(0)==flat &&
                ledger.Count(CellPlace.Bay,0,true)==1,"fitting an occupied bay exchanges the two cells");
            Verify(Near(ledger.Drain(0,1.5),1.5) && Near(fresh.Charge,full-1.5) && Bay(1).Charge==0,"one charged cell carries the load alone");
            Verify(!ledger.Fit(flat.Id,flat.Revision,0,CellPlace.Dock,0,4) && !ledger.Fit(flat.Id,flat.Revision,0,CellPlace.Bay,0,-1) &&
                ledger.Fit(flat.Id,flat.Revision,0,CellPlace.Dock,0,0) && Near(Stored(ledger),before-1.5),"swapping neither makes nor loses energy");

            // Lit segments never promise more than the cell holds.
            foreach(var (level,lit) in new[]{(0f,0),(.004f,1),(.19f,1),(.41f,2),(.62f,3),(.82f,4),(.98f,4),(1f,5)})
                Verify(FuelCellKit.Whole(new FuelCell { Charge=level*full })==lit,$"{100*level:0}% lights {lit} segments");

            // The dock and the trike line share one meter and one reserve.
            var power=new PowerSupply();
            Dock(1).Charge=full-.01;
            double stored=ledger.Stored(CellPlace.Dock,0);
            double given=ledger.Fill(CellPlace.Dock,0,power.SupplyTrike(.04,CargoTrike.KWhPerCharge));
            Verify(Near(given,.04) && Dock(1).Charge==full && Near(Dock(0).Charge,.03) &&
                Near(ledger.Stored(CellPlace.Dock,0),stored+.04) && Near(PowerSupply.CapacityKWh-power.Charge,.04/.96),
                "docked cells share the rate and the ship pays for every watt hour and the loss");
            Verify(Near(ledger.Fill(CellPlace.Dock,0,99),full-.03) && Dock(0).Charge==full && ledger.Fill(CellPlace.Dock,0,1)==0,
                "full cells refuse charge");
            power.Tick(3600,2370,false,0,0);
            double budget=power.ServiceBudget;
            Verify(budget is >5 and <6 && Near(power.SupplyTrike(99,CargoTrike.KWhPerCharge),budget*.96) &&
                Near(power.Charge,PowerSupply.CapacityKWh*.01) && power.ServiceBudget<1e-9,"the dock cannot spend the emergency reserve");

            CheckCellRaces(ledger);
        }

        static void CheckCellRaces(CellLedger ledger)
        {
            var cell=ledger.At(CellPlace.Dock,0,0);
            int seen=cell.Revision;
            Verify(ledger.Take(cell.Id,seen,2) && !ledger.Take(cell.Id,seen,1) && ledger.Held(1)==null && ledger.Held(2)==cell &&
                ledger.All.Count==4,"two pilots reach for one cell and only the first gets it");
            Verify(!ledger.Fit(cell.Id,cell.Revision,1,CellPlace.Bay,0,0) && !ledger.SetDown(cell.Id,cell.Revision,1,
                new FuelCell { Place=CellPlace.Deck, Ship=0 }),"nobody can place a cell from another pilot's hands");
            Verify(!ledger.Meter(0,cell.Id,cell.Revision,1) && cell.Charge==FuelCell.Capacity,"a ship cannot meter a cell that is no longer mounted");
            Verify(ledger.Fit(cell.Id,cell.Revision,2,CellPlace.Bay,5,1) && ledger.At(CellPlace.Bay,5,1)==cell && cell.Home==0 &&
                ledger.Meter(5,cell.Id,cell.Revision,2.5) && !ledger.Meter(0,cell.Id,cell.Revision,1) &&
                !ledger.Meter(5,cell.Id,cell.Revision,FuelCell.Capacity+.1) && !ledger.Meter(5,cell.Id,cell.Revision,double.NaN) && cell.Charge==2.5,
                "a crewmate's trike runs on the borrowed cell and meters it");

            // Both pilots saw the same empty slot. The second keeps what they hold.
            var first=ledger.At(CellPlace.Bay,0,0);
            var second=ledger.At(CellPlace.Bay,0,1);
            Verify(ledger.Take(first.Id,first.Revision,0) && ledger.Take(second.Id,second.Revision,1) &&
                ledger.Fit(first.Id,first.Revision,0,CellPlace.Bay,0,0) && !ledger.Fit(second.Id,second.Revision,1,CellPlace.Bay,0,0) &&
                ledger.Held(1)==second && ledger.At(CellPlace.Bay,0,0)==first,"a slot filled a moment ago is not swapped out again");
            int stale=first.Revision;
            Verify(ledger.Take(first.Id,stale,0) && ledger.Fit(first.Id,first.Revision,0,CellPlace.Bay,0,0) &&
                !ledger.Fit(second.Id,second.Revision,1,CellPlace.Bay,0,0,first.Id,stale) &&
                ledger.Fit(second.Id,second.Revision,1,CellPlace.Bay,0,1),"nor does an exchange go through on an old sighting");

            var spare=ledger.At(CellPlace.Dock,0,1);
            Verify(ledger.Take(spare.Id,spare.Revision,2),"guest picks up a spare");
            ledger.Depart(2,0);
            Verify(spare.Place==CellPlace.Dock && spare.Ship==0 && spare.Slot==0 && ledger.Held(2)==null && ledger.All.Count==4,
                "a pilot who drops out leaves the cell in the dock they were visiting");
            ledger.Depart(5);
            Verify(ledger.Missing(0)==cell && cell.Charge==2.5 && ledger.Recover(cell.Id,cell.Revision,0) &&
                cell.Place==CellPlace.Dock && cell.Slot==1,"a lent cell comes home when the borrower's ship leaves the session");

            var spot=new FuelCell { Place=CellPlace.Ground, World=1, East=2000, North=-300, Position=new(0,12,0) };
            Verify(ledger.Take(cell.Id,cell.Revision,0) && ledger.SetDown(cell.Id,cell.Revision,0,spot),"set a cell down on the ground");
            cell=ledger.Find(cell.Id);
            Verify(cell.Place==CellPlace.Ground && cell.Ship==-1 && cell.East==2000 && cell.Charge==2.5 && !ledger.Recover(cell.Id,cell.Revision,0),
                "it waits where it was left, still holding its charge");
            Verify(ledger.Abandon(cell.Id) && !ledger.Take(cell.Id,cell.Revision,0) && !ledger.Recover(cell.Id,cell.Revision,1) &&
                ledger.Recover(cell.Id,cell.Revision,0) && cell.Charge==2.5 && ledger.Missing(0)==null,
                "only its own ship recovers an abandoned cell, once and with the charge it had");
            Verify(ledger.Take(cell.Id,cell.Revision,0),"take it once more");
            spot.Position.y=float.NaN;
            Verify(!ledger.SetDown(cell.Id,cell.Revision,0,spot) && ledger.Held(0)==cell,"an impossible place leaves the cell in the hand");

            var copy=ledger.Snapshot();
            copy[1].Id=copy[0].Id;
            Verify(!CellLedger.Valid(copy) && !ledger.Restore(copy) && ledger.All.Count==4,"duplicate serials rejected");
            copy=ledger.Snapshot();
            int port=Array.FindIndex(copy,c=>c.Place==CellPlace.Bay);
            int starboard=Array.FindIndex(copy,port+1,c=>c.Place==CellPlace.Bay);
            copy[starboard].Slot=copy[port].Slot;
            Verify(!CellLedger.Valid(copy),"two cells cannot share a bay");
        }

        // Leaving and coming back must neither mint cells nor strand them.
        static void CheckCellReturn()
        {
            var ledger=new CellLedger();
            ledger.Issue(0);
            ledger.Issue(1);
            var brought=new System.Collections.Generic.List<int>();
            foreach(var cell in ledger.All) if(cell.Home==1) brought.Add(cell.Id);
            var lent=ledger.At(CellPlace.Dock,1,0);
            Verify(ledger.Take(lent.Id,lent.Revision,0) && ledger.Fit(lent.Id,lent.Revision,0,CellPlace.Dock,0,2),"guest's spare handed to the host");
            ledger.At(CellPlace.Bay,1,0).Charge=1.5;
            var dropped=ledger.At(CellPlace.Dock,1,1);
            Verify(ledger.Take(dropped.Id,dropped.Revision,1) && ledger.SetDown(dropped.Id,dropped.Revision,1,
                new FuelCell { Place=CellPlace.Ground, World=0, East=500, North=20, Position=new(0,9,0) }),"another left on the ground");
            int peer=1;
            for(int visit=0;visit<12;visit++)
            {
                var left=ledger.Depart(peer,-1,0);
                Verify(ledger.All.Count==6 && ledger.Find(dropped.Id).Home==0 && lent.Home==0,"what stays behind belongs to a ship that is still here");
                ledger.Return(++peer,brought,left);
                Verify(ledger.All.Count==8 && CellLedger.Valid(ledger.Snapshot()) && ledger.At(CellPlace.Bay,peer,0).Charge==1.5 &&
                    ledger.Count(CellPlace.Bay,peer)==2 && ledger.Count(CellPlace.Dock,peer)==0 && lent.Home==peer &&
                    ledger.Find(dropped.Id).Home==peer,"a returning pilot finds the same four cells, wherever they are");
            }
            Verify(ledger.Abandon(dropped.Id) && ledger.Recover(dropped.Id,ledger.Find(dropped.Id).Revision,peer),
                "and can recover the one on the ground");
            for(int home=20;home<40;home++) ledger.Issue(home);
            Verify(CellLedger.Valid(ledger.Snapshot()),"a crowd of ships never grows the list past what a guest accepts");
        }

        static void CheckCellPackets()
        {
            static byte[] Pack(FuelCell cell)
            {
                using var bytes=new MemoryStream();
                using var w=new BinaryWriter(bytes);
                CrewCells.Write(w,cell);
                return bytes.ToArray();
            }
            static bool Accept(byte[] packet,out FuelCell cell)
            {
                using var r=new BinaryReader(new MemoryStream(packet));
                return CrewCells.Read(r,out cell) && r.BaseStream.Position==packet.Length;
            }
            var sent=new FuelCell { Id=11, Home=1, Ship=-1, Revision=7, Place=CellPlace.Ground, World=2, Charge=3.25,
                East=-55123.5, North=1e6, Position=new(0,41.5f,0), Rotation=new(0,.6f,0,.8f) };
            var packet=Pack(sent);
            Verify(Accept(packet,out var got) && got.Id==11 && got.Home==1 && got.Ship==-1 && got.Revision==7 && got.World==2 &&
                got.Charge==3.25 && got.East==sent.East && got.North==sent.North && got.Position==sent.Position && got.Rotation==sent.Rotation,
                "a cell on the ground survives the wire");
            for(int n=0;n<packet.Length;n++) Verify(!Accept(packet[..n],out _),"reject partial fuel cell");
            sent.Charge=FuelCell.Capacity+.01;
            Verify(!Accept(Pack(sent),out _),"reject an overcharged cell");
            sent.Charge=1;
            sent.Place=(CellPlace)9;
            Verify(!Accept(Pack(sent),out _),"reject an unknown place");
            var ask=new CellRequest { Id=4, Revision=2, Action=CellAction.SetDown, Ship=0, Found=9, FoundRevision=3,
                Spot=new FuelCell { Place=CellPlace.Deck, Ship=0, Position=new(.2f,.1f,-14) } };
            using var reader=new BinaryReader(new MemoryStream(CrewCells.Encode(ask)));
            Verify((CrewCells.Kind)reader.ReadByte()==CrewCells.Kind.Request && CrewCells.Decode(reader,out var q) && q.Id==4 && q.Revision==2 && q.Found==9 && q.FoundRevision==3 &&
                q.Spot.Position==ask.Spot.Position && reader.BaseStream.Position==reader.BaseStream.Length,"a request carries where to set it down");
        }

        // The same channel from a guest's side, fed with a host's records.
        static void CheckCellGuest(Expedition game,CrewSession session,CrewPilot me,Action<object,string,object> set)
        {
            set(session,"IsHost",false);
            set(session,"Me",me);
            var cells=new CrewCells(session,game);
            var ledger=game.Cells.Ledger;
            var host=new CellLedger();
            host.Issue(0);
            host.Issue(1);
            bool Hear(int source,CrewCells.Kind kind,params FuelCell[] list)
            {
                using var r=new BinaryReader(new MemoryStream(CrewCells.Encode(kind,list)));
                return cells.Receive(source,r)!=Verdict.Malformed && r.BaseStream.Position==r.BaseStream.Length;
            }
            Verify(ledger.All.Count==4 && ledger.Count(CellPlace.Bay,1)==2,"a guest names its own cells before the first exchange");
            host.At(CellPlace.Bay,1,0).Charge=2;
            Verify(!Hear(2,CrewCells.Kind.All,host.Snapshot()) && ledger.All.Count==4,"only the host describes the cells");
            Verify(Hear(0,CrewCells.Kind.All,host.Snapshot()) && ledger.All.Count==8 && ledger.At(CellPlace.Bay,1,0).Charge==2 &&
                ledger.Count(CellPlace.Bay,0)==2,"first sync takes the host's reading");
            ledger.At(CellPlace.Bay,1,0).Charge=1;
            Verify(Hear(0,CrewCells.Kind.All,host.Snapshot()) && ledger.At(CellPlace.Bay,1,0).Charge==1,
                "later sync keeps the guest's own meter");
            var docked=host.At(CellPlace.Dock,1,0);
            Verify(host.Take(docked.Id,docked.Revision,0) && Hear(0,CrewCells.Kind.State,docked.Copy()) &&
                ledger.Held(0)?.Id==docked.Id && ledger.At(CellPlace.Dock,1,0)==null && ledger.All.Count==8,
                "another pilot's hands empty the guest's own slot");
            var twice=host.Snapshot();
            twice[1].Slot=twice[0].Slot;
            Verify(!Hear(0,CrewCells.Kind.All,twice) && ledger.All.Count==8,"a contradictory session is rejected whole");
            host.Depart(0,1);
            Verify(Hear(0,CrewCells.Kind.All,host.Snapshot()) && ledger.All.Count==host.All.Count && ledger.Held(0)==null,
                "cells that left with a ship disappear for everyone");
        }

        // The host's decisions with two guests aboard, over a transport that
        // was never opened. Restores the caller's session afterwards.
        internal static void CheckCellAuthority(Expedition game)
        {
            const BindingFlags fields=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            void Set(object target,string name,object value)
            {
                var property=target.GetType().GetProperty(name,fields);
                if(property!=null) property.SetValue(target,value);
                else target.GetType().GetField(name,fields).SetValue(target,value);
            }
            var before=game.Crew;
            var held=game.Cells.Ledger.Snapshot();
            var session=new CrewSession(game);
            CrewPilot Join(int peer,ShipType ship,double north)
            {
                var pilot=new CrewPilot { Peer=peer, Leader=0, Aboard=peer, Dock=peer, Name="Pilot", Ship=ship.Id };
                pilot.Frame.Rotation=pilot.Frame.Facing=Quaternion.identity;
                pilot.Frame.Longitude=north/OceanWorld.Radius;
                return pilot;
            }
            var me=Join(0,ShipType.Dray,0);
            var first=Join(1,ShipType.Dray,60);
            var second=Join(2,ShipType.Kestrel,-60);
            try
            {
                Set(session,"link",new CrewTransport());
                Set(session,"IsHost",true);
                Set(session,"Me",me);
                Set(session,"Pilots",new[]{me,first,second});
                Set(game,"Crew",session);
                var bikes=new CrewTrikes(session,game);
                var cells=new CrewCells(session,game);
                Set(session,"channels",new CrewReplica[]{bikes,cells});
                bikes.Channel=0;
                cells.Channel=1;
                var ledger=game.Cells.Ledger;
                cells.Joined(1);
                cells.Joined(2);
                Verify(ledger.All.Count==10 && ledger.Count(CellPlace.Dock,1)==2 && ledger.Count(CellPlace.Dock,2)==0,
                    "the arriving Dray brings six cells and a Kestrel brings none");
                bool Ask(CrewPilot who,CellRequest q)
                {
                    int revision=ledger.Find(q.Id).Revision;
                    using var r=new BinaryReader(new MemoryStream(CrewCells.Encode(q)));
                    Verify(cells.Receive(who.Peer,r)==Verdict.Applied,"well-formed request accepted by the channel");
                    return ledger.Find(q.Id).Revision!=revision;
                }
                CellRequest Take(FuelCell c) => new() { Id=c.Id, Revision=c.Revision, Action=CellAction.Take };
                var spare=ledger.At(CellPlace.Dock,0,0);
                first.Aboard=second.Aboard=0;
                var beside=ShipType.Dray.Garage.Cells+new Vector3(1.1f,-1.2f,0);
                first.Frame.Feet=beside+Vector3.back*9;
                second.Frame.Feet=beside+Vector3.forward*.4f;
                Verify(!Ask(first,Take(spare)) && spare.Place==CellPlace.Dock,"a guest across the ship cannot take a docked cell");
                first.Frame.Feet=beside;
                first.Frame.Seated=true;
                Verify(!Ask(first,Take(spare)),"nor can a seated one");
                first.Frame.Seated=false;
                var grab=Take(spare);
                Verify(Ask(first,grab) && !Ask(second,grab) && ledger.Held(1)==spare && ledger.Held(2)==null,
                    "both guests ask for the same cell and the host gives it to the first");
                var other=ledger.At(CellPlace.Dock,0,1);
                Verify(Ask(second,Take(other)) && ledger.Held(2)==other,"the second guest takes the next one");
                Verify(!Ask(second,new CellRequest { Id=spare.Id, Revision=spare.Revision, Action=CellAction.Fit, Place=CellPlace.Dock, Ship=0, Slot=0 }),
                    "a guest cannot dock what another is holding");

                // Rescue the first guest's trike, parked outside their own ship.
                var pose=new CrewTrikes.Pose { Position=new(6,-.4f,-30), Rotation=Quaternion.identity, Air=10 };
                using(var r=new BinaryReader(new MemoryStream(pose.Write())))
                {
                    first.Aboard=1;
                    Verify(bikes.Receive(1,r)==Verdict.Applied,"stranded trike reported outside its ship");
                }
                CrewCoordinates.Relative(me.Frame,first.Frame,out var offset,out var turn);
                second.Frame.Outside=true;
                second.Frame.Feet=offset+turn*new Vector3(7,-.5f,-30);
                var flat=ledger.At(CellPlace.Bay,1,1);
                var swap=new CellRequest { Id=other.Id, Revision=other.Revision, Action=CellAction.Fit, Place=CellPlace.Bay, Ship=1, Slot=1,
                    Found=flat.Id, FoundRevision=flat.Revision };
                Verify(Ask(second,swap) && ledger.At(CellPlace.Bay,1,1)==other && ledger.Held(2)==flat,
                    "a crewmate walks over and swaps a cell in the stranded trike");
                using(var w=new MemoryStream())
                using(var meter=new BinaryWriter(w))
                {
                    meter.Write((byte)CrewCells.Kind.Meter);
                    meter.Write((byte)2);
                    meter.Write(other.Id); meter.Write(other.Revision); meter.Write(1.5);
                    meter.Write(flat.Id); meter.Write(flat.Revision); meter.Write(0d);
                    using var r=new BinaryReader(new MemoryStream(w.ToArray()));
                    Verify(cells.Receive(1,r)==Verdict.Applied && other.Charge==1.5 && flat.Charge==FuelCell.Capacity,
                        "the rider's ship meters what is fitted, not what has been taken");
                }
                pose.Riding=true;
                using(var r=new BinaryReader(new MemoryStream(pose.Write()))) Verify(bikes.Receive(1,r)==Verdict.Applied,"rider mounts");
                swap=new CellRequest { Id=flat.Id, Revision=flat.Revision, Action=CellAction.Fit, Place=CellPlace.Bay, Ship=1, Slot=1,
                    Found=other.Id, FoundRevision=other.Revision };
                Verify(!Ask(second,swap),"cells stay put under a rider");
                Set(session,"Me",second);
                Verify(cells.Request(swap)==CellRefusal.Ridden && FuelCells.Explain(CellRefusal.Ridden).Contains("in use"),
                    "a refusal says why");
                Set(session,"Me",me);

                cells.Tick(.1f,true);
                Set(session,"Pilots",new[]{me,first});
                cells.Left(2);
                Verify(flat.Place==CellPlace.Dock && flat.Ship==0 && ledger.All.Count==10,"disconnecting while carrying leaves the cell in the host's dock");
                Set(session,"Pilots",new[]{me});
                cells.Left(1);
                Verify(ledger.All.Count==5 && other.Place==CellPlace.Lost && spare.Place==CellPlace.Lost && ledger.Missing(0)!=null && flat.Home==0,
                    "a ship that leaves takes its own cells and freight returns the lent ones");
                CheckCellGuest(game,session,first,Set);
            }
            finally
            {
                Set(game,"Crew",before);
                game.Cells.Ledger.Restore(held);
            }
        }
    }
}
