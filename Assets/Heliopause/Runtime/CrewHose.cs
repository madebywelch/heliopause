using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    sealed partial class GroundTool
    {
        internal void RestoreHopper(float held) => hopper=held;

        internal Place OrePlace(int world,Vector3 point)
        {
            var p=Planet(point);
            return new Place(world,p.x,p.z,p.y);
        }

        internal bool Pulling => flowed==Time.frameCount && mining.Active && !game.InOrbit && !game.Paused;
    }

    // What another pilot's hose or claw is doing, sampled while it works.
    // The ground at the nozzle is not sent. Everybody has the same log, so each
    // machine names it for itself. A pour carries its mixture. Ore carries both
    // the live target and the last accepted piece, which can differ.
    internal sealed class CrewHose : CrewReplica
    {
        internal struct Record
        {
            // A block of ore stands this far out of the ground at most.
            internal const float Block=4;
            internal GroundTool.Work Doing;
            internal bool Oil;
            internal bool Beam,Piece,Bent;
            internal int Serial;
            internal Matter Ore,PieceOre;
            internal float Progress,Radius;
            internal Place Broken;
            internal Vector3 Bend;
            internal bool Mining => Beam || Piece;
            internal bool Active => Oil || Mining || Doing!=GroundTool.Work.None;
            // Where the sight line ends, and how far below it the tool takes hold.
            internal Place At;
            internal float Drop;
            // In the axes of the planet.
            internal Vector3 Outward;
            internal float Brush, Level;
            internal float4 Load;

            internal static void Walk(CrewWire w,ref Record r)
            {
                const int oil=(int)GroundTool.Work.Level+1,mine=oil+1;
                int doing=r.Mining?mine:r.Oil?oil:(int)r.Doing;
                w.Int(ref doing,0,mine);
                r.Oil=doing==oil;
                r.Doing=doing>=oil?GroundTool.Work.None:(GroundTool.Work)doing;
                // Also said when he lets go, since the canister stays in sight.
                w.Fraction(ref r.Level,5);
                if(doing==mine)
                {
                    w.Int(ref r.Serial,0,int.MaxValue);
                    w.Flag(ref r.Beam);
                    w.Flag(ref r.Piece);
                    if(!r.Mining) { w.Refuse(); return; }
                    if(r.Beam)
                    {
                        Place.Walk(w,ref r.At);
                        w.Vector(ref r.Outward,1,1d/128);
                        Mineral(w,ref r.Ore);
                        w.Fraction(ref r.Progress,7);
                        w.Flag(ref r.Bent);
                        if(r.Bent) w.Vector(ref r.Bend,8,1d/128);
                    }
                    if(r.Piece)
                    {
                        Place.Walk(w,ref r.Broken);
                        Mineral(w,ref r.PieceOre);
                        w.Fraction(ref r.Radius,8);
                        if(!r.Beam) r.At=r.Broken;
                        else if(w.Reading && w.Ok && Place.Distance(r.At,r.Broken)>2*GroundTool.Range+4) w.Refuse();
                    }
                    return;
                }
                if(!w.Ok || !r.Active) return;
                Place.Walk(w,ref r.At);
                if(!r.Oil) w.Step(ref r.Drop,0,Block,1d/16);
                w.Vector(ref r.Outward,1,1d/128);
                if(r.Oil) return;
                w.Step(ref r.Brush,GroundTool.Least,GroundTool.Most,.1);
                if(r.Doing!=GroundTool.Work.Give) return;
                for(int i=0;i<4;i++)
                {
                    float share=r.Load[i];
                    w.Fraction(ref share,5);
                    r.Load[i]=share;
                }
            }

            static void Mineral(CrewWire w,ref Matter ore)
            {
                int value=(int)ore;
                w.Int(ref value,(int)Matter.Quartz,(int)Matter.Diamond);
                ore=(Matter)value;
            }

            internal static byte[] Encode(Record r)
            {
                var w=CrewWire.Writer(64).Write();
                Walk(w,ref r);
                return w.Ok ? w.Written.ToArray() : null;
            }

            internal static bool Decode(byte[] bytes,out Record r)
            {
                r=default;
                var w=new CrewWire().Read(bytes);
                Walk(w,ref r);
                return w.Finished && (!r.Active || r.Piece && !r.Beam || r.Outward.sqrMagnitude is >.9f and <1.1f &&
                    (r.Doing!=GroundTool.Work.Give || math.csum(r.Load) is >.8f and <1.2f));
            }
        }

        sealed class Hose
        {
            internal Record said;
            internal double since=double.NegativeInfinity;
            internal MoverRig rig;
            internal HeldTools.ClawMotion miner;
            internal readonly int peer;
            internal Hose(int peer) => this.peer=peer;
            internal void StopMining() { if(miner?.Peer==peer) miner.Pull?.Stop(); }
            internal int serial=-1;
            internal bool broke;
            internal readonly Vector3[] bends=new Vector3[1];
            internal Vector3 mouth, way;
            internal int held=-1;
            // Between two records the brush glides on. East, up and north.
            internal double3 at;
            internal Vector3 outward;
            internal float4 stuff;
            internal bool on;
            internal GroundStream stream;
            // Among the few that get everything, and his place in that line.
            internal bool front;
            internal float rank;
        }

        // Six missed records. Then he has let go, or the line is gone.
        const double Stale=.4;
        // A full beam asks the physics 22 times a frame for its arch alone, and a
        // stream holds up to a thousand grains. So only this many at work get them,
        // whatever the crowd. The rest keep the tool, a plain beam and the piece.
        // Two streams more, for the grains of those who have just stopped.
        internal const int Front=8, Streams=Front+2;
        readonly List<Hose> working=new();
        readonly List<GroundStream> streams=new();
        readonly Stack<GroundStream> spare=new();
        readonly Dictionary<int,Hose> hoses=new();
        bool told;
        int serial=-1;
        Place broken;
        double until;

        internal CrewHose(CrewSession crew,Expedition game):base(crew,game) {}

        Hose Of(int peer)
        {
            if(!hoses.TryGetValue(peer,out var hose)) hoses[peer]=hose=new Hose(peer);
            return hose;
        }

        // The suit of that pilot has been drawn with a hose in its hand.
        internal void Hold(int peer,MoverRig rig) => Hold(peer,rig.Mouth,rig,null);
        internal void Hold(int peer,HeldTools.ClawMotion miner) => Hold(peer,miner.Rig.Mouth,null,miner);

        void Hold(int peer,Transform mouth,MoverRig rig,HeldTools.ClawMotion miner)
        {
            var hose=Of(peer);
            if(hose.miner!=miner) hose.StopMining();
            (hose.rig,hose.miner,hose.mouth,hose.way,hose.held)=(rig,miner,mouth.position,mouth.forward,Time.frameCount);
        }

        internal void Fill(int peer,HeldTools.OilCan can,float dt)
        {
            if(hoses.TryGetValue(peer,out var hose) && hose.said.Oil && Time.unscaledTimeAsDouble-hose.since<Stale &&
                hose.said.At.World==crew.Berth.World && !game.InOrbit)
            {
                var at=hose.said.At;
                var sip=game.Cutter.Seen(new double3(at.East,at.Level,at.North));
                can.Suck(true,dt,sip,(Quaternion.Inverse(game.Rotation)*hose.said.Outward).normalized);
            }
            else can.Suck(false,dt,default,default);
        }

        internal override void Tick(float dt,bool publish)
        {
            dt=Mathf.Min(dt,.1f);
            if(publish) Say();
            Choose();
            foreach(var hose in hoses.Values) Show(hose,dt);
        }

        bool Fresh(Hose hose) => hose.held==Time.frameCount && Time.unscaledTimeAsDouble-hose.since<Stale &&
            !game.InOrbit && hose.said.At.World==crew.Berth.World;

        void Choose()
        {
            int held=0;
            var eye=game.eyes.transform;
            working.Clear();
            foreach(var hose in hoses.Values)
            {
                if(hose.held==Time.frameCount) held++;
                if(!Fresh(hose) || !hose.said.Mining && hose.said.Doing==GroundTool.Work.None) { hose.front=false; continue; }
                var way=hose.mouth-eye.position;
                hose.rank=Rank(way.magnitude,Vector3.Dot(way,eye.forward),hose.front);
                working.Add(hose);
            }
            Lead(working);
            // Made when somebody takes the tool in hand and not with the first
            // stroke, one in a frame.
            if(streams.Count>=Mathf.Min(held,Streams)) return;
            var made=new GroundStream(game,game.Cutter.Stream);
            made.Ready();
            streams.Add(made);
            spare.Push(made);
        }

        // Metres. What is behind the back counts double, and whoever has the place
        // keeps it until somebody is clearly closer.
        internal static float Rank(float range,float ahead,bool front) =>
            range*(range>3 && ahead<range*.5f?2:1)*(front?.8f:1);

        static void Lead(List<Hose> working)
        {
            if(working.Count>Front) working.Sort((a,b)=>a.rank!=b.rank?a.rank.CompareTo(b.rank):a.peer.CompareTo(b.peer));
            for(int i=0;i<working.Count;i++) working[i].front=i<Front;
        }

        void Say()
        {
            var cutter=game.Cutter;
            var now=cutter.Told;
            var ore=cutter.Mining;
            // The ground tool can predate this session. Only repeat fresh receipts.
            if(serial!=ore.Serial)
            {
                if(serial>=0 && !game.InOrbit && ore.PieceOre>=Matter.Quartz)
                {
                    broken=cutter.OrePlace(crew.Berth.World,ore.PiecePoint);
                    until=Time.unscaledTimeAsDouble+.55;
                }
                serial=ore.Serial;
            }
            bool dig=!game.InOrbit && game.Tools.Current==Inventory.Tool.Grip && game.Pack.Mode==GripMode.Dig;
            if(now.Active || !dig) until=0;
            if(dig && cutter.Pulling)
            {
                now.Beam=true;
                now.At=cutter.OrePlace(crew.Berth.World,ore.Point);
                now.Outward=game.Rotation*ore.Normal;
                now.Ore=ore.Ore;
                now.Progress=ore.Progress;
                now.Bent=ore.Way is { Count:>0 };
                if(now.Bent) now.Bend=game.Rotation*(ore.Way[0]-ore.Point);
            }
            now.Serial=serial;
            if(Time.unscaledTimeAsDouble<until && broken.World==crew.Berth.World)
            {
                now.Piece=true;
                now.Broken=broken;
                now.PieceOre=ore.PieceOre;
                now.Radius=Mathf.Clamp01(ore.PieceRadius);
            }
            bool works=now.Active;
            if(!works && !told) return;
            var bytes=Record.Encode(now);
            if(bytes==null) return;
            told=works;
            Send(bytes);
        }

        void Show(Hose hose,float dt)
        {
            bool seen=hose.held==Time.frameCount;
            ref var said=ref hose.said;
            var source=new GroundStream.Source { Mouth=hose.mouth,Way=hose.way };
            bool fresh=Fresh(hose);
            bool digging=fresh && hose.miner?.Digging==true;
            if(!digging || !said.Mining) hose.StopMining();
            if(!seen) hose.miner=null;
            var doing=fresh && (hose.miner==null || digging)?said.Doing:GroundTool.Work.None;
            bool flows=doing!=GroundTool.Work.None && hose.front;
            if(flows && hose.stream==null && spare.TryPop(out var free)) hose.stream=free;
            if(flows && hose.stream!=null)
            {
                var to=new double3(said.At.East,said.At.Level,said.At.North);
                bool jump=!hose.on || math.distance(hose.at,to)>2.5;
                float glide=jump?1:1-Mathf.Exp(-18*dt);
                hose.at=math.lerp(hose.at,to,glide);
                hose.outward=Vector3.Lerp(hose.outward,said.Outward,glide);
                var stuff=GroundLedger.Stuff(said.At.World,hose.at.x,hose.at.y-said.Drop-.1,hose.at.z);
                hose.stuff=jump?stuff:math.lerp(hose.stuff,stuff,1-Mathf.Exp(-9*dt));
                hose.on=true;
                source.Doing=doing;
                source.Contact=game.Cutter.Seen(hose.at);
                // A raised contact can be on a tagged block above the sampled soil.
                if(said.Doing==GroundTool.Work.Take && said.Drop>0)
                {
                    var ray=source.Contact-source.Mouth;
                    source.IronFace=Physics.Raycast(source.Mouth,ray,out var hit,ray.magnitude+.15f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && GroundStream.Iron(hit);
                }
                source.Outward=(Quaternion.Inverse(game.Rotation)*hose.outward).normalized;
                (source.Brush,source.Level,source.Stuff)=(said.Brush,said.Level,hose.stuff);
                if(said.Doing==GroundTool.Work.Give) source.Load=said.Load/math.csum(said.Load);
            }
            else hose.on=false;
            if(hose.stream!=null)
            {
                hose.stream.Tick(source,null,!seen,dt);
                if(!hose.on && hose.stream.Idle) Return(hose);
            }
            if(seen && hose.miner?.Rig is { } claw)
            {
                claw.Flow(doing,said.Level,dt,digging && said.Beam,HeldTools.GlassLight(game));
                if(digging && said.Mining)
                {
                    var ore=new OreContact { Aimed=said.Beam,Active=said.Beam,Ore=said.Ore,Progress=said.Progress,
                        Serial=said.Serial,PieceOre=said.PieceOre,PieceRadius=said.Radius };
                    if(said.Beam)
                    {
                        ore.Point=Scene(said.At);
                        var turn=Quaternion.Inverse(game.Rotation);
                        ore.Normal=(turn*said.Outward).normalized;
                        if(said.Bent)
                        {
                            hose.bends[0]=ore.Point+turn*said.Bend;
                            ore.Way=hose.bends;
                        }
                    }
                    if(hose.broke) ore.PiecePoint=Scene(said.Broken);
                    hose.miner.Mine(game,ore,hose.broke,!hose.front,dt);
                }
                if(hose.on) claw.Tint(CrashPlume.Lit(CrashPlume.Tint(said.At.World,hose.at.x,hose.at.z,0)));
            }
            else if(seen) hose.rig.Tick(doing,said.Level,GroundTool.Shade(doing),dt);
            hose.broke=false;
        }

        void Return(Hose hose)
        {
            if(hose.stream==null) return;
            hose.stream.Clear();
            spare.Push(hose.stream);
            hose.stream=null;
        }

        Vector3 Scene(Place at) => game.Cutter.Seen(new double3(at.East,at.Level,at.North));

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            var bytes=reader.BaseStream;
            if(!Record.Decode(reader.ReadBytes((int)(bytes.Length-bytes.Position)),out var said)) return Verdict.Malformed;
            var pilot=Pilot(source);
            if(pilot==null) return Verdict.Ignored;
            // From the feet, with what he has walked since. In an open hatch he stands on a deck.
            if(said.Oil && (!pilot.Frame.Grounded || Place.Distance(pilot.Frame.Spot,said.At)>4)) return Verdict.Ignored;
            if(said.Doing!=GroundTool.Work.None && pilot.Frame.Grounded && Place.Distance(pilot.Frame.Spot,said.At)>GroundTool.Range+4) return Verdict.Ignored;
            if(said.Mining && (!pilot.Frame.Grounded || Place.Distance(pilot.Frame.Spot,said.At)>GroundTool.Range+4 ||
                said.Piece && Place.Distance(pilot.Frame.Spot,said.Broken)>GroundTool.Range+4)) return Verdict.Ignored;
            var hose=Of(source);
            if(said.Mining)
            {
                if(said.Serial<hose.serial) return Verdict.Ignored;
                // First sight establishes the baseline. Repeated snapshots can
                // arrive together before Show consumes the new piece.
                if(said.Serial!=hose.serial) hose.broke=hose.serial>=0 && said.Piece;
                hose.serial=said.Serial;
            }
            if(!said.Piece) hose.broke=false;
            (hose.said,hose.since)=(said,Time.unscaledTimeAsDouble);
            return Verdict.Applied;
        }

        internal override void Left(int peer)
        {
            if(!hoses.Remove(peer,out var hose)) return;
            hose.StopMining();
            Return(hose);
        }

        public override void Dispose()
        {
            // The display disposes every suit on session exit. Unity may
            // already have destroyed the claw transforms needed by StopMining.
            foreach(var stream in streams) stream.Dispose();
            streams.Clear();
            spare.Clear();
            hoses.Clear();
        }
    }
}
