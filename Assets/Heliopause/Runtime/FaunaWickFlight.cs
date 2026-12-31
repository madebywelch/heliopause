using System;
using System.Collections.Generic;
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

        internal static int SlotOf(Knotbloom.Patch patch,int pair,int count) =>
            (pair*Slots+(int)(patch.Key%Slots))/count;

        internal static double Start(Knotbloom.Patch patch,int pair,int count) =>
            patch.Round*(double)Knotbloom.Patch.Seconds+
            SlotOf(patch,pair,count)*Slot;

        // A paid return stays in its tube until dawn, including at night
        // when no past weather or landings should be simulated.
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
            double dt,float opening,out Vector3 wind)
        {
            wind=default;
            if(dt>0 || opening<.5f || day.Sun(dt)>.32f || day.Sun(dt+Last)>=day.Sun(dt)) return false;
            wind=air.Forecast(lat,lon,(float)dt).Wind;
            float peak=Max(wind.magnitude,air.Forecast(lat,lon,(float)dt+6).Wind.magnitude);
            peak=Max(peak,air.Forecast(lat,lon,(float)dt+Last).Wind.magnitude);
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
            Vector3 home,Vector3 a,Vector3 b,Vector3 wind,bool clear,out Load load,int other=-1)
        {
            if(other<0) other=index+1;
            float t=(float)(now-start);
            uint dust=0;
            bool first=patch.Wick(index,out double atA),second=patch.Wick(other,out double atB);
            bool replay=first && atA==start+3;
            if(!replay && (t>Last || !clear || !patch.Blooming(start+3) || patch.Opening<.5f ||
                patch.Sips(index)<FoldrayFlight.SipsPerRoot || patch.Sips(other)<FoldrayFlight.SipsPerRoot)) t=-1;
            if(t>=3)
            {
                if(replay) dust=patch.Flowers[index].family;
                else if(patch.Visit(index,start+3,ref dust)) { first=true; atA=start+3; }
                else t=-1;
            }
            if(t>=8)
            {
                if(second && atB==start+8) dust=patch.Flowers[other].family;
                else if(t<=Last && patch.Visit(other,start+8,ref dust)) { second=true; atB=start+8; }
            }
            int returned=(first && now>=atA+Last-3?1:0)+(second && now>=atB+Last-8?1:0);
            load=new Load(50*returned,10*returned);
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

        internal sealed class WickNest
        {
            internal uint key;
            internal int x,z,a,b,slot;
            internal bool visible;
            internal Vector3 tube,body;
        }

        internal const int MaxWickNests=16;
        internal readonly List<WickNest> wickNests=new();
        internal float wickReport=float.PositiveInfinity;
        readonly HashSet<int> wickBusy=new();

        // Keep wild pair indices and their times intact. Unpaired neighbours
        // need not be consecutive in the flower list sorted by plant site.
        int WildSlots(int count)
        {
            wickBusy.Clear();
            int slots=0;
            for(int j=0;j<count;j++)
            {
                int i=wickPairs[j];
                wickBusy.Add(flowers.Flowers[i].site);
                wickBusy.Add(flowers.Flowers[i+1].site);
                slots|=1<<WickFlight.SlotOf(flowers,j,count);
            }
            return slots;
        }

        string WickSite(double x,double z,out WickNest nest)
        {
            nest=null;
            if(flora==null || !MeadowPair.Arrived) return "Needs Knotbloom";
            if(wickNests.Count>=MaxWickNests) return "Too many Wickwings";
            flowers??=new Knotbloom.Patch();
            const int side=FloraField.GrassSide;
            double best=2*2,now=BinarySystem.Time;
            int next=(int)Math.Ceiling(now%Knotbloom.Patch.Seconds/WickFlight.Slot);
            for(int u=(int)Math.Floor((x-2)/side);u<=(int)Math.Floor((x+2)/side);u++)
            for(int v=(int)Math.Floor((z-2)/side);v<=(int)Math.Floor((z+2)/side);v++)
            {
                flora.Flowers(u,v,now,flowers);
                var list=flowers.Flowers;
                if(list.Count<2) continue;
                int slots=WildSlots(WickFlight.Pairs(flowers,wickPairs));
                foreach(var old in wickNests)
                    if(old.x==u && old.z==v)
                    {
                        wickBusy.Add(old.a);
                        wickBusy.Add(old.b);
                        slots|=1<<old.slot;
                    }
                int slot=next%WickFlight.Slots;
                if(slots==(1<<WickFlight.Slots)-1) continue;
                while((slots&(1<<slot))!=0) slot=(slot+1)%WickFlight.Slots;
                for(int i=0;i<list.Count;i++)
                {
                    var a=list[i];
                    double dx=a.east-x,dz=a.north-z,d=dx*dx+dz*dz;
                    if(d>best || wickBusy.Contains(a.site) || flowers.Sips(i)<FoldrayFlight.SipsPerRoot) continue;
                    for(int j=0;j<list.Count;j++)
                    {
                        var b=list[j];
                        if(i==j || wickBusy.Contains(b.site) || !WickFlight.Neighbours(a,b) ||
                            flowers.Sips(j)<FoldrayFlight.SipsPerRoot) continue;
                        best=d;
                        nest=new WickNest{x=u,z=v,a=a.site,b=b.site,slot=slot};
                        break;
                    }
                }
            }
            return nest==null?"Needs two free neighbouring Knotblooms":null;
        }

        void Wickwings(bool draw)
        {
            WickEyes.Clear();
            if(Time.unscaledTime-wickReport>2 || (!GuestPlacing && float.IsFinite(wickReport)))
            {
                wickNests.Clear();
                wickReport=float.PositiveInfinity;
            }
            foreach(var nest in wickNests) nest.visible=false;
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
                if(count==0 && (wickNests.Count==0 || flowers.Flowers.Count<2)) continue;
                double lat=(x+.5)*side/Radius,lon=(z+.5)*side/Radius;
                var day=WorldClimate.DayAt(WorldClimate.Way(0,now),0,lat,lon,flowers.Flowers[0].height);
                float remaining=1;
                bool night=day.Sun()<=0;
                if(night)
                {
                    day=WorldClimate.DayAt(0,lat,lon,flowers.Flowers[0].height,now);
                    remaining=Clamp01((float)(2*day.Sunrise/day.Length));
                }
                for(int pair=0;pair<count;pair++)
                    DrawPair(wickPairs[pair],wickPairs[pair]+1,WickFlight.Start(flowers,pair,count),null);
                if(wickNests.Count==0) continue;
                int slots=WildSlots(count);
                foreach(var nest in wickNests)
                {
                    if(nest.x!=x || nest.z!=z || (slots&(1<<nest.slot))!=0 ||
                        wickBusy.Contains(nest.a) || wickBusy.Contains(nest.b)) continue;
                    int first=-1,second=-1;
                    for(int j=0;j<flowers.Flowers.Count;j++)
                    {
                        int site=flowers.Flowers[j].site;
                        if(site==nest.a) first=j;
                        if(site==nest.b) second=j;
                    }
                    if(first<0 || second<0 || !WickFlight.Neighbours(flowers.Flowers[first],flowers.Flowers[second])) continue;
                    DrawPair(first,second,WickFlight.Start(flowers,nest.slot,WickFlight.Slots),nest);
                }

                void DrawPair(int i,int other,double start,WickNest nest)
                {
                    var a=flowers.Flowers[i];
                    var b=flowers.Flowers[other];
                    var root=WickFlight.Root(a,east,north,height);
                    var home=root+a.rotation*new Vector3(.032f,Knotbloom.Soil*a.scale+.044f,0);
                    var first=WickFlight.Head(a,root);
                    var second=WickFlight.Head(b,WickFlight.Root(b,east,north,height));
                    Vector3 wind=default;
                    bool clear=!night && WickFlight.Clear(game.weather.Airflow,lat,lon,day,start-now,
                        flowers.Opening,out wind);
                    var p=WickFlight.Trip(flowers,i,now,start,home,first,second,wind,clear,out var load,other);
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
                    if(nest!=null)
                    {
                        nest.visible=true;
                        nest.body=p.at;
                        nest.tube=inverse*(home-a.rotation*Vector3.up*.025f);
                    }
                    wings.Draw(p,game.eyes);
                }
            }
            tubes.Flush();
            wings.Flush();
        }
    }
}
