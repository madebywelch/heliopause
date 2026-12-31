using System;
using UnityEngine;
using static UnityEngine.Mathf;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal struct Dewneck
    {
        internal int east,north;
        internal float ground;
        internal Vector3 normal,forward;
        internal uint id;
        double alarm,quiet;
        float length,bow;

        internal static bool Morning(int x,int z,float ground,double now) =>
            Dawnflush.Colour(x,z,ground,now)>0 &&
            WorldClimate.Celsius(World,x/Radius,z/Radius,ground,ground,now)>=5;

        // Disjoint squares of four 2 m samples. Clip the daily crop to
        // the 15 square metres a neck can reach. Dry grams per local day.
        internal static bool Fed(int samples,float cellar) =>
            cellar is >=16 and <=28 && Min(15,4*samples)*.25f>=Lerp(2.6f,3.7f,(cellar-24)/4);

        internal static Dewneck[] Grow(int x,int z,Dawnflush.Survey bed,bool spare=false)
        {
            const int row=Dawnflush.Row;
            System.Collections.Generic.List<Dewneck> holes=null;
            // Wild holes claim their four samples first. A placed garden
            // can use gaps between those squares, never the same crop.
            int step=spare?1:2,limit=spare?row-2:row-1;
            for(int j=0;j<limit;j+=step)
            for(int i=0;i<limit;i+=step)
            {
                int k=j*row+i;
                var c=bed.cover;
                int hits=(int)(c[k]+c[k+1]+c[k+row]+c[k+row+1]);
                if(hits<3) continue;
                int e=x+i*2+1,n=z+j*2+1;
                if(!TryLand(e,n,out float deck,out var up)) continue;
                float y=deck+LandingGear.Feet[0].y;
                var h=Habitat.Sample(e,n,y,up);
                if(!Fed(hits,h.Zone.Celsius) || !Dawnflush.Firm(h.Sand,h.Rock,h.Moisture) ||
                   h.Up<.95f || h.Clearance<=0 || GroundLedger.Disturbed(e,n)) continue;
                uint seed=SiteSeed(World,e,n);
                int pick=Min(hits-1,(int)(hits*Hash(seed+4)));
                int target=k;
                for(int a=0;a<4;a++)
                {
                    target=k+(a&1)+(a>>1)*row;
                    if(c[target]>0 && pick--==0) break;
                }
                if(spare) c[k]=c[k+1]=c[k+row]=c[k+row+1]=0;
                (holes??=new()).Add(new Dewneck {
                    east=e,north=n,ground=y,normal=up,id=seed,
                    forward=bed.points[target]-new Vector3(e-x,y,n-z)
                });
            }
            return holes?.ToArray();
        }

        // An outward lick and return in nine minutes. The remainder of
        // the cycle is spent watching, with a short folded look at the end.
        void Feed(double now,out float reach,out float graze)
        {
            float t=(float)((now+1620*Hash(id))%1620);
            float stroke=Min(t,540-t);
            graze=SmoothStep(0,1,stroke/4);
            reach=DewneckMotion.Lick(stroke-4);
            if(t>1500) reach=Lerp(.9f,.19f,SmoothStep(0,1,Min(t-1500,1620-t)/6));
        }

        internal void Step(double time,float distance)
        {
            if(distance>=12) return;
            double start=time+distance/2;
            if(start>=quiet)
            {
                Pose(start,out length,out bow,out _);
                alarm=start;
            }
            else alarm=Math.Min(alarm,start);
            quiet=Math.Max(quiet,time+180+40*Hash(id+1));
        }

        internal void Pose(double now,out float reach,out float graze,out float shut)
        {
            shut=0;
            Feed(now,out reach,out graze);
            if(quiet==0 || now<alarm) return;
            if(now<quiet)
            {
                float elapsed=(float)(now-alarm);
                reach=DewneckMotion.Sink(length,elapsed,.8f+.6f*Hash(id+2));
                graze=bow;
                shut=Clamp01(elapsed/.15f);
                return;
            }
            float duration=20+20*Hash(id+3),age=(float)(now-quiet);
            float resume=SmoothStep(0,1,(age-duration)/6);
            reach=Lerp(DewneckMotion.Rise(age,duration),reach,resume);
            graze*=resume;
        }
    }

    public sealed partial class FaunaField
    {
        void Gardens()
        {
            if(!flora) return;
            double now=BinarySystem.Time,x=game.Latitude*Radius,z=game.SurfaceAngle*Radius;
            var turn=Quaternion.Inverse(game.Rotation);
            var eye=game.eyes.transform.position;
            bool shown=false;
            foreach(var rim in flora.rims)
            {
                if(rim==null) continue;
                var extra=rim.spare!=null && FeedingKey(rim.x,rim.z)!=0?rim.spare:null;
                if(rim.garden==null && extra==null) continue;
                while(Tremor.Next(ref rim.felt,out var beat))
                {
                    if(beat.Time>now || now-beat.Time>270) continue;
                    for(int group=0;group<2;group++)
                    foreach(ref var neck in (group==0?rim.garden:extra).AsSpan())
                        neck.Step(beat.Time,Sqrt(DistanceSq(beat.East-neck.east,ImpactField.Wrap(World,beat.North-neck.north))));
                }
                if(!Dewneck.Morning(rim.x+8,rim.z+8,rim.ground,now)) continue;
                for(int group=0;group<2;group++)
                foreach(ref var neck in (group==0?rim.garden:extra).AsSpan())
                {
                    var at=turn*new Vector3((float)(neck.east-x),neck.ground-game.Local.Position.y,
                        (float)ImpactField.Wrap(World,neck.north-z));
                    float range=(at-eye).sqrMagnitude;
                    if(range>16*16) continue;
                    neck.Pose(now,out float reach,out float graze,out float shut);
                    if(reach<=0) continue;
                    var pose=new FaunaContact {
                        Species=FaunaKinds.Dewneck,Id=neck.id,Scale=1,Maturity=1,Vitality=1,
                        Position=at,Normal=turn*neck.normal,Forward=turn*neck.forward,Up=turn*Vector3.up,
                        Phase=reach,Graze=graze,Alarm=shut,ActAge=(float)(now%7.5)+7.5f*Hash(neck.id)
                    };
                    if(!shown) models.Look(game.eyes);
                    shown=true;
                    models.Draw(in pose,range<12*12);
                }
            }
            if(shown) models.Flush();
        }
    }
}
