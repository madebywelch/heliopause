using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // Where the crane of a hauler stands. Her captain says so. While somebody else
    // aboard has the control, they say it and the captain's machine follows them.
    internal sealed class CrewCrane : CrewReplica
    {
        struct State
        {
            internal int Ship, Driver; // Nobody is -1.
            internal CranePose Pose;
            // Only the captain samples the wheels and checks the people under them.
            internal SolarPallet Solar,Clear;
            internal uint Revision;
            internal int Vehicle;
            internal float? Floor;
            internal float Ground;
            internal bool Fits,Crowded;
            internal readonly bool Same(in State o) => Ship==o.Ship && Driver==o.Driver && Pose.Same(o.Pose) &&
                Solar.Where==o.Solar.Where && Solar.Foot==o.Solar.Foot && Solar.Pitch==o.Solar.Pitch &&
                Revision==o.Revision && Clear.Where==o.Clear.Where && Clear.Pitch==o.Clear.Pitch && Clear.Foot==o.Clear.Foot &&
                Vehicle==o.Vehicle && Floor==o.Floor && Ground==o.Ground && Fits==o.Fits && Crowded==o.Crowded;
        }
        readonly Dictionary<int,State> states=new();
        State sent=new(){ Ship=-1, Driver=-1 };

        // A pilot number survives a lost seat. Keep the paid load even after
        // Left removes the pilot's controls and the nearby presentation.
        readonly Dictionary<int,(uint revision,SolarPallet load)> pallets=new();
        readonly Dictionary<int,double> measured=new();
        uint revision;
        double refresh;
        SolarPallet? correction;

        internal CrewCrane(CrewSession crew,Expedition game):base(crew,game) {}

        // Somebody other than this player at the control of that ship.
        internal int Driver(int ship)
        {
            var captain=Pilot(ship);
            int driver=-1;
            foreach(var pair in states)
                if(pair.Key!=crew.LocalPeer && pair.Value.Ship==ship && pair.Value.Driver==pair.Key &&
                    Pilot(pair.Key) is { Away:false } p && p.Aboard==ship && (driver<0 || pair.Key<driver))
                {
                    if(captain?.Hull==ShipType.Heron && (p.Frame.Deck!=ship || p.Frame.Outside || p.Frame.Seated ||
                        captain.Leader!=p.Leader || captain.Aboard!=ship ||
                        captain.Frame.Lost || captain.Hull.Air.At(p.Frame.Feet)!=ShipAir.Room.Cabin)) continue;
                    driver=pair.Key;
                }
            return driver;
        }

        internal bool Holds(int peer) => peer!=crew.LocalPeer && states.TryGetValue(peer,out var state) && state.Driver==peer;

        static bool SameFrame(in CranePose a,in CranePose b) =>
            a.At.Equals(b.At) && a.Drop==b.Drop && a.Turn==b.Turn;

        // Hook and set-down are owned by the captain. Wait for the captain's
        // measured stop rather than racing the request ahead of the trolley.
        internal bool AtStop(int ship,in CranePose pose) =>
            states.TryGetValue(ship,out var state) && state.Ship==ship &&
            state.Driver==crew.LocalPeer && SameFrame(state.Pose,pose);

        // Her pose, unless this machine is the one that knows it.
        internal bool Seen(int ship,out CranePose pose)
        {
            pose=default;
            int driver=Driver(ship);
            if(driver<0 && ship==crew.LocalPeer) return false;
            if(!states.TryGetValue(driver<0 ? ship : driver,out var state) || state.Ship!=ship) return false;
            pose=state.Pose;
            return true;
        }

        internal SolarPallet ArrayOn(int ship) => states.TryGetValue(ship,out var state) && state.Ship==ship ? state.Solar : default;

        internal void Landing(int ship,int serial,DrayCrane crane,out Pose rest,out bool fits,out bool crowded)
        {
            rest=crane.Case();
            fits=crowded=false;
            crane.Floor=crane.Pose.Drop;
            if(!states.TryGetValue(ship,out var state) || state.Ship!=ship || state.Vehicle!=serial+1) return;
            crane.Floor=state.Floor;
            rest.position.y=state.Ground;
            (fits,crowded)=(state.Fits,state.Crowded);
        }

        // Only the listener issues revisions. A new connection invalidates
        // the owner's automatic replay, including old clearance measurements.
        internal override void Joined(int peer)
        {
            if(game!=null || Pilot(peer)?.Hull!=ShipType.Dray) return;
            pallets.TryGetValue(peer,out var prior);
            var state=new State { Ship=peer,Driver=-1,Solar=prior.load,Revision=prior.revision+1 };
            pallets[peer]=(state.Revision,state.Solar);
            measured.Remove(peer);
            Replay(peer,Encode(state),peer);
        }

        // The yard has already checked reach, stock and the edit revision.
        // Consume the clearance with the load so even the reverse operation
        // needs a fresh observation of the committed ramp.
        internal bool TransferArray(int peer,bool pack)
        {
            if(game!=null || !crew.IsHost || crew.Absent(peer) ||
                Pilot(peer) is not { Heard:true,Away:false,FreightLanded:true } pilot ||
                pilot.Hull!=ShipType.Dray || pilot.Aboard!=peer || pilot.Mirror?.Hoisted!=null ||
                pilot.Frame is not { Landed:true,Orbit:false,InTransfer:false,Lost:false,RampRequested:true,RampProgress:1 } ||
                !states.TryGetValue(peer,out var state) || state.Ship!=peer || state.Vehicle!=0 ||
                !pallets.TryGetValue(peer,out var paid) || state.Revision!=paid.revision ||
                paid.load.Where!=(pack ? SolarPallet.Place.None : SolarPallet.Place.Ramp) ||
                state.Clear.Where!=SolarPallet.Place.Ramp || Mathf.Abs(state.Clear.Pitch+pilot.Frame.RampSlope)>.003f ||
                !measured.TryGetValue(peer,out double at) || Time.unscaledTimeAsDouble-at>1) return false;

            state.Solar=pack ? state.Clear : default;
            state.Clear=default;
            state.Revision++;
            measured.Remove(peer);
            pallets[peer]=(state.Revision,state.Solar);
            states[peer]=state;
            var packet=Encode(state);
            crew.Publish(this,peer,packet,-1);
            Replay(peer,packet,peer);
            return true;
        }

        internal override void Tick(float dt,bool publish)
        {
            if(correction is SolarPallet load)
            {
                game.Cargo.Solar=load;
                crew.FreightChanged();
                correction=null;
            }
            if(!publish) return;
            var next=new State { Ship=-1,Driver=-1,Pose=sent.Pose };
            if(game.Cargo.Controller is { } crane)
            {
                if(!crew.Visiting) next=new State { Ship=crew.LocalPeer,Solar=game.Cargo.Solar,Driver=game.Craning ? crew.LocalPeer : Driver(crew.LocalPeer),Pose=crane.Pose };
                else if(game.Craning) next=new State { Ship=crew.Me.Aboard,Driver=crew.LocalPeer,Pose=crane.Pose };
            }
            if(next.Ship==crew.LocalPeer && game.Cargo.Hanging is Vehicle hung && game.Cargo.Crane is DrayCrane bridge)
            {
                next.Vehicle=hung.Serial+1;
                next.Floor=bridge.Floor;
                next.Ground=game.Cargo.Rest.position.y;
                next.Fits=game.Cargo.Rests;
                next.Crowded=game.Cargo.Crowded;
            }
            next.Revision=revision;
            if(revision!=0 && next.Ship==crew.LocalPeer && !crew.Returning &&
                game.Cargo.SolarClear(next.Solar.Where==SolarPallet.Place.None,out var clear))
                next.Clear=clear;
            bool due=next.Clear.Where!=SolarPallet.Place.None && Time.unscaledTimeAsDouble>=refresh;
            // The four-line frame locks on exact stops. The chain's dead band
            // could strand a remote frame just shy of zero on the last packet.
            if(!due && next.Same(sent) && (game.Cargo.Controller is not HeronCrane || SameFrame(next.Pose,sent.Pose))) return;
            sent=next;
            refresh=Time.unscaledTimeAsDouble+.5;
            Send(Encode(next));
        }

        static byte[] Encode(in State next)
        {
            using var stream=new MemoryStream(40);
            using var w=new BinaryWriter(stream);
            w.Write(next.Ship); w.Write(next.Driver);
            w.Write(next.Pose.At.x); w.Write(next.Pose.At.y); w.Write(next.Pose.Drop);
            w.Write(next.Pose.Swing.x); w.Write(next.Pose.Swing.y); w.Write(next.Pose.Turn);
            w.Write((byte)next.Solar.Where);
            if(next.Solar.Where is SolarPallet.Place.Ramp or SolarPallet.Place.Deck)
            {
                var foot=next.Solar.Foot;
                w.Write(foot.x); w.Write(foot.y); w.Write(foot.z); w.Write(next.Solar.Pitch);
            }
            w.Write(next.Vehicle);
            if(next.Vehicle!=0)
            {
                w.Write(next.Floor.HasValue);
                if(next.Floor.HasValue) w.Write(next.Floor.Value);
                w.Write(next.Ground); w.Write(next.Fits); w.Write(next.Crowded);
            }
            w.Write(next.Revision);
            w.Write(next.Clear.Where==SolarPallet.Place.Ramp);
            if(next.Clear.Where==SolarPallet.Place.Ramp)
            {
                w.Write(next.Clear.Foot.y); w.Write(next.Clear.Foot.z); w.Write(next.Clear.Pitch);
            }
            return stream.ToArray();
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            var state=new State { Ship=r.ReadInt32(),Driver=r.ReadInt32() };
            state.Pose=new CranePose { At=new(r.ReadSingle(),r.ReadSingle()),Drop=r.ReadSingle(),Swing=new(r.ReadSingle(),r.ReadSingle()),Turn=r.ReadSingle() };
            if(!state.Pose.Valid || state.Ship is < -1 or >65535 || state.Driver is < -1 or >65535) return Verdict.Malformed;
            state.Solar.Where=(SolarPallet.Place)r.ReadByte();
            if(state.Solar.Where is SolarPallet.Place.Ramp or SolarPallet.Place.Deck)
            {
                state.Solar.Foot=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                state.Solar.Pitch=r.ReadSingle();
            }
            if(!state.Solar.Valid || state.Solar.Where!=SolarPallet.Place.None && state.Ship!=source) return Verdict.Malformed;
            state.Vehicle=r.ReadInt32();
            if(state.Vehicle!=0 && state.Solar.Where==SolarPallet.Place.Hook) return Verdict.Malformed;
            if(state.Vehicle!=0)
            {
                if(state.Ship!=source || state.Vehicle is <1 or >65536) return Verdict.Malformed;
                if(r.ReadBoolean()) state.Floor=r.ReadSingle();
                state.Ground=r.ReadSingle(); state.Fits=r.ReadBoolean(); state.Crowded=r.ReadBoolean();
                if(!float.IsFinite(state.Ground) || state.Floor is float floor && !float.IsFinite(floor)) return Verdict.Malformed;
            }
            state.Revision=r.ReadUInt32();
            if(r.ReadBoolean())
            {
                state.Clear=new SolarPallet { Where=SolarPallet.Place.Ramp,Foot=new(0,r.ReadSingle(),r.ReadSingle()),Pitch=r.ReadSingle() };
                if(!state.Clear.Valid || state.Ship!=source || state.Vehicle!=0 ||
                    state.Solar.Where is not (SolarPallet.Place.None or SolarPallet.Place.Ramp)) return Verdict.Malformed;
            }
            if(r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
            if(source==crew.LocalPeer)
            {
                if(state.Revision<=revision || state.Ship!=source || crew.Me.Hull!=ShipType.Dray) return Verdict.Ignored;
                revision=state.Revision;
                correction=state.Solar;
                return Verdict.Applied;
            }
            if(game==null && Pilot(source)?.Hull==ShipType.Dray)
            {
                if(!pallets.TryGetValue(source,out var paid) || state.Revision!=paid.revision) return Verdict.Ignored;
                if(state.Ship==source)
                {
                    // A captain may move the paid pallet, never mint or erase it.
                    if((state.Solar.Where==SolarPallet.Place.None)!=(paid.load.Where==SolarPallet.Place.None)) return Verdict.Ignored;
                    pallets[source]=(paid.revision,state.Solar);
                }
                if(state.Clear.Where==SolarPallet.Place.Ramp) measured[source]=Time.unscaledTimeAsDouble;
                else measured.Remove(source);
            }
            states[source]=state;
            return Verdict.Applied;
        }

        internal override void Left(int peer)
        {
            states.Remove(peer);
            measured.Remove(peer);
        }
    }
}
