using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // A guest can ask for an action on their own rig. The host finds the
    // deposit from the last accepted ship pose, advances the pump and sends
    // the resulting tank and drawdown together. No guest writes a quantity.
    internal sealed class CrewWells : CrewReplica
    {
        // Host records are distinct from every one-byte pilot order.
        enum Report : byte { Taken=128, Reset, Bed, Rig, Ready, Pillow }
        sealed class Rig
        {
            internal string Pilot;
            internal WellState State, Sent;
            internal float Pending;
        }
        readonly Dictionary<int,Rig> ships=new();
        readonly Dictionary<string,int> captains=new();
        float waiting;
        internal bool Awaiting => waiting>Time.unscaledTime;
        internal bool Taken {get;private set;}
        internal CrewWells(CrewSession crew,Expedition game):base(crew,game)
        {
            if(!crew.IsHost) { Interrupted(); return; }
            game.Drill.Store.Availability+=ChangedBed;
            if(game.Hull==ShipType.Turnstone) ships.Add(crew.LocalPeer,new Rig());
        }

        // A replacement line starts from a fresh Reset, even if the last
        // line broke partway through a replay.
        internal void Interrupted()
        {
            game.Drill.Store.Survey=PoolStore.Replay.Waiting;
        }

        public override void Dispose()
        {
            if(crew.IsHost) game.Drill.Store.Availability-=ChangedBed;
            else game.Drill.Store.Survey=PoolStore.Replay.Local;
        }

        void ChangedBed(Pool bed,int used) => Send(BedReport(bed,used));

        // The expedition keeps its first seep even if the berth was surveyed
        // elsewhere on reload. Usually both sides already know the address.
        static byte[] Reset(in Pool first)
        {
            if(!first.Seep || first.Key==Drilling.Starter(LandingSite.Host).Key) return new[]{(byte)Report.Reset};
            using var stream=new MemoryStream(9);
            using var w=new BinaryWriter(stream);
            w.Write((byte)Report.Reset);
            w.Write(first.East);
            w.Write(first.North);
            return stream.ToArray();
        }

        static byte[] BedReport(in Pool bed,int used)
        {
            using var stream=new MemoryStream(15);
            using var w=new BinaryWriter(stream);
            w.Write((byte)Report.Bed);
            w.Write((byte)bed.Kind); w.Write(bed.East); w.Write(bed.North); w.Write(bed.Seep);
            w.Write(used);
            return stream.ToArray();
        }

        GroundPump last;
        float lastDrop;
        bool lastShake;
        Vector3 lastLead;

        void Pillow(int to=-1)
        {
            var drill=game.Drill;
            var kit=drill.Portable;
            if(to<0)
            {
                if(!kit.Set && !last.Set) return;
                if(last.Set && kit.Set && last.Site.Same(kit.Site) && last.Bed.Key==kit.Bed.Key &&
                    last.Intake==kit.Intake && last.Grams==kit.Grams && last.Plugged==kit.Plugged &&
                    lastDrop==drill.Drop && lastShake==drill.Shake && (lastLead-drill.Lead).sqrMagnitude<.01f) return;
                last=kit;
                lastDrop=drill.Drop;
                lastShake=drill.Shake;
                lastLead=drill.Lead;
            }
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Report.Pillow);
            if(kit.Set)
            {
                var site=kit.Site;
                w.Write(site.East); w.Write(site.North); w.Write(site.Level);
                w.Write(site.Pose.x); w.Write(site.Pose.y); w.Write(site.Pose.z); w.Write(site.Pose.w);
                w.Write(kit.Intake.x); w.Write(kit.Intake.y); w.Write(kit.Intake.z);
                w.Write(kit.Grams); w.Write(kit.Plugged);
                w.Write((byte)kit.Bed.Kind); w.Write(kit.Bed.East); w.Write(kit.Bed.North); w.Write(kit.Bed.Seep);
                w.Write(drill.Store.Used(kit.Bed));
                w.Write(drill.Drop); w.Write(drill.Shake);
                w.Write(drill.Lead.x); w.Write(drill.Lead.y); w.Write(drill.Lead.z);
            }
            Send(stream.ToArray(),to);
        }

        Verdict ReadPillow(BinaryReader r)
        {
            var drill=game.Drill;
            if(r.BaseStream.Length==1) { drill.Portable=default; return Verdict.Applied; }
            if(r.BaseStream.Length!=85) return Verdict.Malformed;
            var site=new Perch { East=r.ReadDouble(),North=r.ReadDouble(),Level=r.ReadSingle(),
                Pose=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()) };
            var kit=new GroundPump { Set=true,Site=site,Intake=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),
                Grams=r.ReadInt32(),Plugged=r.ReadBoolean(),
                Bed=new Pool { Kind=r.ReadByte(),East=r.ReadInt32(),North=r.ReadInt32(),Seep=r.ReadBoolean() } };
            int used=r.ReadInt32();
            float drop=r.ReadSingle();
            bool shake=r.ReadBoolean();
            var lead=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            if(!kit.Valid || used<0 || used>kit.Bed.Stock || !(drop is >=0 and <=400) ||
                !(lead.magnitude<=HomeCable.Length+.01f)) return Verdict.Malformed;
            drill.Portable=kit;
            drill.Drop=drop;
            drill.Shake=shake;
            drill.Lead=lead;
            if(kit.Laid) drill.Store.SetUsed(kit.Bed,used);
            return Verdict.Applied;
        }

        internal WellState See(int peer) => peer==crew.LocalPeer ? game.Drill.Own :
            ships.TryGetValue(peer,out var rig) ? rig.State : default;

        internal bool Request(WellOrder order)
        {
            if(Awaiting || Taken || crew.IsHost) return false;
            waiting=Time.unscaledTime+3;
            Send(new[]{(byte)order},0);
            return true;
        }

        internal override void Joined(int peer)
        {
            if(!crew.IsHost) return;
            // Saved beds can predate the current survey, including idle
            // drills with zero drawdown. Replay those and newly dry beds.
            Send(Reset(game.Drill.Finder.First),peer);
            foreach(var bed in game.Drill.Finder.Known)
            {
                int used=game.Drill.Store.Used(bed);
                if(used<bed.Stock) Send(BedReport(bed,used),peer);
            }
            foreach(var row in game.Drill.Store.Capture())
                if(row.Grams==row.Bed.Stock) Send(BedReport(row.Bed,row.Grams),peer);
            if(Pilot(peer) is { } pilot && pilot.Hull==ShipType.Turnstone && !ships.ContainsKey(peer))
            {
                // As with home stores, returning guests are known by pilot
                // name. A second pilot cannot spend the same load.
                if(!captains.TryAdd(pilot.Name,peer)) Send(new[]{(byte)Report.Taken},peer);
                else
                {
                    game.Drill.Visitors.TryGetValue(pilot.Name,out var state);
                    if(state.Running) state.Phase=Pump.Stopped;
                    ships.Add(peer,new Rig { Pilot=pilot.Name, State=game.Drill.Measured(state) });
                }
            }
            foreach(var pair in ships) Tell(pair.Key,peer);
            Pillow(peer);
            // History can take several frames to deliver. An empty bed list
            // is authoritative only after the last record has arrived.
            Send(new[]{(byte)Report.Ready},peer);
        }

        internal override void Left(int peer)
        {
            if(ships.Remove(peer,out var rig) && rig.Pilot!=null)
            {
                captains.Remove(rig.Pilot);
                game.Drill.Visitors[rig.Pilot]=rig.State;
            }
        }

        static bool Changed(in WellState a,in WellState b) => a.Phase!=b.Phase || a.Clock!=b.Clock ||
            a.Grams!=b.Grams || a.Front!=b.Front || a.Used!=b.Used || a.Throttled!=b.Throttled || a.Returning!=b.Returning;

        CrewFrame Frame(CrewPilot pilot)
        {
            var f=pilot.Frame;
            f.Landed&=pilot.Heard && !pilot.Away && pilot.Aboard==pilot.Peer &&
                (crew.Get<CrewDamage>()?.For(pilot.Peer)?.LostGear??0)==0;
            return f;
        }

        internal override void Tick(float dt,bool publish)
        {
            if(!crew.IsHost) return;
            if(publish) Pillow();
            if(crew.Visiting && game.Drill.Own.Running) game.Drill.Own.Phase=Pump.Stopped;
            foreach(var pair in ships)
            {
                var rig=pair.Value;
                if(pair.Key==crew.LocalPeer || !rig.State.Running || Pilot(pair.Key) is not CrewPilot pilot) continue;
                if(pilot.Away || pilot.Aboard!=pair.Key) rig.State.Phase=Pump.Stopped;
                else game.Drill.Run(ref rig.State,Frame(pilot),dt,ref rig.Pending,GroundTool.Clock(game));
                if(!rig.State.Attached) game.Drill.Visitors[rig.Pilot]=rig.State;
            }

            // A later pump can take the last gram, or give some back.
            // Read all gauges after settling the transfers in host order.
            foreach(var pair in ships)
            {
                int peer=pair.Key;
                var rig=pair.Value;
                if(peer==crew.LocalPeer) rig.State=game.Drill.Own=game.Drill.Measured(game.Drill.Own);
                else if(rig.State.Attached) game.Drill.Visitors[rig.Pilot]=rig.State=game.Drill.Measured(rig.State);
                if(publish && Changed(rig.State,rig.Sent))
                {
                    Tell(peer);
                    rig.Sent=rig.State;
                }
            }
        }

        void Tell(int peer,int to=-1)
        {
            Send(Encode(peer,game.Drill.Measured(See(peer))),to);
        }

        internal static byte[] Encode(int peer,in WellState ship)
        {
            using var stream=new MemoryStream(48);
            using var w=new BinaryWriter(stream);
            w.Write((byte)Report.Rig);
            w.Write((ushort)peer);
            w.Write((byte)ship.Bed.Kind);
            w.Write(ship.Bed.East); w.Write(ship.Bed.North); w.Write(ship.Bed.Seep);
            w.Write((byte)ship.Kind); w.Write(ship.Grams); w.Write(ship.Used);
            w.Write(ship.Clock); w.Write(ship.Front);
            w.Write((byte)ship.Phase); w.Write(ship.Throttled); w.Write(ship.Returning);
            return stream.ToArray();
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            if(crew.IsHost)
            {
                var order=(WellOrder)r.ReadByte();
                if(order>WellOrder.Return || r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
                if(!ships.TryGetValue(source,out var rig) || Pilot(source) is not CrewPilot p ||
                    p.Hull!=ShipType.Turnstone || p.Away || p.Aboard!=source) return Verdict.Ignored;
                // Only the host-accepted deck pose can put a walking owner at the controls.
                bool station=p.Frame.Seated || p.Heard && !p.Frame.Floating && !p.Frame.Lost && p.Frame.Power>0 &&
                    Drilling.AtConsole(p.Frame.Feet) && crew.Get<CrewSystems>()?.IsOn(source,"Instruments",false)==true;
                bool done=station && !p.Frame.Outside && game.Drill.Ask(ref rig.State,Frame(p),order);
                game.Drill.Visitors[rig.Pilot]=rig.State;
                Tell(source,source);
                return done ? Verdict.Applied : Verdict.Ignored;
            }

            if(source!=0) return Verdict.Malformed;
            switch((Report)r.ReadByte())
            {
                case Report.Pillow: return ReadPillow(r);
                case Report.Taken when r.BaseStream.Length==1:
                    Taken=true;
                    return Verdict.Applied;
                case Report.Reset when r.BaseStream.Length is 1 or 9:
                    var first=r.BaseStream.Length==1 ? Drilling.Starter(LandingSite.Host) :
                        new Pool { Kind=Pool.Oil, Seep=true, East=r.ReadInt32(), North=r.ReadInt32() };
                    if(first.Kind!=0 && !first.Valid) return Verdict.Malformed;
                    game.Drill.Finder.First=first;
                    game.Drill.Store.Restore(null);
                    game.Drill.Store.Survey=PoolStore.Replay.Receiving;
                    return Verdict.Applied;
                case Report.Ready when r.BaseStream.Length==1 && game.Drill.Store.Survey==PoolStore.Replay.Receiving:
                    game.Drill.Store.Survey=PoolStore.Replay.Complete;
                    return Verdict.Applied;
                case Report.Bed when r.BaseStream.Length==15:
                    var bed=new Pool { Kind=r.ReadByte(), East=r.ReadInt32(), North=r.ReadInt32() };
                    byte seep=r.ReadByte();
                    bed.Seep=seep==1;
                    int used=r.ReadInt32();
                    if(seep>1 || !bed.Valid || used<0 || used>bed.Stock) return Verdict.Malformed;
                    if(game.Drill.Store.Survey==PoolStore.Replay.Receiving) game.Drill.Finder.Remember(bed);
                    game.Drill.Store.SetUsed(bed,used);
                    return Verdict.Applied;
                case Report.Rig: break;
                default: return Verdict.Malformed;
            }
            int owner=r.ReadUInt16();
            var state=new WellState
            {
                Bed=new Pool { Kind=r.ReadByte(), East=r.ReadInt32(), North=r.ReadInt32(), Seep=r.ReadBoolean() },
                Kind=r.ReadByte(), Grams=r.ReadInt32(), Used=r.ReadInt32(),
                Clock=r.ReadSingle(), Front=r.ReadSingle(),
                Phase=(Pump)r.ReadByte(), Throttled=r.ReadBoolean(), Returning=r.ReadBoolean()
            };
            if(!state.Valid || r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
            if(Pilot(owner)?.Hull!=ShipType.Turnstone) return Verdict.Ignored;
            if(state.Attached) game.Drill.Store.SetUsed(state.Bed,state.Used);
            if(owner==crew.LocalPeer) { waiting=0; game.Drill.Own=state; }
            else
            {
                if(!ships.TryGetValue(owner,out var rig)) ships.Add(owner,rig=new Rig());
                rig.State=state;
            }
            return Verdict.Applied;
        }
    }
}
