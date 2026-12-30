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
            internal SolarPallet Solar;
            internal int Vehicle;
            internal float? Floor;
            internal float Ground;
            internal bool Fits,Crowded;
            internal readonly bool Same(in State o) => Ship==o.Ship && Driver==o.Driver && Pose.Same(o.Pose) &&
                Solar.Where==o.Solar.Where && Solar.Foot==o.Solar.Foot && Solar.Pitch==o.Solar.Pitch &&
                Vehicle==o.Vehicle && Floor==o.Floor && Ground==o.Ground && Fits==o.Fits && Crowded==o.Crowded;
        }
        readonly Dictionary<int,State> states=new();
        State sent=new(){ Ship=-1, Driver=-1 };

        internal CrewCrane(CrewSession crew,Expedition game):base(crew,game) {}

        // Somebody other than this player at the control of that ship.
        internal int Driver(int ship)
        {
            foreach(var pair in states)
                if(pair.Key!=crew.LocalPeer && pair.Value.Ship==ship && pair.Value.Driver==pair.Key && Pilot(pair.Key) is { Away:false } p && p.Aboard==ship) return pair.Key;
            return -1;
        }

        internal bool Holds(int peer) => peer!=crew.LocalPeer && states.TryGetValue(peer,out var state) && state.Driver==peer;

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

        internal override void Tick(float dt,bool publish)
        {
            if(!publish) return;
            var next=new State { Ship=-1,Driver=-1,Pose=sent.Pose };
            if(game.Cargo.Crane is DrayCrane crane)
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
            if(next.Same(sent)) return;
            sent=next;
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
            Send(stream.ToArray());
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
            if(source==crew.LocalPeer) return Verdict.Ignored;
            states[source]=state;
            return Verdict.Applied;
        }

        internal override void Left(int peer) => states.Remove(peer);
    }
}
