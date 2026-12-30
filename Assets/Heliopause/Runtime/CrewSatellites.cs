using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    internal sealed class CrewSatellites : CrewReplica
    {
        readonly SatelliteRecord[] solo;
        readonly Dictionary<int,(Satellite body,Vector3 normal,bool open,bool lost,double? pass)> sent=new();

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
        // every second. Only a new body, a leaf adjustment, a pass or loss needs news.
        internal override void Tick(float dt,bool publish)
        {
            if(!publish || !crew.IsHost) return;
            foreach(var body in game.Satellites)
            {
                if(sent.TryGetValue(body.Id,out var last) && last.body==body &&
                    last.normal.Equals(body.Normal) && last.open==body.Open && last.lost==body.Lost &&
                    last.pass==Pass(body)) continue;
                Changed(body);
            }
        }

        static double? Pass(Satellite body) => body.Packet.Received ? body.Packet.Epoch : null;

        // Host writes that alter the orbit in place also call this.
        internal void Changed(Satellite body)
        {
            if(!crew.IsHost) return;
            sent[body.Id]=(body,body.Normal,body.Open,body.Lost,Pass(body));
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
            w.Raw(ref s.Spin); w.Raw(ref s.SpinStart); w.Flag(ref s.BrokenLeaf);

            ref var p=ref s.Packet;
            w.Flag(ref p.Received);
            if(!p.Received) return;
            w.Flag(ref p.HasHall);
            w.Int(ref p.World,0,OceanWorld.WorldCount-1);
            w.Raw(ref p.Epoch); w.Raw(ref p.East); w.Raw(ref p.North);
            w.Raw(ref p.Stored); w.Raw(ref p.Celsius);
            if(!double.IsFinite(p.Epoch) || !double.IsFinite(p.East) || !double.IsFinite(p.North) ||
                !double.IsFinite(p.Stored) || !double.IsFinite(p.Celsius)) w.Refuse();

            ref var n=ref p.Night;
            w.Flag(ref n.Recorded);
            if(!n.Recorded) return;
            w.Flag(ref n.Partial); w.Flag(ref n.HasHall);
            w.Flag(ref n.HeatingOff); w.Flag(ref n.ShipFed);
            n.Hall=(ushort)w.Bits(n.Hall,16);
            w.Raw(ref n.First); w.Raw(ref n.Last);
            w.Raw(ref n.LowKWh); w.Raw(ref n.LowCelsius);
            if(!double.IsFinite(n.First) || !double.IsFinite(n.Last) ||
                !double.IsFinite(n.LowKWh) || !double.IsFinite(n.LowCelsius)) w.Refuse();
        }

        void Publish(Satellite body,int target)
        {
            var s=body.Capture();
            var w=CrewWire.Writer(169).Write();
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
            else
            {
                bodies[at].Hide();
                bodies[at]=new Satellite(s);
            }
            return Verdict.Applied;
        }
    }
}
