using System;
using UnityEngine;
using static UnityEngine.Mathf;
using static Heliopause.OceanWorld;
using Pose=Heliopause.WickwingModels.Pose;

namespace Heliopause
{
    // One tube beside each pair of neighbouring crowns. Separate slots keep
    // landings ordered even when a guest first sees the bed mid-flight.
    internal static class WickFlight
    {
        internal const int Slot=15, Last=12, Slots=Knotbloom.Patch.Seconds/Slot;
        internal const float Sight=.85f, HalfAngle=75;
        static readonly Vector3[] centres=new Vector3[Knotbloom.Forms];

        static WickFlight()
        {
            for(int i=0;i<centres.Length;i++) centres[i]=Knotbloom.Heads(i)[0].centre;
        }

        internal static double Start(Knotbloom.Patch patch,int pair,int count) =>
            patch.Round*(double)Knotbloom.Patch.Seconds+
            (pair*Slots+(int)(patch.Key%Slots))/count*Slot;

        // At night reconstruct the last full round before sunset. A new
        // flower budget must not empty the tube while its owner sleeps.
        internal static double ReserveRound(double sunset) =>
            Math.Floor(sunset/Knotbloom.Patch.Seconds)*Knotbloom.Patch.Seconds-1;

        // The angular speed changes through the long night. Sample it again
        // at sunset so the chosen five-minute round stays put until dawn.
        internal static double NightRound(WorldClimate.Day night,double lat,double lon)
        {
            double sunset=night.Epoch+night.Sunset-night.Length;
            for(int i=0;i<2;i++)
            {
                var edge=WorldClimate.DayAt(0,lat,lon,0,sunset);
                sunset+=edge.Sunset>edge.Length*.5?edge.Sunset-edge.Length:edge.Sunset;
            }
            return ReserveRound(sunset);
        }

        // Only the final return provisions the night. Keep one crown for the
        // adult before sealing a single egg with the other crown's wet loaf.
        internal readonly struct Load
        {
            internal readonly int nectar,pollen;
            internal Load(int nectar,int pollen) => (this.nectar,this.pollen)=(nectar,pollen);

            internal Pose Tube(Vector3 at,Quaternion turn,bool night,float remaining)
            {
                bool brood=night && nectar>=100 && pollen>=20;
                float store=Clamp01((nectar-(brood?50:0))/50f);
                return new Pose { at=at,turn=turn,scale=1,grip=remaining*store,fold=brood?1:0 };
            }
        }

        internal static bool Calm(float sun,float later,float cold,float wind) =>
            sun<=.32f && later>0 && later<sun && cold>=7 && wind<=6;

        internal static bool Clear(Squall air,double lat,double lon,in WorldClimate.Day day,
            double ahead,double dt,float opening,out Vector3 wind)
        {
            wind=default;
            if(dt>0 || opening<.5f || day.Sun(dt)>.32f || day.Sun(dt+Last)>=day.Sun(dt)) return false;
            wind=air.Forecast(lat,lon,(float)ahead).Wind;
            float peak=Max(wind.magnitude,air.Forecast(lat,lon,(float)ahead+6).Wind.magnitude);
            peak=Max(peak,air.Forecast(lat,lon,(float)ahead+Last).Wind.magnitude);
            return Calm(day.Sun(dt),day.Sun(dt+Last),Min(day.At(dt),day.At(dt+Last)),peak);
        }

        internal static bool Neighbours(Knotbloom.Flower a,Knotbloom.Flower b)
        {
            double x=a.east-b.east,z=a.north-b.north;
            return x*x+z*z<1.6*1.6 && Abs(a.height-b.height)<.4f;
        }

        internal static int Pairs(Knotbloom.Patch patch,int[] indices)
        {
            int count=0;
            var list=patch.Flowers;
            for(int i=0;i+1<list.Count && count<Slots;i++)
                if(Neighbours(list[i],list[i+1])) indices[count++]=i++;
            return count;
        }

        internal static Vector3 Root(Knotbloom.Flower f,double e,double n,float h) =>
            new((float)(f.east-e),f.height-h,(float)(f.north-n));

        internal static Vector3 Head(Knotbloom.Flower f,Vector3 root) =>
            root+f.rotation*centres[f.form]*f.scale;

        internal static Vector3 Dodge(Pose pose,Vector3 feet)
        {
            var to=feet-pose.at;
            to.y=Clamp(0,to.y,1.7f+to.y);
            float d=to.magnitude;
            if(d>=Sight || d<.001f) return default;
            float facing=Vector3.Dot(pose.turn*Vector3.forward,to/d);
            return -to/d*(.25f*SmoothStep(0,1,1-d/Sight)*InverseLerp(Cos(HalfAngle*Deg2Rad),.65f,facing));
        }

        internal static Pose Fly(Vector3 home,Vector3 first,Vector3 second,Vector3 wind,
            double now,float t,uint pollen,float seed)
        {
            var up=Vector3.up;
            var route=Vector3.ProjectOnPlane(second-first,up).normalized;
            var nose=(route*.85f-up*.52f).normalized;
            var drink=Quaternion.LookRotation(nose,up);
            var offset=drink*up*.004f-nose*.0225f;
            first+=offset;
            second+=offset;
            var rest=Quaternion.LookRotation(up+route*.15f,-route);
            var pose=new Pose { scale=1,seed=seed,at=home,turn=rest,grip=1,lift=.75f,
                beat=2*PI*(float)((now%1)*WickwingModels.Beats+seed),pollen=pollen==0?0:1 };
            if(t<0 || t>=Last) { pose.fold=1; return pose; }
            pose.fold=1-SmoothStep(0,1,Min(t,Last-t)/.45f);
            if(t<.5f || t>11.5f) return pose;
            if(t>=2 && t<=5 || t>=7 && t<=10)
            {
                float held=t<6?t-2:t-7;
                pose.at=t<6?first:second;
                pose.turn=drink;
                pose.tongue=SmoothStep(0,1,Min(held,3-held)/.32f);
                return pose;
            }

            bool outwards=t<2,back=t>10;
            var from=outwards?home:back?second:first;
            var to=outwards?first:back?home:second;
            float u=outwards?(t-.5f)/1.5f:back?(t-10)/1.5f:(t-5)/2;
            float s=SmoothStep(0,1,u),arc=4*s*(1-s);
            var bow=up*.12f+wind*.009f+Vector3.Cross(up,route)*(.04f*Sin(PI*2*u));
            pose.at=Vector3.Lerp(from,to,s)+bow*arc;
            var heading=to-from+bow*(4-8*s)-wind*.012f;
            var turn=Quaternion.LookRotation(heading,up);
            pose.turn=Quaternion.Slerp(Quaternion.Slerp(outwards?rest:drink,turn,SmoothStep(0,1,u*4)),
                back?rest:drink,SmoothStep(0,1,(u-.72f)/.28f));
            pose.stroke=SmoothStep(0,1,Min(u,1-u)*12);
            pose.grip=1-SmoothStep(0,1,Min(u,1-u)*5);
            return pose;
        }

        internal static Pose Trip(Knotbloom.Patch patch,int index,double now,double start,
            Vector3 home,Vector3 a,Vector3 b,Vector3 wind,bool clear,out Load load)
        {
            float t=(float)(now-start);
            uint dust=0;
            load=default;
            int nectar=patch.NectarMg,pollen=patch.PollenMg;
            if(!clear || patch.Opening<.5f || patch.NectarMg<100 || patch.PollenMg<20 ||
                t>=3 && !patch.Visit(index,start+3,ref dust)) t=-1;
            if(t>=8 && patch.Visit(index+1,start+8,ref dust) && t>=Last)
                load=new Load(nectar-patch.NectarMg,pollen-patch.PollenMg);
            if(t>=Last) dust=0;
            return Fly(home,a,b,wind,now,t,dust,Hash(patch.Key+(uint)index));
        }
    }

    public sealed partial class FaunaField
    {
        WickwingModels wings,tubes;
        Knotbloom.Patch flowers;
        readonly int[] wickPairs=new int[WickFlight.Slots];
        internal readonly System.Collections.Generic.List<Pose> WickEyes=new();

        void Wickwings(bool draw)
        {
            WickEyes.Clear();
            if(!draw || world!=0 || !MeadowPair.Arrived || flora==null) return;
            wings??=new WickwingModels();
            tubes??=new WickwingModels(true);
            flowers??=new Knotbloom.Patch();
            double now=BinarySystem.Time;
            const int side=FloraField.GrassSide;
            int cx=(int)Math.Floor(eyeX/side),cz=(int)Math.Floor(eyeZ/side);
            for(int x=cx-1;x<=cx+1;x++)
            for(int z=cz-1;z<=cz+1;z++)
            {
                flora.Flowers(x,z,now,flowers);
                int count=WickFlight.Pairs(flowers,wickPairs);
                if(count==0) continue;
                double lat=(x+.5)*side/Radius,lon=(z+.5)*side/Radius;
                var day=WorldClimate.DayAt(WorldClimate.Way(0,now),0,lat,lon,flowers.Flowers[0].height);
                double replay=now;
                float remaining=1;
                bool night=day.Sun()<=0;
                if(night)
                {
                    day=WorldClimate.DayAt(0,lat,lon,flowers.Flowers[0].height,now);
                    replay=WickFlight.NightRound(day,lat,lon);
                    remaining=Clamp01((float)(2*day.Sunrise/day.Length));
                    flora.Flowers(x,z,replay,flowers);
                    count=WickFlight.Pairs(flowers,wickPairs);
                    if(count==0) continue;
                    day=WorldClimate.DayAt(WorldClimate.Way(0,replay),0,lat,lon,flowers.Flowers[0].height);
                }
                for(int pair=0;pair<count;pair++)
                {
                    int i=wickPairs[pair];
                    var a=flowers.Flowers[i];
                    var b=flowers.Flowers[i+1];
                    double start=WickFlight.Start(flowers,pair,count);
                    var root=WickFlight.Root(a,east,north,height);
                    var home=root+a.rotation*new Vector3(.032f,Knotbloom.Soil*a.scale+.044f,0);
                    var first=WickFlight.Head(a,root);
                    var second=WickFlight.Head(b,WickFlight.Root(b,east,north,height));
                    bool clear=WickFlight.Clear(game.weather.Airflow,lat,lon,day,start-now,start-replay,
                        flowers.Opening,out var wind);
                    var p=WickFlight.Trip(flowers,i,replay,start,home,first,second,wind,clear,out var load);
                    tubes.Draw(load.Tube(inverse*home,inverse*a.rotation,night,remaining),game.eyes);
                    if(p.stroke>0)
                    {
                        var away=walking?WickFlight.Dodge(p,pilot):Vector3.zero;
                        for(int j=0;j<visitors;j++)
                            if(observers[j].walking) away+=WickFlight.Dodge(p,observers[j].feet);
                        p.at+=Vector3.ClampMagnitude(away,.25f)*p.stroke;
                    }
                    p.at=inverse*p.at;
                    p.turn=inverse*p.turn;
                    if(p.stroke>0) WickEyes.Add(p);
                    wings.Draw(p,game.eyes);
                }
            }
            tubes.Flush();
            wings.Flush();
        }
    }
}
