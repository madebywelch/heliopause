using System;
using System.IO;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // A grazing group shares hunters, guards and calves. Replicate in arc
    // metres. Deck transforms and terrain foot placement stay local.
    internal sealed class CrewWildlife : CrewReplica
    {
        internal const float AuthorityRadius=180;
        const float Interval=.1f;
        Sample[] incoming=new Sample[FaunaField.Capacity], current=new Sample[FaunaField.Capacity];
        int count,owner=-1,world=-1;
        float received,remaining,next;
        bool fresh;
        internal bool Following { get; private set; }
        internal int Received { get; private set; }

        internal CrewWildlife(CrewSession crew,Expedition game):base(crew,game) {}

        internal struct Sample
        {
            internal FaunaContact pose;
            internal Vector2 home,course;
            internal float ground;
            internal Vector3 slope;
            internal uint guardian;
            internal float restPhase,lane,escape,recovery,returnDelay,age,cooldown;
            internal bool hungry;

            static byte Unit(float v) => (byte)RoundToInt(255*Clamp01(v));
            static sbyte Signed(float v) => (sbyte)RoundToInt(127*Clamp(v,-1,1));
            static float Signed(BinaryReader r) => Max(-1,r.ReadSByte()/127f);
            static short Angle(Vector2 v) => (short)RoundToInt(Atan2(v.x,v.y)*(32767/PI));
            static Vector2 Direction(short a) => new(Sin(a*(PI/32767)),Cos(a*(PI/32767)));

            static string Meal(int world,int code) => code switch
            {
                0 => null,
                1 or 2 => FloraLineage.For(world,code+1,0).SpeciesName,
                _ => new FaunaContact { Species=code-3 }.Name
            };

            internal void Write(BinaryWriter w,int world)
            {
                ref var p=ref pose;
                w.Write(p.Id); w.Write(p.Herd); w.Write((byte)p.Species); w.Write((byte)p.Rank);
                w.Write(p.East); w.Write(p.North); w.Write(ground);
                w.Write(home.x); w.Write(home.y);
                w.Write(Signed(slope.x)); w.Write(Signed(slope.z));
                w.Write(Angle(p.Direction)); w.Write(Angle(p.Travel));
                w.Write(p.Speed); w.Write(p.Phase); w.Write(p.TurnRate);
                w.Write(Signed(p.Side)); w.Write(Unit(p.Reverse)); w.Write(Signed(p.Attention));
                w.Write(Unit(p.Alarm)); w.Write(Unit(p.Rest)); w.Write(Unit(p.Graze));
                w.Write(Unit(p.Vigilance)); w.Write(Unit(p.Hunger)); w.Write(Unit(p.Stamina)); w.Write(Unit(p.Pounce));
                w.Write((byte)((p.Sentinel?1:0)|(p.Running?2:0)|(p.Watching?4:0)|
                    (p.Regrouping?8:0)|(p.Feeding?16:0)));
                w.Write((byte)p.Hunt); w.Write(p.Quarry); w.Write(guardian);
                w.Write(Signed(course.x)); w.Write(Signed(course.y));
                w.Write(Unit(restPhase));
                if(p.Predator)
                {
                    w.Write(age); w.Write(cooldown); w.Write(escape);
                }
                else
                {
                    w.Write(lane); w.Write(escape); w.Write(recovery); w.Write(returnDelay); w.Write(hungry);
                }
                w.Write(p.Plant.x); w.Write(p.Plant.y);
                byte food=0;
                if(p.FeedingOn!=null)
                    for(byte i=1;i<=6;i++) if(Meal(world,i)==p.FeedingOn) { food=i; break; }
                w.Write(food);
            }

            // Strange: well formed, but this machine works out a different
            // animal for that herd and age. Rounding can differ by one birth.
            internal bool Read(BinaryReader r,int world,double age,ref bool strange)
            {
                this=default;
                ref var p=ref pose;
                uint id=r.ReadUInt32();
                p.Herd=r.ReadUInt32(); p.Species=r.ReadByte(); p.Rank=r.ReadByte();
                if(p.Species>FaunaPopulation.Riftstalker || p.Rank>=(p.Predator?1:FaunaPopulation.MaxFamily)) return false;
                bool other=!FaunaPopulation.Profile(ref p,age) || p.Id!=id;
                strange|=other;
                p.Id=id;
                p.East=r.ReadDouble(); p.North=r.ReadDouble(); ground=r.ReadSingle();
                home=new(r.ReadSingle(),r.ReadSingle());
                float x=Signed(r),z=Signed(r);
                if(x*x+z*z>.25f) return false;
                slope=new(x,Sqrt(1-x*x-z*z),z);
                p.Direction=Direction(r.ReadInt16()); p.Travel=Direction(r.ReadInt16());
                p.Speed=r.ReadSingle(); p.Phase=r.ReadSingle(); p.TurnRate=r.ReadSingle();
                p.Side=Signed(r); p.Reverse=r.ReadByte()/255f; p.Attention=Signed(r);
                p.Alarm=r.ReadByte()/255f; p.Rest=r.ReadByte()/255f; p.Graze=r.ReadByte()/255f;
                p.Vigilance=r.ReadByte()/255f; p.Hunger=r.ReadByte()/255f;
                p.Stamina=r.ReadByte()/255f; p.Pounce=r.ReadByte()/255f;
                byte flags=r.ReadByte();
                p.Sentinel=(flags&1)!=0; p.Running=(flags&2)!=0; p.Watching=(flags&4)!=0;
                p.Regrouping=(flags&8)!=0; p.Feeding=(flags&16)!=0;
                p.Turn=p.TurnRate/(p.Running?2.8f:1.75f);
                p.Hunt=(HuntPhase)r.ReadByte(); p.Quarry=r.ReadUInt32(); guardian=r.ReadUInt32();
                course=new(Signed(r),Signed(r));
                restPhase=r.ReadByte()/255f;
                if(p.Predator)
                {
                    this.age=r.ReadSingle(); cooldown=r.ReadSingle(); escape=r.ReadSingle();
                    if(!(this.age is >=0 and <=1e10f && cooldown is >=0 and <=600)) return false;
                }
                else
                {
                    lane=r.ReadSingle(); escape=r.ReadSingle(); recovery=r.ReadSingle(); returnDelay=r.ReadSingle();
                    int appetite=r.ReadByte();
                    if(!(Abs(lane)<=FaunaPopulation.MaxFamily && recovery is >=0 and <=20 &&
                        returnDelay is >=0 and <=30 && appetite<=1)) return false;
                    hungry=appetite==1;
                }
                if(!(escape is >=0 and <=5)) return false;
                p.Plant=new(r.ReadSingle(),r.ReadSingle());
                int food=r.ReadByte();
                if(flags>31 || food>6 || (int)p.Hunt>(int)HuntPhase.Resting ||
                    !other && p.Sentinel && (p.Predator || p.Age is FaunaAge.Juvenile or FaunaAge.Adolescent)) return false;
                p.FeedingOn=Meal(world,food);
                p.Role=FaunaPopulation.Role(in p);
                return Math.Abs(p.East)<=1e9 && Math.Abs(p.North)<=1e9 && ground is >=-100 and <=2000 &&
                    home.sqrMagnitude<=1e8f && p.Speed is >=0 and <=40 && p.Phase is >=0 and <=6.284f &&
                    Abs(p.TurnRate)<20 && p.Plant.sqrMagnitude<=400;
            }
        }

        internal static Verdict Decode(BinaryReader r,Sample[] samples,out int world,out uint seed,out int count)
        {
            bool strange=false;
            world=r.ReadByte(); seed=r.ReadUInt32();
            double age=r.ReadDouble();
            count=r.ReadByte();
            if((uint)world>=OceanWorld.WorldCount || count>samples.Length || !(age is >=0 and <=1e10)) return Verdict.Malformed;
            for(int i=0;i<count;i++)
            {
                if(!samples[i].Read(r,world,age,ref strange)) return Verdict.Malformed;
                ref var p=ref samples[i].pose;
                for(int j=0;j<i;j++)
                {
                    ref var other=ref samples[j].pose;
                    if(other.Id==p.Id || other.Herd==p.Herd &&
                        (other.Rank==p.Rank || other.Species!=p.Species)) return Verdict.Malformed;
                }
            }
            if(r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
            return strange ? Verdict.Ignored : Verdict.Applied;
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            var verdict=Decode(reader,incoming,out int body,out uint seed,out int size);
            if(verdict!=Verdict.Applied) return verdict;
            if(body!=OceanWorld.World || seed!=OceanWorld.Seed(body) ||
                source!=Authority(crew.LocalPeer,AuthorityRadius)) return Verdict.Ignored;
            float now=Time.unscaledTime;
            remaining=Following && owner==source && world==body ? Clamp(now-received,Interval*.5f,.2f) : 0;
            received=now;
            owner=source;
            world=body;
            count=size;
            (current,incoming)=(incoming,current);
            fresh=true;
            Received++;
            return Verdict.Applied;
        }

        internal override void Tick(float dt,bool publish)
        {
            if(!publish || crew.Pilots.Length<2 || Time.unscaledTime<next || game.Fauna==null ||
                game.InOrbit || game.Lost || game.Route.Active || game.Altitude>370) return;
            next=Time.unscaledTime+Interval;
            // A chain of three observers can span more than one radius. Its
            // middle pilot passes on the same herd without advancing new AI.
            // Each edge points at a lower peer ID, so cycles are impossible.
            bool audience=false;
            foreach(var pilot in crew.Pilots)
                if(pilot.Peer!=crew.LocalPeer && Authority(pilot.Peer,AuthorityRadius)==crew.LocalPeer)
                {
                    audience=true;
                    break;
                }
            if(!audience) return;
            using var stream=new MemoryStream(3584);
            using var writer=new BinaryWriter(stream);
            if(game.Fauna.WriteHerd(writer)) Send(stream.ToArray());
        }

        internal bool Follow(FaunaField field,float dt)
        {
            Following=owner>=0 && world==OceanWorld.World && Time.unscaledTime-received<.65f &&
                owner==Authority(crew.LocalPeer,AuthorityRadius);
            if(!Following) { owner=-1; return false; }
            if(fresh || remaining>0)
            {
                field.FollowHerd(current,count,remaining>dt?dt/remaining:1,fresh);
                fresh=false;
                remaining=Max(0,remaining-dt);
            }
            return true;
        }

        internal override void Left(int peer)
        {
            if(owner==peer) { owner=-1; Following=false; }
        }
    }

    public sealed partial class FaunaField
    {
        struct Observer
        {
            public Vector3 hull,feet,velocity;
            public float avoid;
            public bool walking;
        }

        readonly Observer[] observers=new Observer[CrewCoordinates.Capacity];
        int visitors;

        void ObserveCrew()
        {
            visitors=0;
            var crew=game.Crew;
            if(crew==null || !crew.Active) return;
            foreach(var pilot in crew.Pilots)
            {
                if(pilot.Peer==crew.LocalPeer || pilot.Frame.Lost) continue;
                var captain=crew.Pilot(pilot.Aboard);
                if(captain==null) continue;
                ref var frame=ref captain.Frame;
                if(frame.World!=world || frame.Orbit || frame.InTransfer || frame.Lost) continue;
                var hull=Relative(frame.Latitude*OceanWorld.Radius,frame.Longitude*OceanWorld.Radius,(float)frame.Altitude);
                bool powered=frame.Output>.01f || frame.Velocity.sqrMagnitude>1;
                observers[visitors++]=new Observer {
                    hull=hull,walking=pilot.Frame.Outside,feet=hull+frame.Rotation*pilot.Frame.Feet,
                    velocity=frame.Velocity,avoid=powered?12+42*frame.Output+Min(22,frame.Velocity.magnitude):0
                };
            }
        }

        internal bool WriteHerd(BinaryWriter w)
        {
            if(world!=OceanWorld.World || seed!=OceanWorld.Seed(world)) return false;
            double now=game.EcologyTime;
            w.Write((byte)world); w.Write(seed); w.Write(now);
            long at=w.BaseStream.Position;
            w.Write((byte)0);
            byte count=0;
            for(int i=0;i<Count;i++)
            {
                ref var a=ref animals[i];
                ref var p=ref a.pose;
                // On a handoff the receiving clock may still be in a vacant
                // generation slot. Never send an ID from the wrong generation.
                var check=p;
                if(!FaunaPopulation.Profile(ref check,now) || check.Id!=p.Id) continue;
                var sample=new CrewWildlife.Sample {
                    pose=p,ground=a.ground,slope=a.slope,course=p.Predator?a.hunt.escape:a.member.Course,
                    guardian=a.member.Guardian,restPhase=a.member.restPhase,lane=a.member.lane,
                    escape=p.Predator?a.hunt.fear:a.member.escape,recovery=a.member.recovery,
                    returnDelay=a.member.returnDelay,hungry=a.member.hungry,age=a.hunt.age,cooldown=a.hunt.cooldown,
                    home=new Vector2((float)(a.homeX-p.East),(float)(a.homeZ-p.North))
                };
                sample.Write(w,world);
                count++;
            }
            w.BaseStream.Position=at;
            w.Write(count);
            w.BaseStream.Position=w.BaseStream.Length;
            return true;
        }

        static float BlendAngle(float from,float to,float t) =>
            from+Mathf.DeltaAngle(from*Rad2Deg,to*Rad2Deg)*Deg2Rad*t;

        internal void FollowHerd(CrewWildlife.Sample[] flock,int count,float t,bool fresh)
        {
            if(fresh)
            {
                for(int i=Count-1;i>=0;i--)
                {
                    ref var a=ref animals[i];
                    int j=0;
                    while(j<count && flock[j].pose.Id!=a.pose.Id) j++;
                    if(j==count || WasKilled(a.pose.Id))
                    {
                        Detector.Forget(a.pose.Id);
                        Remove(i);
                    }
                    else { a.forage.Reject(); a.trail.Clear(); }
                }
            }
            for(int i=0;i<count;i++)
            {
                ref var sample=ref flock[i];
                var p=sample.pose;
                if(WasKilled(p.Id)) continue;
                int index=Live(p.Id);
                if(index<0)
                {
                    if(Count==Capacity) continue;
                    index=Count;
                    Introduce(p,p.East,p.North,sample.ground,sample.slope,Atan2(p.Direction.x,p.Direction.y));
                }
                ref var a=ref animals[index];
                ref var old=ref a.pose;
                float blend=DistanceSq(old.East-p.East,old.North-p.North)>16?1:t;
                a.homeX=p.East+sample.home.x;
                a.homeZ=p.North+sample.home.y;
                p.East+=(old.East-p.East)*(1-blend);
                p.North+=(old.North-p.North)*(1-blend);
                p.Speed=Lerp(old.Speed,p.Speed,blend);
                // A calf can cover more than half a stride between packets.
                // Always advance the stride, even as heading turns backwards.
                if(blend<1) p.Phase=Repeat(old.Phase+Repeat(p.Phase-old.Phase,Tau)*blend,Tau);
                p.Rest=Lerp(old.Rest,p.Rest,blend);
                p.Graze=Lerp(old.Graze,p.Graze,blend);
                p.Pounce=Lerp(old.Pounce,p.Pounce,blend);
                p.Scuffs=a.feet.offsets;
                p.FamilySize=old.FamilySize;
                a.heading=BlendAngle(a.heading,Atan2(p.Direction.x,p.Direction.y),blend);
                a.turn=p.TurnRate;
                p.Direction=Bearing(a.heading);
                a.ground=Lerp(a.ground,sample.ground,blend);
                a.slope=Vector3.Lerp(a.slope,sample.slope,blend).normalized;
                a.pose=p;

                // Preserve course, appetite, family bonds and velocity on
                // takeover. The new owner replans terrain paths locally.
                ref var mind=ref a.member;
                mind.Course=sample.course;
                mind.Guardian=sample.guardian;
                mind.Sentinel=p.Sentinel;
                mind.Appetite=p.Hunger;
                mind.Running=p.Running;
                mind.Feeding=p.Feeding;
                mind.Regrouping=p.Regrouping;
                mind.Watching=p.Watching;
                mind.Rest=p.Rest;
                mind.restPhase=sample.restPhase;
                mind.hungry=sample.hungry;
                mind.escape=sample.escape;
                mind.recovery=sample.recovery;
                mind.returnDelay=sample.returnDelay;
                mind.lane=sample.lane;
                mind.velocity=(Across(p.Direction)*p.Travel.x+p.Direction*p.Travel.y)*p.Speed;
                if(p.Predator)
                {
                    a.hunt.cooldown=sample.cooldown;
                    a.hunt.age=sample.age;
                    a.hunt.fear=sample.escape;
                    a.hunt.escape=sample.course;
                    int quarry=Live(p.Quarry);
                    if(quarry>=0)
                    {
                        a.hunt.x=animals[quarry].pose.East;
                        a.hunt.z=animals[quarry].pose.North;
                    }
                }
            }
        }
    }
}
