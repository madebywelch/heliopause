using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // The host owns the only ledger. Guests ask it to move a cell and meter
    // the charge of those mounted in their own ship. Two hands on one cell
    // arrive in some order, and the second finds a newer revision.
    internal sealed class CrewCells : CrewReplica
    {
        internal enum Kind : byte { Request, Meter, State, All, Refused }
        const int CellBytes=72, MeterBytes=16, RequestBytes=24;
        // Generous over the walker's own reach. Poses arrive 15 times a second.
        float Reach(int peer) => PilotEffects.CellReach(game?.PilotRanks(peer).reach??0)+1;
        const float MeterEvery=.2f, Patience=1.5f;
        // The host knows every charge at once. The others only read a gauge.
        const float GaugeEvery=1;
        readonly Dictionary<int,(int revision,double charge)> sent=new();
        readonly Dictionary<int,int> decks=new();
        readonly List<FuelCell> batch=new();
        // A reserved seat still owns its live cells. Only Left sets a departure
        // list, which can be empty when the pilot lent every cell.
        readonly Dictionary<int,(IReadOnlyList<int> brought,IReadOnlyList<FuelCell> left)> guests=new();
        readonly Dictionary<int,double> pending=new();
        bool receivedLedger;
        readonly Func<FuelCell,bool> attended;
        float meterAt, waiting;
        bool reaching;
        internal readonly CellLedger Ledger;

        internal CrewCells(CrewSession crew,Expedition game):base(crew,game)
        {
            attended=Attended;
            Ledger=game?.Cells.Ledger??new CellLedger();
            game?.Cells.Join(crew.Me.Trike);
        }

        internal static void Write(BinaryWriter w,FuelCell c)
        {
            w.Write(c.Id); w.Write(c.Home); w.Write(c.Ship); w.Write(c.Revision);
            w.Write((byte)c.Place); w.Write((ushort)c.Slot); w.Write((byte)c.World);
            w.Write(c.Charge); w.Write(c.East); w.Write(c.North);
            w.Write(c.Position.x); w.Write(c.Position.y); w.Write(c.Position.z);
            w.Write(c.Rotation.x); w.Write(c.Rotation.y); w.Write(c.Rotation.z); w.Write(c.Rotation.w);
        }

        internal static bool Read(BinaryReader r,out FuelCell c)
        {
            c=null;
            if(r.BaseStream.Length-r.BaseStream.Position<CellBytes) return false;
            c=new FuelCell { Id=r.ReadInt32(), Home=r.ReadInt32(), Ship=r.ReadInt32(), Revision=r.ReadInt32(),
                Place=(CellPlace)r.ReadByte(), Slot=r.ReadUInt16(), World=r.ReadByte(),
                Charge=r.ReadDouble(), East=r.ReadDouble(), North=r.ReadDouble(),
                Position=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),
                Rotation=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()) };
            return c.Valid;
        }

        internal static byte[] Encode(in CellRequest q)
        {
            using var bytes=new MemoryStream(RequestBytes+1+CellBytes);
            using var w=new BinaryWriter(bytes);
            w.Write((byte)Kind.Request);
            w.Write(q.Id); w.Write(q.Revision);
            w.Write((byte)q.Action); w.Write((byte)q.Place); w.Write((ushort)q.Slot); w.Write(q.Ship);
            w.Write(q.Found); w.Write(q.FoundRevision);
            if(q.Action is CellAction.SetDown or CellAction.Spill)
            {
                var spot=q.Spot.Copy();
                spot.Id=q.Id; // Only the place is read. The rest has to be well formed.
                Write(w,spot);
            }
            return bytes.ToArray();
        }

        internal static bool Decode(BinaryReader r,out CellRequest q)
        {
            q=default;
            if(r.BaseStream.Length-r.BaseStream.Position<RequestBytes) return false;
            q=new CellRequest { Id=r.ReadInt32(), Revision=r.ReadInt32(), Action=(CellAction)r.ReadByte(),
                Place=(CellPlace)r.ReadByte(), Slot=r.ReadUInt16(), Ship=r.ReadInt32(), Found=r.ReadInt32(), FoundRevision=r.ReadInt32() };
            if(q.Id<=0 || q.Revision<0 || q.Action>CellAction.Spill || q.Place>CellPlace.Home) return false;
            return q.Action is not (CellAction.SetDown or CellAction.Spill) || Read(r,out q.Spot);
        }

        internal static byte[] Encode(Kind kind,IReadOnlyList<FuelCell> list)
        {
            using var bytes=new MemoryStream(2+CellBytes*list.Count);
            using var w=new BinaryWriter(bytes);
            w.Write((byte)kind);
            w.Write((byte)list.Count);
            foreach(var cell in list) Write(w,cell);
            return bytes.ToArray();
        }

        // A guest hears later if the host says no.
        internal CellRefusal Request(in CellRequest q)
        {
            if(crew.IsHost) return Decide(crew.Me,q);
            // Hands wait for an answer. What fell out of a door has already gone.
            if(q.Action!=CellAction.Spill)
            {
                if(Time.unscaledTime<waiting) return CellRefusal.None;
                waiting=Time.unscaledTime+Patience;
            }
            reaching=q.Action is not (CellAction.Recover or CellAction.Spill);
            // The host checks the reach of a suit it saw a moment ago, and
            // hands over the charge it was last told.
            Meter();
            Send(Encode(q),0);
            return CellRefusal.None;
        }

        CellRefusal Decide(CrewPilot actor,in CellRequest q)
        {
            var no=Allowed(actor,q);
            return no==CellRefusal.None?Ledger.Commit(actor.Peer,q):no;
        }

        internal override void Tick(float dt,bool publish)
        {
            if(!publish) return;
            bool meter=Time.unscaledTime>=meterAt;
            if(meter) meterAt=Time.unscaledTime+(crew.IsHost?GaugeEvery:MeterEvery);
            if(!crew.IsHost) { if(meter) Meter(); return; }
            foreach(var pilot in crew.Pilots) decks[pilot.Peer]=pilot.Aboard;
            Ledger.Abandon(attended);
            batch.Clear();
            foreach(var cell in Ledger.All)
                // A cell in a home feeds it day and night. One percent is news enough.
                if(!sent.TryGetValue(cell.Id,out var last) || last.revision!=cell.Revision ||
                    meter && Math.Abs(last.charge-cell.Charge)>(cell.Place==CellPlace.Home?FuelCell.Capacity*.01:0)) batch.Add(cell);
            bool removed=sent.Count+Fresh()>Ledger.All.Count;
            if(removed) sent.Clear();
            foreach(var cell in removed?Ledger.All:batch) sent[cell.Id]=(cell.Revision,cell.Charge);
            if(removed) Send(Encode(Kind.All,Ledger.All));
            else if(batch.Count>0) Send(Encode(Kind.State,batch));
        }

        int Fresh()
        {
            int n=0;
            foreach(var cell in batch) if(!sent.ContainsKey(cell.Id)) n++;
            return n;
        }

        // Any ship still on that world can go back for it.
        bool Attended(FuelCell cell)
        {
            foreach(var pilot in crew.Pilots)
                if(pilot.Frame.World==cell.World && !pilot.Frame.Orbit && !pilot.Frame.Lost) return true;
            return false;
        }

        void Meter()
        {
            if(!receivedLedger) return;
            batch.Clear();
            foreach(var cell in Ledger.All)
                if(cell.Mounted && cell.Ship==crew.LocalPeer &&
                    (!sent.TryGetValue(cell.Id,out var last) || last!=(cell.Revision,cell.Charge))) batch.Add(cell);
            if(batch.Count==0) return;
            using var bytes=new MemoryStream(2+MeterBytes*batch.Count);
            using var w=new BinaryWriter(bytes);
            w.Write((byte)Kind.Meter);
            w.Write((byte)batch.Count);
            foreach(var cell in batch)
            {
                sent[cell.Id]=(cell.Revision,cell.Charge);
                w.Write(cell.Id); w.Write(cell.Revision); w.Write(cell.Charge);
            }
            Send(bytes.ToArray(),0);
        }

        // Only the host opens these readings. Keep absent ships off the live
        // ledger until their pilots reclaim their numbers.
        internal void Resume(GuestReading[] readings)
        {
            if(readings==null) return;
            foreach(var reading in readings) pending.Add(reading.Id,reading.Charge);
        }

        internal GuestReading[] Readings()
        {
            var charges=new Dictionary<int,double>(pending);
            foreach(var guest in guests.Values)
                foreach(var cell in guest.left??Array.Empty<FuelCell>()) RememberCharge(cell);
            foreach(var cell in Ledger.All) RememberCharge(cell);
            if(charges.Count==0) return null;
            var readings=new GuestReading[charges.Count];
            int i=0;
            foreach(var pair in charges) readings[i++]=new GuestReading { Id=pair.Key, Charge=pair.Value };
            return readings;

            void RememberCharge(FuelCell cell)
            {
                if(CellLedger.Issuer(cell.Id)>0) charges[cell.Id]=cell.Charge;
            }
        }

        internal override void Joined(int peer)
        {
            // A returning pilot gets their own cells back instead of four more.
            if(Pilot(peer) is { Trike:true } pilot)
            {
                if(guests.TryGetValue(peer,out var known))
                {
                    if(known.left!=null) Ledger.Return(peer,known.brought,known.left);
                }
                else
                {
                    Ledger.Issue(peer);
                    Ledger.Equip(peer,1);
                    foreach(var cell in Ledger.All)
                        if(cell.Home==peer && pending.Remove(cell.Id,out double charge)) cell.Charge=charge;
                }
                Remember(pilot);
            }
            Send(Encode(Kind.All,Ledger.All),peer);
        }

        internal override void Left(int peer)
        {
            if(!crew.IsHost) return;
            int heir=-1;
            foreach(var pilot in crew.Pilots) if(pilot.Peer!=peer && pilot.Trike) { heir=pilot.Peer; break; }
            var left=Ledger.Depart(peer,decks.TryGetValue(peer,out int deck) && Pilot(deck)?.Trike==true ? deck : -1,heir,keepSockets:game==null);
            decks.Remove(peer);
            if(guests.TryGetValue(peer,out var known)) guests[peer]=(known.brought,left);
        }

        void Remember(CrewPilot pilot)
        {
            var own=new List<int>(CellLedger.Issued);
            if(guests.TryGetValue(pilot.Peer,out var known))
                foreach(int id in known.brought) if(Ledger.Find(id)!=null) own.Add(id);
            foreach(var cell in Ledger.All) if(cell.Home==pilot.Peer && !own.Contains(cell.Id)) own.Add(cell.Id);
            guests[pilot.Peer]=(own,null);
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            var kind=(Kind)r.ReadByte();
            if(crew.IsHost)
            {
                var pilot=Pilot(source);
                if(kind==Kind.Request)
                {
                    if(!Decode(r,out var q)) return Verdict.Malformed;
                    var no=pilot==null?CellRefusal.Moved:Decide(pilot,q);
                    if(no!=CellRefusal.None) Send(new[]{(byte)Kind.Refused,(byte)no},source);
                    return Verdict.Applied;
                }
                if(kind!=Kind.Meter) return Verdict.Malformed;
                for(int n=r.ReadByte();n>0;n--)
                {
                    int id=r.ReadInt32(),revision=r.ReadInt32();
                    double charge=r.ReadDouble();
                    if(!(charge is >=0 and <=FuelCell.Capacity)) return Verdict.Malformed;
                    // It may have changed hands while this was on its way.
                    Ledger.Meter(source,id,revision,charge);
                }
                return Verdict.Applied;
            }
            if(source!=0) return Verdict.Malformed;
            if(kind==Kind.Refused)
            {
                waiting=0;
                game.Cells.Refused();
                var no=(CellRefusal)r.ReadByte();
                if(reaching) game.CrewNotice(FuelCells.Explain(no));
                return Verdict.Applied;
            }
            if(kind is not (Kind.State or Kind.All)) return Verdict.Malformed;
            batch.Clear();
            for(int n=r.ReadByte();n>0;n--)
            {
                if(!Read(r,out var cell)) return Verdict.Malformed;
                batch.Add(cell);
            }
            if(kind==Kind.All ? !CellLedger.Valid(batch) : batch.Count==0) return Verdict.Malformed;
            if(kind==Kind.All) Ledger.Retain(batch);
            // Our own meter is ahead of the copy that has been to the host.
            foreach(var cell in batch) if(!Ledger.Follow(cell,receivedLedger && cell.Ship==crew.LocalPeer)) return Verdict.Malformed;
            if(kind==Kind.All) receivedLedger=true;
            waiting=0;
            return Verdict.Applied;
        }

        CellRefusal Allowed(CrewPilot actor,in CellRequest q)
        {
            var cell=Ledger.Find(q.Id);
            var deck=Pilot(actor.Aboard);
            if(cell==null || deck==null || actor.Frame.Lost) return CellRefusal.Moved;
            if(q.Action==CellAction.Recover) return actor.Trike && actor.FreightLanded?CellRefusal.None:CellRefusal.Room;
            if(q.Action==CellAction.Spill)
                return cell.Place==CellPlace.Deck ? cell.Ship==actor.Peer ? CellRefusal.None : CellRefusal.Reach :
                    cell.Place==CellPlace.Hands && Pilot(cell.Ship)?.Aboard==actor.Peer ? CellRefusal.None : CellRefusal.Moved;
            var bikes=crew.Get<CrewTrikes>();
            if(actor.Frame.Seated || bikes?.Riding(actor.Peer)==true) return CellRefusal.Seated;
            if(q.Action==CellAction.Take)
            {
                foreach(var pilot in crew.Pilots)
                    foreach(var job in pilot.Freight)
                        if(job.Stage==FreightStage.Carried && job.Carrier==actor.Peer) return CellRefusal.Hands;
                if(cell.Place==CellPlace.Hands) return CellRefusal.Taken;
                if(cell.Place==CellPlace.Lost) return CellRefusal.Moved;
                if(cell.Place==CellPlace.Bay && Ridden(cell.Ship,cell.Slot)) return CellRefusal.Ridden;
                return Near(actor,deck,cell)?CellRefusal.None:CellRefusal.Reach;
            }
            if(q.Action==CellAction.Fit && q.Place==CellPlace.Home)
                return crew.Get<CrewHomes>().Socket(actor.Peer,q.Slot,Reach(actor.Peer));
            if(q.Action==CellAction.Fit)
            {
                if(Pilot(q.Ship) is not CrewPilot ship || !ship.Trike) return CellRefusal.Room;
                if(q.Place==CellPlace.Bay && Ridden(q.Ship,q.Slot)) return CellRefusal.Ridden;
                return Near(actor,deck,new FuelCell { Place=q.Place, Ship=q.Ship, Slot=q.Slot })?CellRefusal.None:CellRefusal.Reach;
            }
            if(q.Spot==null || (q.Spot.Place==CellPlace.Ground ? !actor.Frame.Outside : q.Spot.Ship!=actor.Aboard)) return CellRefusal.Room;
            return Near(actor,deck,q.Spot)?CellRefusal.None:CellRefusal.Reach;
        }

        bool Ridden(int ship,int slot) => game!=null ? game.Cells.Ridden(ship,slot) :
            crew.Get<CrewTrikes>()?.TryPose(ship,slot/CellLedger.Bays,out var pose)==true && pose.Riding;

        // Resolve everything in the deck frame the actor's feet are sent in.
        bool Near(CrewPilot actor,CrewPilot deck,FuelCell at)
        {
            float reach=Reach(actor.Peer);
            Vector3 p;
            if(at.Place==CellPlace.Home) return crew.Get<CrewHomes>().Socket(actor.Peer,at.Slot,reach)==CellRefusal.None;
            if(at.Place==CellPlace.Ground)
            {
                ref var f=ref deck.Frame;
                if(f.World!=at.World || f.Orbit) return false;
                var offset=FreightRoute.Offset(at.World,f.Latitude,f.Longitude,at.East,at.North);
                p=Quaternion.Inverse(f.Rotation.normalized)*new Vector3(offset.x,(float)(at.Position.y-f.Altitude),offset.y);
            }
            else
            {
                if(at.Place==CellPlace.Bay)
                {
                    if(at.Slot<0 || crew.Get<CrewTrikes>()?.TryPose(at.Ship,at.Slot/CellLedger.Bays,out var bike)!=true) return false;
                    if(bike.Left)
                        return bike.In(deck.Frame,out var stand) && Within(stand.position+stand.rotation*VehicleSpec.Of(bike.Kind).Cells[at.Slot%CellLedger.Bays].position);
                    p=bike.Position+bike.Rotation*VehicleSpec.Of(bike.Kind).Cells[at.Slot%CellLedger.Bays].position;
                }
                else if(at.Place==CellPlace.Dock)
                {
                    if((uint)at.Slot>=CellLedger.Slots) return false;
                    if(Pilot(at.Ship)?.Hull.Garage is not VehicleHold hold) return false;
                    p=hold.Cells+CellDock.Facing*CellDock.Seat(at.Slot);
                }
                else p=at.Position;
                if(at.Ship!=deck.Peer)
                {
                    if(Pilot(at.Ship) is not CrewPilot ship ||
                        !CrewCoordinates.Relative(deck.Frame,ship.Frame,out var offset,out var turn)) return false;
                    p=offset+turn*p;
                }
            }
            return Within(p);
            bool Within(Vector3 to) => (to-actor.Frame.Feet-Vector3.up*.9f).sqrMagnitude<=reach*reach;
        }
    }
}
