using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // A ship owns its switches and moving furniture. Visits project the
    // owner's state onto the common walking deck without replaying inputs.
    internal sealed class CrewSystems : CrewReplica
    {
        const int Header=sizeof(uint)+4*sizeof(float)+sizeof(byte);
        sealed class State
        {
            internal uint Switches;
            internal ShipAir.Temperatures Heat;
            internal byte Flags;
            internal int Revision;
            internal readonly byte[] Fittings;
            internal State(int count) => Fittings=new byte[count];

            internal bool Capture(Expedition game)
            {
                uint switches=game.systems.SwitchState;
                byte flags=(byte)((game.Bay.Isolated?1:0)|(game.Power.Live?2:0));
                var t=game.Atmosphere.TemperaturesNow;
                bool changed=game.joinery.CaptureFittings(Fittings);
                changed|=Switches!=switches || Flags!=flags || Math.Abs(Heat.Cabin-t.Cabin)>=.1f ||
                    Math.Abs(Heat.Engineering-t.Engineering)>=.1f || Math.Abs(Heat.Cargo-t.Cargo)>=.1f ||
                    Math.Abs(Heat.Wet-t.Wet)>=.1f;
                Switches=switches;
                Flags=flags;
                if(changed) Heat=t;
                return changed;
            }

            internal byte[] Encode()
            {
                using var stream=new MemoryStream(Header+Fittings.Length);
                using var output=new BinaryWriter(stream);
                output.Write(Switches);
                output.Write(Heat.Cabin);
                output.Write(Heat.Engineering);
                output.Write(Heat.Cargo);
                output.Write(Heat.Wet);
                output.Write(Flags);
                output.Write(Fittings);
                return stream.ToArray();
            }

            // Surveyor has no shared model. Guests see their own deck. Only
            // the stores drawer has a counterpart in both fitting lists.
            byte[] translated;
            internal byte[] ForDeck(ShipType owner,ShipType deck)
            {
                bool toCutter=owner==ShipType.Surveyor && deck.Deck==ShipType.Layout.Cutter;
                bool toSurveyor=deck==ShipType.Surveyor && owner?.Deck==ShipType.Layout.Cutter;
                if(!toCutter && !toSurveyor || Fittings.Length<=Joinery.SurveyorStore) return Fittings;
                translated??=new byte[Fittings.Length];
                if(toCutter) translated[0]=Fittings[Joinery.SurveyorStore];
                else translated[Joinery.SurveyorStore]=Fittings[0];
                return translated;
            }

            internal void Apply(Expedition game,bool entering,bool powerChanged,ShipType owner=null)
            {
                game.Atmosphere.FollowHeat(Heat);
                game.systems.FollowSwitches(Switches,entering || powerChanged);
                game.Bay.FollowIsolator((Flags&1)!=0,entering);
                game.joinery.FollowFittings(ForDeck(owner,game.Hull),entering);
            }
        }

        readonly Dictionary<int,State> ships=new();
        State parked;
        int following=-1;

        internal CrewSystems(CrewSession crew,Expedition game):base(crew,game) {}

        internal override void Tick(float dt,bool publish)
        {
            if(!publish || crew.Visiting) return;
            int peer=crew.LocalPeer;
            bool first=!ships.TryGetValue(peer,out var ship);
            if(first) ships[peer]=ship=new State(game.joinery.FittingCount);
            if(!ship.Capture(game) && !first) return;
            ship.Revision++;
            Send(ship.Encode());
        }

        internal override void Left(int peer) => ships.Remove(peer);

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            int count=game==null ? Joinery.CrewFittings : game.joinery.FittingCount;
            if(reader.BaseStream.Length-reader.BaseStream.Position!=Header+count) return Verdict.Malformed;
            uint switches=reader.ReadUInt32();
            var heat=new ShipAir.Temperatures
            {
                Cabin=reader.ReadSingle(), Engineering=reader.ReadSingle(),
                Cargo=reader.ReadSingle(), Wet=reader.ReadSingle()
            };
            byte flags=reader.ReadByte();
            if((switches&~(uint)CabinSystems.SwitchMask(Pilot(source)?.Hull))!=0 || !heat.Valid ||
                flags>3) return Verdict.Malformed;
            // A visiting player cannot publish the borrowed deck. The host
            // passes on only what it accepted, perhaps long after they left.
            bool known=ships.TryGetValue(source,out var ship);
            if(source==crew.LocalPeer || crew.IsHost && Pilot(source)?.Aboard!=source)
            {
                reader.BaseStream.Position+=count;
                return Verdict.Ignored;
            }
            if(!known) ships[source]=ship=new State(count);
            ship.Switches=switches;
            ship.Heat=heat;
            ship.Flags=flags;
            ship.Revision++;
            return reader.Read(ship.Fittings,0,count)==count ? Verdict.Applied : Verdict.Malformed;
        }

        internal void Follow(bool changed,bool powerChanged)
        {
            if(!crew.Visiting)
            {
                parked?.Apply(game,true,powerChanged);
                parked=null;
                following=-1;
                return;
            }
            int captain=crew.Me.Aboard;
            if(parked==null)
            {
                parked=new State(game.joinery.FittingCount);
                parked.Capture(game);
            }
            if(!ships.TryGetValue(captain,out var state)) return;
            state.Apply(game,changed || following!=captain,powerChanged,Pilot(captain)?.Hull);
            following=captain;
        }

        internal int Revision(int peer) => ships.TryGetValue(peer,out var state)?state.Revision:-1;

        internal bool IsOn(int peer,string circuit,bool fallback)
        {
            if(!ships.TryGetValue(peer,out var state)) return fallback;
            if(circuit=="Night") return (state.Flags&2)!=0 && !IsOn(peer,"Cabin",true) && !IsOn(peer,"Dark",false);
            int index=CabinSystems.SwitchIndex(circuit);
            return index<0 ? fallback : (state.Flags&2)!=0 && (state.Switches&(1u<<index))!=0;
        }

        internal bool TryStroke(int peer,int slot,out float progress)
        {
            progress=0;
            if(!ships.TryGetValue(peer,out var state) || (uint)slot>=state.Fittings.Length) return false;
            progress=(state.Fittings[slot]&127)/127f;
            return true;
        }

        internal float SurveyorDrawer(int peer)
        {
            var owner=Pilot(peer)?.Hull;
            int slot=owner==ShipType.Surveyor ? Joinery.SurveyorStore : owner?.Deck==ShipType.Layout.Cutter ? 0 : -1;
            return TryStroke(peer,slot,out float stroke) ? stroke : 0;
        }

        internal bool TryFitting(int peer,string key,out Vector3 position,out Quaternion rotation)
        {
            position=default;
            rotation=Quaternion.identity;
            if(!ships.TryGetValue(peer,out var state)) return false;
            if(key=="Isolator")
            {
                if(Pilot(peer)?.Hull is null) return false;
                Engineering.LeverPose((state.Flags&1)!=0?30:-30,out position,out rotation);
                return true;
            }
            return game.joinery.FittingPose(key,state.ForDeck(Pilot(peer)?.Hull,ShipType.Kestrel),out position,out rotation);
        }
    }
}
