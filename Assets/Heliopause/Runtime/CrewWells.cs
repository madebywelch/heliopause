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
            if(crew.IsHost && game.Hull==ShipType.Turnstone) ships.Add(crew.LocalPeer,new Rig());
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
            if(Pilot(peer) is { } pilot && pilot.Hull==ShipType.Turnstone && !ships.ContainsKey(peer))
            {
                // As with home stores, returning guests are known by pilot
                // name. A second pilot cannot spend the same load.
                if(!captains.TryAdd(pilot.Name,peer)) Send(new byte[]{0},peer);
                else
                {
                    game.Drill.Visitors.TryGetValue(pilot.Name,out var state);
                    if(state.Running) state.Phase=Pump.Stopped;
                    ships.Add(peer,new Rig { Pilot=pilot.Name, State=game.Drill.Measured(state) });
                }
            }
            foreach(var pair in ships) Tell(pair.Key,peer);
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
            if(crew.Visiting && game.Drill.Own.Running) game.Drill.Own.Phase=Pump.Stopped;
            foreach(var pair in ships)
            {
                var rig=pair.Value;
                if(pair.Key==crew.LocalPeer || !rig.State.Running || Pilot(pair.Key) is not CrewPilot pilot) continue;
                if(pilot.Away || pilot.Aboard!=pair.Key) rig.State.Phase=Pump.Stopped;
                else game.Drill.Run(ref rig.State,Frame(pilot),dt,ref rig.Pending);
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
            Send(Encode(peer,See(peer)),to);
        }

        internal static byte[] Encode(int peer,in WellState ship)
        {
            using var stream=new MemoryStream(48);
            using var w=new BinaryWriter(stream);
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
            if(r.BaseStream.Length==1)
            {
                if(r.ReadByte()!=0) return Verdict.Malformed;
                Taken=true;
                return Verdict.Applied;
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
