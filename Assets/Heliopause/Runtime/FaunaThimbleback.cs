using System;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // One catchment per loaded sedge patch. Root positions already include
    // thinning, exposed rock, landing clearances and disturbed ground.
    public sealed partial class FloraField
    {
        internal bool Bank(int i,int j,out ThimbleNest nest)
        {
            nest=default;
            var sedge=layers[3].At(i,j);
            if(sedge.x!=i || sedge.z!=j || sedge.count==0) return false;
            double x=i*GrassSide,z=j*GrassSide;
            var ferns=Stand(1,x+GrassSide/2,z+GrassSide/2);
            if(ferns==null) return false;
            for(int k=0;k<ferns.count;k++)
            {
                ref var fern=ref ferns.plants[k];
                if(fern.buried || fern.ground is <1.2f or >12 || fern.water<.52f ||
                    LifeHash.Unit(fern.lineageSite,17)>.18f) continue;
                double e=ferns.x*ShrubSide+fern.root.x,n=ferns.z*ShrubSide+fern.root.z;
                if(e<x || e>=x+GrassSide || n<z || n>=z+GrassSide) continue;
                var habitat=Habitat.Sample(e,n,fern.ground,Vector3.up);
                if(habitat.Region.Marsh<.38f || habitat.Clearance<1 || habitat.Zone.Celsius is <7 or >29) continue;

                // A wet tuft sheds about ten usable tips per long day
                // (typical litter .055 x 180). Leave the rest to decomposers.
                int tips=FloorToInt(GrassRows*GrassRows*sedge.litter*180*fern.water);
                float rain=Moisture(e,n)*fern.adultScale;
                if(!ThimbleNest.Provision(e,n,fern.ground,tips,rain,out nest)) continue;
                nest.key=fern.lineageSite;
                float best=float.MaxValue;
                for(int s=0;s<sedge.count;s++)
                {
                    ref var blade=ref sedge.plants[s];
                    if(blade.buried || blade.ground<1 || Abs(blade.ground-fern.ground)>.14f) continue;
                    var delta=new Vector2((float)(x-e)+blade.root.x,(float)(z-n)+blade.root.z);
                    float score=Abs(delta.sqrMagnitude-1.96f);
                    if(score>=best || score>.85f) continue;
                    best=score;
                    nest.path=delta;
                }
                if(best==float.MaxValue) continue;
                var way=nest.path.normalized;
                nest.east=e+.24f*way.x;
                nest.north=n+.24f*way.y;
                nest.path-=way*.44f;
                if(nest.ClearPath()) return true;
            }
            return false;
        }
    }

    internal struct ThimbleNest
    {
        internal double east,north;
        internal uint key;
        internal Vector2 path;
        internal int cache;
        internal bool brood;
        WorldClimate.Day day;
        internal int interval;

        // One blade per trip. Six per adult per hour, six more for the
        // brood. Count both daylight meals and the whole night in advance.
        internal static bool Provision(double x,double z,float y,int tips,float rain,out ThimbleNest nest)
        {
            nest=default;
            var d=WorldClimate.DayAt(0,x/Radius,z/Radius,y,LifeClock.Now);
            float cold=WorldClimate.Felt(d.Low,d.Mean,1,1,false);
            float hot=WorldClimate.Felt(d.High,d.Mean,1,1);
            if(cold<5 || hot>32 || rain<.28f) return false;
            int hours=Max(55,CeilToInt((float)(d.Length/7200)));
            // Reserve the hottest and coldest hours for shelter. A fern
            // needs half again as much leaf catchment to water hatchlings.
            const int pair=144,family=96;
            // Both schedules fill the same window (24 x 144 = 36 x 96).
            double window=24*hours*pair;
            if(tips<24*hours || d.Length*.5<window+23) return false;
            for(int h=0;h<=48;h++)
                if(d.At(d.Sunrise+h*(window+23)/48) is <5 or >32) return false;
            nest.brood=rain>=.42f && tips>=36*hours;
            nest.cache=hours*(nest.brood?18:12);
            nest.interval=nest.brood?family:pair;
            nest.day=d;
            return true;
        }

        internal bool ClearPath()
        {
            for(int i=0;i<=6;i++)
            {
                double x=east+path.x*i/6,z=north+path.y*i/6;
                if(!TryFloor(x,z,out float y) || y+OpenOcean.Draft<Waterline(x,z)+.6f ||
                    OverlapsRock(x,z,.10f)) return false;
            }
            return true;
        }

        internal double Departure(double now)
        {
            double offset=LifeHash.Unit(key,18)*interval;
            return Math.Floor((now-offset)/interval)*interval+offset;
        }

        internal bool Active(double now)
        {
            double t=now-day.Epoch;
            double start=Departure(now)-day.Epoch;
            double morning=start-day.Sunrise;
            morning-=day.Length*Math.Floor(morning/day.Length);
            return morning<2*cache*interval && Safe(t) && Safe(start) && Safe(start+23);
        }

        bool Safe(double t) => day.Sun(t)>0 && day.At(t) is >=5 and <=32;

        internal bool Pose(double now,int seat,out FaunaContact a)
        {
            a=default;
            double start=Departure(now);
            float t=(float)(now-start);
            var way=path.normalized;
            var side=new Vector2(way.y,-way.x);
            if(((long)Math.Round(start/interval)&1)!=seat) t+=interval;
            const float walk=10,turn=1.6f;
            float back=t-walk-turn;
            float along=Clamp01(Min(t,walk-back)/walk);
            float sign=seat==0?1:-1;
            var home=side*(sign*.10f);
            var trail=path-home;
            way=trail.normalized;
            side=new Vector2(way.y,-way.x);
            float yaw=sign*PI*SmoothStep(0,1,(t-walk-.45f)/(turn-.45f));
            yaw+=sign*PI*SmoothStep(0,1,(back-walk-1)/1.5f);
            var at=home+trail*along;
            var forward=way*Cos(yaw)+side*Sin(yaw);
            double x=east+at.x,z=north+at.y;
            const float span=.06f;
            if(!TryFloor(x,z,out float y) || !TryFloor(x+span,z,out float right) || !TryFloor(x,z+span,out float front)) return false;
            bool walking=t<walk || back>=0 && back<walk;
            float speed=trail.magnitude/walk;
            a=new FaunaContact {
                Species=FaunaKinds.Thimbleback,Id=LifeHash.Of(key,(uint)seat),Herd=key,Seat=(byte)seat,
                FamilySize=brood?4:2,Dependents=(byte)(brood?2:0),Maturity=1,Vitality=1,
                Scale=FaunaModels.Build(FaunaKinds.Thimbleback).Size,East=x,North=z,
                Position=Vector3.up*y,Normal=new Vector3(y-right,span,y-front).normalized,
                Forward=new Vector3(forward.x,0,forward.y),Travel=Vector2.up,Speed=walking?speed:0,
                Act=t>=walk && back<walk+.4f?FaunaAct.Carry:walking?FaunaAct.Walk:FaunaAct.Watch,
                ActAge=t-walk,Rest=SmoothStep(0,1,(back-walk-2.5f)/.6f)*Clamp01(2*interval-t)*.32f,
                Graze=Max(Clamp01(1-Abs(t-walk)/.4f),Clamp01(1-Abs(back-walk-.4f)/.4f))
            };
            if(t<walk) a.BladeAhead=(1-along)*trail.magnitude;
            if(t<2*walk+turn)
            {
                var moving=a;
                moving.Speed=speed;
                a.Phase=(Min(t,walk)+Clamp(back,0,walk))*FaunaModels.Pace(moving)*2*PI/a.Stride;
            }
            return true;
        }
    }

    public sealed partial class FaunaField
    {
        readonly ThimbleNest[] nests=new ThimbleNest[25];
        int banks;
        double surveyAt;
        Mesh entrance;
        Material earth;

        void Gather(double x,double z)
        {
            if(World!=0 || !flora || !flora.Foraging) return;
            double now=LifeClock.Now;
            if(now>=surveyAt || now<surveyAt-3)
            {
                surveyAt=now+3;
                banks=0;
                int i=(int)Math.Floor(x/FloraField.GrassSide),j=(int)Math.Floor(z/FloraField.GrassSide);
                for(int u=i-2;u<=i+2;u++)
                for(int v=j-2;v<=j+2;v++)
                    if(flora.Bank(u,v,out nests[banks])) banks++;
            }
            for(int k=0;k<banks;k++)
            {
                ref var nest=ref nests[k];
                if(!TryFloor(nest.east,nest.north,out float y)) continue;
                var p=inverse*Relative(nest.east,nest.north,y);
                if((p-game.eyes.transform.position).sqrMagnitude>16*16 ||
                    !GeometryUtility.TestPlanesAABB(planes,new Bounds(p,Vector3.one*3))) continue;
                if(!entrance)
                {
                    entrance=ColonyField.Mound();
                    earth=new Material(Resources.Load<Shader>("Burrow")) {hideFlags=HideFlags.HideAndDontSave};
                }
                Graphics.RenderMesh(new RenderParams(earth){layer=FloraField.Scenery},entrance,0,
                    Matrix4x4.TRS(p,inverse,Vector3.one*.72f));
                if(!nest.Active(now)) continue;
                for(int seat=0;seat<2;seat++)
                {
                    if(!nest.Pose(now,seat,out var a)) continue;
                    a.Position=inverse*Relative(a.East,a.North,a.Position.y);
                    a.Normal=inverse*a.Normal;
                    a.Up=inverse*Vector3.up;
                    a.Forward=inverse*a.Forward;
                    models.Draw(in a,true);
                }
            }
        }
    }
}
