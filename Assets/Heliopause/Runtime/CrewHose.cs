using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // What another pilot's soil or oil hose is doing, said over and over while it works.
    // The ground at the nozzle is not sent. Everybody has the same log, so each
    // machine names it for itself. Only the canister has a past that a late
    // onlooker has not seen, so a pour says what it is made of.
    internal sealed class CrewHose : CrewReplica
    {
        internal struct Record
        {
            // A block of ore stands this far out of the ground at most.
            internal const float Block=4;
            internal GroundTool.Work Doing;
            internal bool Oil;
            internal bool Active => Oil || Doing!=GroundTool.Work.None;
            // Where the sight line ends, and how far below it the tool takes hold.
            internal Place At;
            internal float Drop;
            // In the axes of the planet.
            internal Vector3 Outward;
            internal float Brush, Level;
            internal float4 Load;

            internal static void Walk(CrewWire w,ref Record r)
            {
                const int oil=(int)GroundTool.Work.Level+1;
                int doing=r.Oil?oil:(int)r.Doing;
                w.Int(ref doing,0,oil);
                r.Oil=doing==oil;
                r.Doing=r.Oil?GroundTool.Work.None:(GroundTool.Work)doing;
                // Also said when he lets go, since the canister stays in sight.
                w.Fraction(ref r.Level,5);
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

            internal static byte[] Encode(Record r)
            {
                var w=CrewWire.Writer(32).Write();
                Walk(w,ref r);
                return w.Ok ? w.Written.ToArray() : null;
            }

            internal static bool Decode(byte[] bytes,out Record r)
            {
                r=default;
                var w=new CrewWire().Read(bytes);
                Walk(w,ref r);
                return w.Finished && (!r.Active || r.Outward.sqrMagnitude is >.9f and <1.1f &&
                    (r.Doing!=GroundTool.Work.Give || math.csum(r.Load) is >.8f and <1.2f));
            }
        }

        sealed class Hose
        {
            internal Record said;
            internal double since=double.NegativeInfinity;
            internal MoverRig rig;
            internal HeldTools.ClawRig claw;
            internal Vector3 mouth, way;
            internal int held=-1;
            // Between two records the brush glides on. East, up and north.
            internal double3 at;
            internal Vector3 outward;
            internal float4 stuff;
            internal bool on;
            internal GroundStream stream;
        }

        // Six missed records. Then he has let go, or the line is gone.
        const double Stale=.4;
        readonly Dictionary<int,Hose> hoses=new();
        bool told;

        internal CrewHose(CrewSession crew,Expedition game):base(crew,game) {}

        Hose Of(int peer)
        {
            if(!hoses.TryGetValue(peer,out var hose)) hoses[peer]=hose=new Hose();
            return hose;
        }

        // The suit of that pilot has been drawn with a hose in its hand.
        internal void Hold(int peer,MoverRig rig) => Hold(peer,rig.Mouth,rig,null);
        internal void Hold(int peer,HeldTools.ClawRig claw) => Hold(peer,claw.Mouth,null,claw);

        void Hold(int peer,Transform mouth,MoverRig rig,HeldTools.ClawRig claw)
        {
            var hose=Of(peer);
            (hose.rig,hose.claw,hose.mouth,hose.way,hose.held)=(rig,claw,mouth.position,mouth.forward,Time.frameCount);
        }

        internal void Fill(int peer,HeldTools.OilCan can,float dt)
        {
            if(hoses.TryGetValue(peer,out var hose) && hose.said.Oil && Time.unscaledTimeAsDouble-hose.since<Stale &&
                hose.said.At.World==OceanWorld.World && !game.InOrbit)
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
            foreach(var hose in hoses.Values) Show(hose,dt);
        }

        void Say()
        {
            var now=game.Cutter.Told;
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
            // Made when he takes the tool in hand and not with his first stroke.
            if(hose.stream==null)
            {
                if(!seen) return;
                hose.stream=new GroundStream(game,game.Cutter.Stream);
                hose.stream.Ready();
            }
            ref var said=ref hose.said;
            var source=new GroundStream.Source { Mouth=hose.mouth,Way=hose.way };
            if(seen && (hose.claw==null || hose.claw.Mode==HeldTools.ClawMode.Dig && hose.claw.Open>=50) && said.Doing!=GroundTool.Work.None && Time.unscaledTimeAsDouble-hose.since<Stale && said.At.World==OceanWorld.World && !game.InOrbit)
            {
                var to=new double3(said.At.East,said.At.Level,said.At.North);
                bool jump=!hose.on || math.distance(hose.at,to)>2.5;
                float glide=jump?1:1-Mathf.Exp(-18*dt);
                hose.at=math.lerp(hose.at,to,glide);
                hose.outward=Vector3.Lerp(hose.outward,said.Outward,glide);
                var stuff=GroundLedger.Stuff(said.At.World,hose.at.x,hose.at.y-said.Drop-.1,hose.at.z);
                hose.stuff=jump?stuff:math.lerp(hose.stuff,stuff,1-Mathf.Exp(-9*dt));
                hose.on=true;
                source.Doing=said.Doing;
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
            hose.stream.Tick(source,null,!seen,dt);
            if(seen && hose.claw!=null)
            {
                hose.claw.Flow(source.Doing,said.Level,dt);
                if(hose.on) hose.claw.Tint(CrashPlume.Lit(CrashPlume.Tint(said.At.World,hose.at.x,hose.at.z,0)));
            }
            else if(seen) hose.rig.Tick(source.Doing,said.Level,GroundTool.Shade(source.Doing),dt);
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            var bytes=reader.BaseStream;
            if(!Record.Decode(reader.ReadBytes((int)(bytes.Length-bytes.Position)),out var said)) return Verdict.Malformed;
            var pilot=Pilot(source);
            if(pilot==null) return Verdict.Ignored;
            // From the feet, with what he has walked since. In an open hatch he stands on a deck.
            if(said.Oil && (!pilot.Frame.Grounded || Place.Distance(pilot.Frame.Spot,said.At)>4)) return Verdict.Ignored;
            if(said.Doing!=GroundTool.Work.None && pilot.Frame.Grounded && Place.Distance(pilot.Frame.Spot,said.At)>GroundTool.Range+4) return Verdict.Ignored;
            var hose=Of(source);
            (hose.said,hose.since)=(said,Time.unscaledTimeAsDouble);
            return Verdict.Applied;
        }

        internal override void Left(int peer)
        {
            if(hoses.Remove(peer,out var hose)) hose.stream?.Dispose();
        }

        public override void Dispose()
        {
            foreach(var hose in hoses.Values) hose.stream?.Dispose();
            hoses.Clear();
        }
    }
}
