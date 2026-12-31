using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Two or three Tuftlings live with each Lowmane family on Lumen. One keeps
    // watch from a back while the others eat what the herd leaves, and they take
    // turns. Seed, clock and the shared poses of the herd say where each wants to
    // be, so nothing about them is saved or sent.
    public sealed partial class FaunaField
    {
        readonly Dictionary<uint,TuftlingFlock> tuftlings=new();
        readonly List<uint> strayed=new();

        internal readonly List<FaunaContact> TuftlingEyes=new();

        void LeaveTuftlings()
        {
            felt?.Dispose();
            felt=null;
            foreach(var flock in tuftlings.Values) flock.Dispose();
            tuftlings.Clear();
            TuftlingEyes.Clear();
        }

        void Tuftlings(float dt,bool draw)
        {
            TuftlingEyes.Clear();
            if(world!=2)
            {
                if(tuftlings.Count!=0) LeaveTuftlings();
                return;
            }
            if(draw) TuftlingBeds(LifeClock.Now);
            for(int i=0;i<Count;i++)
            {
                ref readonly var p=ref animals[i].pose;
                if(p.Species==FaunaKinds.Lowmane && !p.Dead && p.Herd!=0 && !tuftlings.ContainsKey(p.Herd))
                    tuftlings.Add(p.Herd,new TuftlingFlock(p.Herd,game));
            }
            strayed.Clear();
            foreach(var (herd,flock) in tuftlings)
                if(!flock.Tick(this,LifeClock.Now,dt,draw)) strayed.Add(herd);
            foreach(uint herd in strayed)
            {
                tuftlings[herd].Dispose();
                tuftlings.Remove(herd);
            }
        }

        int Rider(uint id)
        {
            for(int i=0;i<Count;i++) if(animals[i].pose.Id==id && !animals[i].pose.Dead) return i;
            return -1;
        }

        // Where a small animal stands on the fleece. The drawn spine carries it when
        // there is one, so it rides on the coat that the player sees.
        void Saddle(int index,bool hump,out double e,out double n,out float y)
        {
            ref readonly var a=ref animals[index];
            ref readonly var p=ref a.pose;
            // The top of the coat over spine4 and spine2 of Lowmane.bytes, a little way in.
            var spot=hump?new Vector3(0,1.465f,.31f):new Vector3(0,1.262f,-.30f);
            if(models.Carried(in p,hump?2:4,ref spot))
            {
                var v=game.Rotation*spot;
                (e,n,y)=(east+v.x,north+v.z,height+v.y);
                return;
            }
            var build=FaunaModels.Build(p.Species);
            e=p.East+p.Direction.x*spot.z*p.Scale;
            n=p.North+p.Direction.y*spot.z*p.Scale;
            y=a.ground+p.Scale*(spot.y-.5f*(build.KneelBy+build.SitBy)*p.Rest);
        }

        sealed partial class TuftlingFlock : IDisposable
        {
            const double Watch=75, Overlap=20;   // Seconds of one turn as lookout. The old one waits for the new one
            const float Gather=.12f, Settle=.16f; // Seconds of the crouch before a jump and of the landing after it
            const float Hop=.44f, Leap=1.35f;    // Metres of an easy hop, and from how far it jumps onto a back
            const float CallReach=48, Heard=100; // Metres to the herd, and to the ears of a player who was just seen
            static readonly float Gravity=(float)(OceanWorld.Mu(2)/(OceanWorld.RadiusOf(2)*OceanWorld.RadiusOf(2)));

            sealed class Bird
            {
                internal uint id,host;
                internal bool placed,up,hump; // On the back of its host, and on which end
                internal double east,north;
                internal float ground,heading;
                // The jump under way. Its end moves along when that is a back.
                internal bool jumps,mounts,ontoHump;
                internal uint onto;
                internal double fromEast,fromNorth,toEast,toNorth;
                internal float fromGround,toGround,fromHeading,toHeading,age,air,far;
                internal float still,landed=1,scan,called=99,wary;
                internal Vector2 danger;
                internal Goal goal;
            }

            struct Goal
            {
                internal int host;
                internal bool up,hump,eats,sleeps;
                internal double east,north;
                internal Vector2 face;
            }

            readonly uint herd;
            readonly Bird[] birds;
            readonly GameObject bank=new("Tuftling calls");
            readonly PocketbillAudio.Cue voice;
            readonly List<int> hosts=new();
            float quiet=99,pause=Least,calm;
            const float Least=13;

            internal static int Size(uint herd) => 2+(int)(LifeHash.Of(herd,921)&1);

            internal TuftlingFlock(uint herd,Expedition game)
            {
                this.herd=herd;
                birds=new Bird[Size(herd)];
                for(int i=0;i<birds.Length;i++) birds[i]=new Bird{id=LifeHash.Of(herd,922,(uint)i),scan=.07f*i};
                bank.transform.SetParent(game.weather.transform,false);
                voice=new(bank.transform,"TuftlingAlarm",Heard,12);
            }

            public void Dispose() => UnityEngine.Object.Destroy(bank);

            internal bool Tick(FaunaField field,double now,float dt,bool draw)
            {
                hosts.Clear();
                for(int i=0;i<field.Count;i++)
                {
                    ref readonly var p=ref field.animals[i].pose;
                    if(p.Herd!=herd || p.Dead || p.Species!=FaunaKinds.Lowmane || p.Maturity<1) continue;
                    // By seat, for the order in the field differs between two players.
                    int at=hosts.Count;
                    while(at>0 && field.animals[hosts[at-1]].pose.Seat>p.Seat) at--;
                    hosts.Insert(at,i);
                }
                if(hosts.Count==0) return false;
                quiet+=dt;
                if((calm+=dt)>60) pause=Least;
                for(int i=0;i<birds.Length;i++)
                {
                    var b=birds[i];
                    if(dt>0) Move(field,b,i,now,dt);
                    if(draw && b.placed) Show(field,b,now,dt);
                }
                return true;
            }

            // The lookout sits high. The others are at fresh dung, or where a grazer
            // has just swept the snow. In the black hours all sleep against one flank.
            Goal Want(FaunaField field,Bird b,int index,double now)
            {
                double turn=now/Watch+LifeHash.Unit(herd,923);
                long shift=(long)Math.Floor(turn);
                uint slot=unchecked((uint)shift);
                int lookout=(int)(shift%birds.Length), before=(int)((shift+birds.Length-1)%birds.Length);
                bool relieved=(turn-shift)*Watch>Overlap;
                int first=hosts[(int)(LifeHash.Of(herd,924,slot/2)%(uint)hosts.Count)];
                var goal=new Goal{host=first,hump=true};
                ref readonly var bed=ref field.animals[hosts[0]].pose;
                if(field.Night && bed.Rest>.6f && quiet>20)
                {
                    float side=(herd&1)==0?1:-1;
                    var ahead=bed.Direction;
                    var right=new Vector2(ahead.y,-ahead.x)*side;
                    var spot=(right*.74f+ahead*(.19f*(index-.5f*(birds.Length-1))-.08f))*bed.Scale;
                    (goal.host,goal.sleeps,goal.face)=(hosts[0],true,ahead);
                    (goal.east,goal.north)=(bed.East+spot.x,bed.North+spot.y);
                    return goal;
                }
                // After a call those on the ground jump onto the nearest back.
                if(quiet<9)
                {
                    goal.up=true;
                    if(b.up) { goal.host=field.Rider(b.host); goal.hump=b.hump; }
                    else goal.host=Nearest(field,b);
                    if(goal.host<0) goal.host=first;
                }
                else if(index==lookout || index==before && !relieved)
                {
                    goal.up=true;
                    if(index!=lookout && b.up) { goal.host=field.Rider(b.host); goal.hump=b.hump; }
                    if(goal.host<0) goal.host=first;
                }
                if(goal.up)
                {
                    // Not on one that a person can reach.
                    if(field.Beside(in field.animals[goal.host].pose,3.5f)) goal.host=Farthest(field);
                    // Two never share a place.
                    foreach(var other in birds)
                        if(other!=b && other.placed && (other.up && other.host==field.animals[goal.host].pose.Id && other.hump==goal.hump ||
                            other.jumps && other.mounts && other.onto==field.animals[goal.host].pose.Id && other.ontoHump==goal.hump)) { goal.hump=!goal.hump; break; }
                    return goal;
                }
                goal.host=hosts[(int)(LifeHash.Of(herd,925,slot,(uint)index)%(uint)hosts.Count)];
                goal.eats=true;
                float bearing=6.2832f*LifeHash.Unit(b.id,926,slot);
                foreach(int i in hosts)
                {
                    ref readonly var heap=ref field.animals[i].dung;
                    if(heap.units==0 || heap.fade>.5f || field.animals[i].pose.Speed>.5f) continue;
                    double north=LifeLand.Nearest(heap.north,b.placed?b.north:field.animals[i].pose.North);
                    var away=Bearing(bearing)*.24f;
                    if(To(in field.animals[i].pose,heap.east,north).sqrMagnitude>10*10) continue;
                    (goal.host,goal.east,goal.north,goal.face)=(i,heap.east+away.x,north+away.y,-away);
                    return goal;
                }
                ref readonly var p=ref field.animals[goal.host].pose;
                var way=p.Direction;
                var flank=new Vector2(way.y,-way.x)*((LifeHash.Of(b.id,927,slot)&1)==0?1:-1);
                // Beside the muzzle of one that eats, behind one that walks.
                var place=(p.Speed>.25f?way*-1.7f+flank*.5f:way*1.2f+flank*.85f)*p.Scale;
                (goal.east,goal.north)=(p.East+place.x,p.North+place.y);
                goal.face=p.Speed>.25f?way:-flank+way*.3f;
                return goal;
            }

            int Nearest(FaunaField field,Bird b)
            {
                int best=hosts[0];
                float least=float.PositiveInfinity;
                foreach(int i in hosts)
                {
                    float d=To(in field.animals[i].pose,b.east,b.north).sqrMagnitude;
                    if(d<least) (best,least)=(i,d);
                }
                return best;
            }

            int Farthest(FaunaField field)
            {
                int best=hosts[0];
                float most=-1;
                foreach(int i in hosts)
                {
                    float d=field.PersonAt(in field.animals[i].pose);
                    if(d>most) (best,most)=(i,d);
                }
                return best;
            }

            void Move(FaunaField field,Bird b,int index,double now,float dt)
            {
                b.called+=dt;
                b.landed+=dt;
                b.wary=Max(0,b.wary-dt);
                var goal=b.goal=Want(field,b,index,now);
                if(!b.placed || !b.jumps && DistanceSq(b.east-goal.east,b.north-goal.north)>60*60 && !goal.up && !b.up)
                {
                    // Seen for the first time, or left far behind: it is where it wants to be.
                    b.placed=true;
                    b.jumps=false;
                    b.up=goal.up;
                    b.hump=goal.hump;
                    b.host=field.animals[goal.host].pose.Id;
                    if(goal.up) field.Saddle(goal.host,goal.hump,out b.east,out b.north,out b.ground);
                    else
                    {
                        (b.east,b.north)=(goal.east,goal.north);
                        if(!OceanWorld.TryFloor(b.east,b.north,out b.ground)) { b.placed=false; return; }
                    }
                    b.heading=goal.face==Vector2.zero?6.2832f*LifeHash.Unit(b.id,928):Atan2(goal.face.x,goal.face.y);
                }
                if(b.jumps) Fly(field,b,dt);
                else
                {
                    int host=b.up?field.Rider(b.host):-1;
                    if(host>=0) field.Saddle(host,b.hump,out b.east,out b.north,out b.ground);
                    else
                    {
                        b.up=false;
                        if(OceanWorld.TryFloor(b.east,b.north,out float floor)) b.ground=floor;
                    }
                    b.still+=dt;
                    if(b.landed>=Settle) Decide(field,b,in goal,now);
                }
                Heed(field,b,in goal,now,dt);
            }

            void Fly(FaunaField field,Bird b,float dt)
            {
                b.age+=dt;
                if(b.mounts)
                {
                    int host=field.Rider(b.onto);
                    if(host>=0) field.Saddle(host,b.ontoHump,out b.toEast,out b.toNorth,out b.toGround);
                    else if(OceanWorld.TryFloor(b.toEast,b.toNorth,out float floor)) (b.mounts,b.toGround)=(false,floor);
                }
                float s=Clamp01((b.age-Gather)/b.air);
                if(b.up && s==0)
                {
                    int host=field.Rider(b.host);
                    if(host>=0) field.Saddle(host,b.hump,out b.fromEast,out b.fromNorth,out b.fromGround);
                }
                b.east=b.fromEast+(b.toEast-b.fromEast)*s;
                b.north=b.fromNorth+(b.toNorth-b.fromNorth)*s;
                b.ground=Lerp(b.fromGround,b.toGround,s)+.5f*Gravity*b.air*b.air*s*(1-s);
                b.heading=b.fromHeading+Mathf.DeltaAngle(b.fromHeading*Rad2Deg,b.toHeading*Rad2Deg)*Deg2Rad*SmoothStep(0,1,s*1.6f);
                if(s<1) return;
                b.jumps=false;
                b.up=b.mounts;
                (b.host,b.hump)=(b.onto,b.ontoHump);
                b.landed=0;
                b.still=0;
            }

            // Every jump is chosen when the last one has landed, so its feet stay where they are.
            void Decide(FaunaField field,Bird b,in Goal goal,double now)
            {
                ref readonly var host=ref field.animals[goal.host].pose;
                if(goal.up)
                {
                    if(b.up && b.host==host.Id)
                    {
                        if(b.hump!=goal.hump) Mount(field,b,goal.host,goal.hump);
                        else Turn(b,b.danger!=Vector2.zero && b.wary>0?Atan2(b.danger.x,b.danger.y):
                            6.2832f*LifeHash.Unit(b.id,929,unchecked((uint)(long)Math.Floor(now/6.5+b.id%7*.14))));
                        return;
                    }
                    field.Saddle(goal.host,goal.hump,out double e,out double n,out _);
                    var up=new Vector2((float)(e-b.east),(float)(n-b.north));
                    if(!b.up && up.magnitude<Leap) Mount(field,b,goal.host,goal.hump);
                    else Travel(field,b,up,host.Speed);
                    return;
                }
                var to=new Vector2((float)(goal.east-b.east),(float)(goal.north-b.north));
                if(b.up || to.magnitude>(b.still>.8f?.30f:.10f)) Travel(field,b,to,host.Speed);
                else if(goal.face!=Vector2.zero) Turn(b,Atan2(goal.face.x,goal.face.y));
            }

            void Turn(Bird b,float heading)
            {
                if(Abs(DeltaAngle(b.heading*Rad2Deg,heading*Rad2Deg))<28) return;
                Jump(b,b.east,b.north,b.ground,heading,.14f);
                (b.mounts,b.onto,b.ontoHump)=(b.up,b.host,b.hump);
            }

            void Travel(FaunaField field,Bird b,Vector2 to,float pace)
            {
                float far=to.magnitude;
                var way=far>.01f?to/far:Bearing(b.heading);
                // Longer hops when it is late or the herd leaves. From a back it jumps clear of the flank.
                float length=b.up?Clamp(far,1.15f,1.6f):Min(far,quiet<9 || pace>1.5f?1.7f:far>4?1.3f:pace>.25f?.8f:Hop);
                double e=b.east+way.x*length,n=b.north+way.y*length;
                foreach(int i in hosts)
                {
                    ref readonly var p=ref field.animals[i].pose;
                    var at=-To(in p,e,n);
                    float along=Abs(Vector2.Dot(at,p.Direction)),across=Abs(at.x*p.Direction.y-at.y*p.Direction.x);
                    if(p.Rest<.3f || along>1.15f*p.Scale || across>.58f*p.Scale || b.up && p.Id==b.host) continue;
                    // One lies in the way. Over it, by its back.
                    field.Saddle(i,true,out double x,out double z,out _);
                    if(DistanceSq(x-b.east,z-b.north)<2*2) { Mount(field,b,i,true); return; }
                }
                for(int trial=0;trial<5;trial++)
                {
                    if(OceanWorld.TryFloor(e,n,out float floor) && !OceanWorld.OverlapsRock(e,n,.14f) && Depth(e,n,floor)<0)
                    {
                        float rise=Max(0,Max(b.ground,floor)-b.ground);
                        float apex=rise+(b.up?.12f:.03f+.09f*length);
                        Jump(b,e,n,floor,Atan2(way.x,way.y),Sqrt(2*apex/Gravity)+Sqrt(2*Max(.01f,b.ground+apex-floor)/Gravity));
                        b.mounts=false;
                        return;
                    }
                    // Round a rock, first to one side, then to the other.
                    var side=Bearing(Atan2(way.x,way.y)+(trial%2==0?1:-1)*(.7f+.35f*trial));
                    (e,n)=(b.east+side.x*Max(.6f,length),b.north+side.y*Max(.6f,length));
                }
            }

            void Mount(FaunaField field,Bird b,int host,bool hump)
            {
                field.Saddle(host,hump,out double e,out double n,out float y);
                float apex=Max(0,y-b.ground)+.16f;
                var way=new Vector2((float)(e-b.east),(float)(n-b.north));
                Jump(b,e,n,y,way.sqrMagnitude>.01f?Atan2(way.x,way.y):b.heading,
                    Sqrt(2*apex/Gravity)+Sqrt(2*(b.ground+apex-y)/Gravity));
                (b.mounts,b.onto,b.ontoHump)=(true,field.animals[host].pose.Id,hump);
            }

            static void Jump(Bird b,double e,double n,float y,float heading,float air)
            {
                (b.fromEast,b.fromNorth,b.fromGround,b.fromHeading)=(b.east,b.north,b.ground,b.heading);
                (b.toEast,b.toNorth,b.toGround,b.toHeading)=(e,n,y,heading);
                (b.jumps,b.age,b.air,b.far)=(true,0,air,Clamp01((air-.4f)/.7f));
            }

            // It looks five times a second. Whoever sees somebody calls, and the herd hears
            // that call like any other. For one who stays it calls more and more rarely.
            void Heed(FaunaField field,Bird b,in Goal goal,double now,float dt)
            {
                if((b.scan-=dt)>0) return;
                b.scan+=.2f;
                if(goal.sleeps && !b.jumps && !b.up) return;
                var a=Pose(b,in goal,now);
                if(!field.BillSpots(in a,b.ground,out var danger)) return;
                b.danger=danger;
                b.wary=3;
                calm=0;
                if(quiet<pause) return;
                (quiet,b.called)=(0,0);
                pause=Min(120,pause*1.8f);
                field.Hear(new FaunaCue{Kind=FaunaCueKind.GroundAlarm,East=b.east,North=b.north,Height=b.ground+.1f,Loud=CallReach,Id=b.id});
                voice.Play(field.game,field.inverse*field.Relative(b.east,b.north,b.ground+.1f));
            }

            FaunaContact Pose(Bird b,in Goal goal,double now)
            {
                float size=FaunaModels.Build(FaunaKinds.Tuftling).Size;
                bool settled=!b.jumps && b.landed>.3f;
                var a=new FaunaContact {
                    Id=b.id,Herd=herd,Species=FaunaKinds.Tuftling,Scale=size,FullScale=size,Maturity=1,Vitality=1,
                    East=b.east,North=b.north,Direction=Bearing(b.heading),Travel=Vector2.up,
                    Rest=settled && goal.sleeps && !b.up?1:0,Alarm=b.wary>0?1:0,Vigilance=b.up?.35f:0
                };
                if(b.jumps)
                {
                    a.Leap=Clamp01((b.age-Gather)/b.air);
                    a.Air=new Vector4(a.Leap>0?1-Clamp01(a.Leap*8):SmoothStep(0,1,b.age/Gather),0,b.far,0);
                }
                else a.Air.y=1-SmoothStep(0,1,b.landed/Settle);
                if(b.called<TuftlingMotion.Call) (a.Act,a.ActAge)=(FaunaAct.Call,b.called);
                else if(settled && goal.eats && !b.up && b.wary<=0) (a.Act,a.ActAge)=(FaunaAct.Dig,b.still);
                else if(b.up) a.Act=FaunaAct.Watch;
                float turn=b.wary>0 && b.danger!=Vector2.zero?DeltaAngle(b.heading*Rad2Deg,Atan2(b.danger.x,b.danger.y)*Rad2Deg):0;
                TuftlingMotion.Look(ref a,(float)(now%4096),turn);
                return a;
            }

            void Show(FaunaField field,Bird b,double now,float dt)
            {
                var a=Pose(b,in b.goal,now);
                a.Position=field.inverse*field.Relative(b.east,b.north,b.ground);
                a.Up=a.Normal=field.inverse*Vector3.up;
                a.Forward=field.inverse*new Vector3(a.Direction.x,0,a.Direction.y);
                float range=(a.Position-field.game.eyes.transform.position).sqrMagnitude;
                if(range>70*70) return;
                if(dt>0 && !b.up && range<6*6) ContactAudio(field.game,b,in a,dt);
                field.TuftlingEyes.Add(a);
                field.models.Draw(in a,range<20*20,(float)(now%4096));
                field.Rendered++;
            }
        }

        // How far the nearest person is from an animal.
        float PersonAt(in FaunaContact p)
        {
            float least=float.PositiveInfinity;
            for(int i=0;i<cueCount;i++)
                if(cues[i].Kind==FaunaCueKind.Person) least=Min(least,To(in p,cues[i].East,cues[i].North).magnitude);
            return least;
        }

        bool Beside(in FaunaContact p,float metres) => PersonAt(in p)<metres;
    }
}
