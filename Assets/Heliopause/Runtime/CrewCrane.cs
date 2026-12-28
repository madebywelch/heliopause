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
            internal readonly bool Same(in State o) => Ship==o.Ship && Driver==o.Driver && Pose.Same(o.Pose);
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

        internal override void Tick(float dt,bool publish)
        {
            if(!publish) return;
            var next=new State { Ship=-1,Driver=-1,Pose=sent.Pose };
            if(game.Cargo.Crane is DrayCrane crane)
            {
                if(!crew.Visiting) next=new State { Ship=crew.LocalPeer,Driver=game.Craning ? crew.LocalPeer : Driver(crew.LocalPeer),Pose=crane.Pose };
                else if(game.Craning) next=new State { Ship=crew.Me.Aboard,Driver=crew.LocalPeer,Pose=crane.Pose };
            }
            if(next.Same(sent)) return;
            sent=next;
            using var stream=new MemoryStream(40);
            using var w=new BinaryWriter(stream);
            w.Write(next.Ship); w.Write(next.Driver);
            w.Write(next.Pose.At.x); w.Write(next.Pose.At.y); w.Write(next.Pose.Drop);
            w.Write(next.Pose.Swing.x); w.Write(next.Pose.Swing.y); w.Write(next.Pose.Turn);
            Send(stream.ToArray());
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            var state=new State { Ship=r.ReadInt32(),Driver=r.ReadInt32() };
            state.Pose=new CranePose { At=new(r.ReadSingle(),r.ReadSingle()),Drop=r.ReadSingle(),Swing=new(r.ReadSingle(),r.ReadSingle()),Turn=r.ReadSingle() };
            if(!state.Pose.Valid || state.Ship is < -1 or >65535 || state.Driver is < -1 or >65535) return Verdict.Malformed;
            if(source==crew.LocalPeer) return Verdict.Ignored;
            states[source]=state;
            return Verdict.Applied;
        }

        internal override void Left(int peer) => states.Remove(peer);
    }
}
