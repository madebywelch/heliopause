using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    internal sealed class CrewSatellites : CrewReplica
    {
        readonly SatelliteRecord[] solo;
        readonly Dictionary<int,(Satellite body,Vector3 normal,bool open,bool lost)> sent=new();

        internal CrewSatellites(CrewSession crew,Expedition game):base(crew,game)
        {
            solo=game.Satellites.ConvertAll(s=>s.Capture()).ToArray();
            game.RestoreSatellites(crew.ResumingSatellites);
        }

        public override void Dispose() => game.RestoreSatellites(solo);

        internal override void Joined(int peer)
        {
            foreach(var body in game.Satellites) Publish(body,peer);
        }

        // Ordinary propagation changes epoch, position, velocity and charge
        // every second. Only a new body, a leaf adjustment or loss needs news.
        internal override void Tick(float dt,bool publish)
        {
            if(!publish || !crew.IsHost) return;
            foreach(var body in game.Satellites)
            {
                if(sent.TryGetValue(body.Id,out var last) && last.body==body &&
                    last.normal.Equals(body.Normal) && last.open==body.Open && last.lost==body.Lost) continue;
                Changed(body);
            }
        }

        // Host writes that alter the orbit in place also call this.
        internal void Changed(Satellite body)
        {
            if(!crew.IsHost) return;
            sent[body.Id]=(body,body.Normal,body.Open,body.Lost);
            Publish(body,-1);
        }

        // Keep every bit of the starting state for the next integration step.
        static void Walk(CrewWire w,ref SatelliteRecord s)
        {
            w.Int(ref s.Id,1,int.MaxValue);
            w.Int(ref s.World,0,OceanWorld.WorldCount-1);
            s.Home=(byte)w.Bits(s.Home,8);
            w.Raw(ref s.Epoch); w.Raw(ref s.Charge);
            w.Raw(ref s.Position.x); w.Raw(ref s.Position.y); w.Raw(ref s.Position.z);
            w.Raw(ref s.Velocity.x); w.Raw(ref s.Velocity.y); w.Raw(ref s.Velocity.z);
            w.Raw(ref s.Normal.x); w.Raw(ref s.Normal.y); w.Raw(ref s.Normal.z);
            w.Flag(ref s.Open); w.Flag(ref s.Lost);
        }

        void Publish(Satellite body,int target)
        {
            var s=body.Capture();
            var w=CrewWire.Writer(82).Write();
            Walk(w,ref s);
            if(!w.Ok || !s.Valid) throw new System.InvalidOperationException($"Invalid satellite {body.Id}");
            Send(w.Written.ToArray(),target);
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            if(crew.IsHost || source!=0) return Verdict.Malformed;
            var w=new CrewWire().Read(r.ReadBytes((int)(r.BaseStream.Length-r.BaseStream.Position)));
            SatelliteRecord s=default;
            Walk(w,ref s);
            if(!w.Finished || !s.Valid) return Verdict.Malformed;
            var bodies=game.Satellites;
            int at=bodies.FindIndex(body=>body.Id==s.Id);
            if(at<0) bodies.Add(new Satellite(s));
            else bodies[at]=new Satellite(s);
            return Verdict.Applied;
        }
    }
}
