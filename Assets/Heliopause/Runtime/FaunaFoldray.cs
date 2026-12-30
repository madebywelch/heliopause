using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;
using static Heliopause.FoldrayFlight;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal readonly struct RayRoute
        {
            internal readonly uint key;
            internal readonly int x,z,site;
            internal readonly double dx,dz,d;
            internal readonly float head;
            internal RayRoute(uint key,double dx,double dz,double d,float head,int x,int z,int site)
            {
                (this.key,this.dx,this.dz,this.d,this.head)=(key,dx,dz,d,head);
                (this.x,this.z,this.site)=(x,z,site);
            }
        }

        // Reserve both ends of each potential Wickwing pair and a fifth of all roots for seed.
        internal static int Spare(int roots,int reserved) => Math.Max(0,roots-reserved-(roots+4)/5);

        internal sealed class RaySurvey
        {
            internal readonly List<RayRoute> routes=new();
            internal int disc,clear,wick;
            internal bool Funded => routes.Count>=40 && Spare(clear,wick)>=40;
        }

        // Several hundred paths sampled every 25 cm. Spread the work over
        // frames and only replace the previous survey once this one is complete.
        internal IEnumerator<int> SurveyRays(double e,double n,double now,RaySurvey result)
        {
            float h=IntactHeight(e,n);
            var seen=new HashSet<(int,int,int)>();
            var host=new Knotbloom.Patch();
            var trees=new List<(double e,double n)>();
            foreach(var stand in layers[0].patches)
                for(int k=0;k<stand.count;k++)
                {
                    var r=stand.plants[k].root;
                    double x=stand.x*64d+r.x,z=stand.z*64d+r.z;
                    if(!Fallen(stand,layers[0],stand.plants[k].site) && Math.Abs(x-e)<22 && Math.Abs(z-n)<22) trees.Add((x,z));
                }
            bool Route(double dx,double dz,double distance)
            {
                int steps=(int)Math.Ceiling(distance*4);
                for(int j=0;j<=steps;j++)
                {
                    double x=e+dx*j/steps,z=n+dz*j/steps;
                    if(OverlapsRock(x,z,.2f) || IntactHeight(x,z)<=0) return false;
                    foreach(var tree in trees)
                        if((tree.e-x)*(tree.e-x)+(tree.n-z)*(tree.n-z)<1) return false;
                }
                return true;
            }
            // Generous footprint: credit the entire paving clearance of each
            // standing tuft as dense grass, including the gaps between tillers.
            bool Covered(double x,double z)
            {
                for(int i=(int)Math.Floor((x-2)/GrassSide);i<=Math.Floor((x+2)/GrassSide);i++)
                for(int j=(int)Math.Floor((z-2)/GrassSide);j<=Math.Floor((z+2)/GrassSide);j++)
                {
                    var patch=layers[3].At(i,j);
                    if(patch.x!=i || patch.z!=j) continue;
                    for(int k=0;k<patch.count;k++)
                    {
                        ref readonly var plant=ref patch.plants[k];
                        if(plant.bloom || plant.buried || plant.harm.Dead || plant.scale<=0) continue;
                        double dx=i*GrassSide+plant.root.x-x,dz=j*GrassSide+plant.root.z-z;
                        double reach=.65*plant.scale;
                        if(dx*dx+dz*dz<=reach*reach) return true;
                    }
                }
                return false;
            }
            var routes=result.routes;
            var pairs=new int[WickFlight.Slots];
            foreach(var p in layers[3].patches)
            {
                if(p.count==0 || Math.Abs((p.x+.5)*GrassSide-e)>20+GrassSide*.5 || Math.Abs((p.z+.5)*GrassSide-n)>20+GrassSide*.5) continue;
                Flowers(p.x,p.z,now,host);
                int count=WickFlight.Pairs(host,pairs);
                var claimed=new HashSet<int>();
                for(int i=0;i<count;i++)
                {
                    claimed.Add(host.Flowers[pairs[i]].site);
                    claimed.Add(host.Flowers[pairs[i]+1].site);
                }
                foreach(var f in host.Flowers)
                {
                    double dx=f.east-e,dz=f.north-n,d=Math.Sqrt(dx*dx+dz*dz);
                    if(d>20 || !seen.Add((p.x,p.z,f.site))) continue;
                    if(++result.disc%4==0) yield return result.disc;
                    if(d<.5 || Math.Sqrt(d*d+(f.height-h)*(f.height-h))>20 || !Route(dx,dz,d)) continue;
                    result.clear++;
                    if(claimed.Contains(f.site)) { result.wick++; continue; }
                    routes.Add(new(host.Key,dx,dz,d,WickFlight.Head(f,Vector3.zero).y-Knotbloom.Soil*f.scale,p.x,p.z,f.site));
                }
            }
            for(int i=routes.Count-1;i>=0;i--)
            {
                if(i%4==0) yield return i;
                var r=routes[i];
                int steps=(int)Math.Ceiling(r.d*4);
                for(int j=0;j<=steps;j++)
                    if(!Covered(e+r.dx*j/steps,n+r.dz*j/steps)) { routes.RemoveAt(i); break; }
            }
        }
    }

    // One established family on the only bank that covered two days of paid
    // flights. Terrain 2 at the same coordinates fell short on both days.
    internal sealed class FoldrayFamily
    {
        internal const double East=7960.6219379901886,North=-76664.856123924255;
        internal static bool Here => World==0 && ReliefMap.Revision==1 && Seed(0)==DefaultSeed(0);
        const double Slot=360;
        internal const int Reserve=9; // 297.2 ks to the next reliable return, 22 mW.
        internal int pearls,youngMg,flier,upkeep=200;
        internal double sugar,opened,wait,age,distance,dx,dz;
        internal float head;
        internal int x,z,site;
        internal bool paid;
        readonly uint[] dust=new uint[4];
        internal bool Paused => pearls<Reserve;
        internal bool Flying => distance>0 && age<2*distance;

        // Gross J of sugar and usable J remaining in the last opened pearl.
        // Only attended time reaches this method. No catch-up on stream or load.
        internal void Work(double seconds,bool day,double flight)
        {
            double need=seconds*(day?.034:.022)+flight*(.032583-.005);
            double used=Math.Min(sugar,need/.8);
            sugar-=used;
            need-=used*.8;
            while(need>opened+1e-9 && pearls>0) { pearls--; opened+=740; }
            opened=Math.Max(0,opened-need);
        }

        internal void Return()
        {
            if(!paid) return;
            paid=false;
            // There is room for ten solid pearls and one batch being made.
            sugar+=16*SugarMg;
            if(sugar>=1600 && pearls<FoldrayNest.Hollows) { sugar-=1600; pearls++; }
            sugar=Math.Min(1600,sugar);
            // Repair, skins and waste have first call on each day's pollen.
            if(upkeep>0) upkeep-=PollenMg;
            else if(!Paused) youngMg=Math.Min(800,youngMg+PollenMg);
        }

        internal static bool Safe(double east,double north,in FloraField.RayRoute r,double launch)
        {
            int steps=(int)Math.Ceiling(r.d*4);
            for(int j=0;j<=2*steps;j++)
            {
                double u=1-Math.Abs(j-steps)/(double)steps;
                var at=Point((east+u*r.dx)/Radius,(north+u*r.dz)/Radius);
                var gust=Squall.Sample(at,(float)(launch+j*r.d/steps),out _).Wind;
                if(!(Squall.NearGroundWind(gust,j==steps?r.head:.075f,true).magnitude<=2)) return false;
            }
            return true;
        }

        internal static bool Window(in WorldClimate.Day day,double now)
        {
            for(int i=0;i<=Slot;i+=10)
            {
                float sun=day.Sun(i);
                if(sun<=0 || sun<=.32f && day.Sun(i+1)<sun || day.At(i) is <10 or >28) return false;
                var gust=Squall.Sample(Point(East/Radius,North/Radius),(float)(now+i),out _).Wind;
                if(!(Squall.NearGroundWind(gust,.075f,true).magnitude<=2)) return false;
            }
            return true;
        }

        internal bool Launch(FloraField field,List<FloraField.RayRoute> routes,Knotbloom.Patch patch,double now)
        {
            foreach(var r in routes)
            {
                if(LifeClock.Season(r.key,now,out _) is not (LifeSeason.Birth or LifeSeason.Plenty) ||
                    LifeClock.Season(r.key,now+Slot,out _) is not (LifeSeason.Birth or LifeSeason.Plenty)) continue;
                field.Flowers(r.x,r.z,now,patch);
                int i=Index(patch,r.site);
                if(patch.Sips(i)==0 || patch.Opening<.5f || !Safe(East,North,r,now)) continue;
                (x,z,site,dx,dz,distance,head)=(r.x,r.z,r.site,r.dx,r.dz,r.d,r.head);
                age=0;
                wait=Slot/4;
                flier=(flier+1)%4;
                return true;
            }
            return false;
        }

        static int Index(Knotbloom.Patch patch,int site)
        {
            int i=0;
            while(i<patch.Flowers.Count && patch.Flowers[i].site!=site) i++;
            return i;
        }

        internal void Advance(FloraField field,Knotbloom.Patch patch,double now,double dt,bool day)
        {
            wait=Math.Max(0,wait-dt);
            double before=age;
            age=Math.Min(90,age+dt);
            Work(dt,day,Math.Max(0,Math.Min(2*distance,age)-before));
            if(before<distance && age>=distance)
            {
                field.Flowers(x,z,now,patch);
                paid=patch.Sip(Index(patch,site),now,ref dust[flier]);
            }
            if(before<2*distance && age>=2*distance) Return();
        }

        internal void Draw(Vector3 lip,Quaternion turn,FoldrayNest stone,FaunaModels models,FoldrayAudio rays,Camera eyes,float seconds)
        {
            var home=Matrix4x4.TRS(lip-turn*FoldrayNest.Lip,turn,Vector3.one);
            stone.Draw(home,pearls);
            float size=FaunaModels.Build(FaunaKinds.Foldray).Size;
            var up=turn*Vector3.up;
            for(int i=0;i<6;i++)
            {
                var (bed,q)=FoldrayNest.Bed(i);
                var a=new FaunaContact { Species=FaunaKinds.Foldray,Id=(uint)(8210+i),Scale=size,FullScale=size,
                    Position=home.MultiplyPoint3x4(bed),Forward=turn*q*Vector3.forward,Normal=turn*q*Vector3.up,
                    Up=up,Travel=Vector2.up,Maturity=1,Vitality=1,Rest=1 };
                if(i==flier && distance>0 && age<2*distance+3)
                {
                    bool back=age>=distance;
                    float left=(float)Math.Max(0,back?2*distance-age:age);
                    var way=turn*new Vector3((float)dx,0,(float)dz).normalized;
                    a.Rest=0;
                    a.Throat=paid?1:0;
                    FoldrayFlight.Home(ref a,lip,way,up,left,0);
                    if(!back) a.Forward=-a.Forward;
                    float u=Mathf.Clamp01(Distance(left)/Distance((float)distance));
                    float rise=IntactHeight(East+dx*u,North+dz*u)-IntactHeight(East,North);
                    var aim=lip+way*(float)(u*distance)+up*(rise+Mathf.Lerp(.075f,head,Mathf.InverseLerp(.9f,1,u))-FoldrayNest.Lip.y);
                    a.Position=Vector3.Lerp(a.Position,aim,Mathf.Clamp01(left/.4f));
                    if(!Flying)
                    {
                        float settle=Mathf.SmoothStep(0,1,(float)(age-2*distance-1)*.5f);
                        a.Position=Vector3.Lerp(lip,home.MultiplyPoint3x4(bed),settle);
                        a.Rest=settle;
                    }
                }
                if(!FoldrayMotion.Seen(a.Position,eyes)) continue;
                models.Draw(in a,true,seconds);
                rays.Hear(in a,seconds);
            }
        }

        internal void Write(BinaryWriter w)
        {
            w.Write(upkeep); w.Write(pearls); w.Write(youngMg); w.Write(flier);
            w.Write(sugar); w.Write(opened); w.Write(wait); w.Write(age);
            w.Write(distance); w.Write(dx); w.Write(dz); w.Write(head);
            w.Write(x); w.Write(z); w.Write(site); w.Write(paid);
            foreach(uint pollen in dust) w.Write(pollen);
        }

        internal static FoldrayFamily Read(BinaryReader b)
        {
            var f=new FoldrayFamily {
                upkeep=b.ReadInt32(),pearls=b.ReadInt32(),youngMg=b.ReadInt32(),flier=b.ReadInt32(),
                sugar=b.ReadDouble(),opened=b.ReadDouble(),wait=b.ReadDouble(),age=b.ReadDouble(),
                distance=b.ReadDouble(),dx=b.ReadDouble(),dz=b.ReadDouble(),head=b.ReadSingle(),
                x=b.ReadInt32(),z=b.ReadInt32(),site=b.ReadInt32(),paid=b.ReadBoolean()
            };
            for(int i=0;i<4;i++) f.dust[i]=b.ReadUInt32();
            return f.upkeep is >=0 and <=200 && f.pearls is >=0 and <=FoldrayNest.Hollows && f.youngMg is >=0 and <=800 && f.flier is >=0 and <4 &&
                f.sugar is >=0 and <=1e10 && f.opened is >=0 and <=740 && f.wait is >=0 and <=90 && f.age is >=0 and <=90 &&
                f.distance is >=0 and <=20 && Math.Abs(f.dx*f.dx+f.dz*f.dz-f.distance*f.distance)<1e-5 &&
                f.head is >=-1 and <=2 && (!f.paid || f.Flying && f.age>=f.distance) ? f:null;
        }
    }

    // The same snapshot resumes a solo flight and introduces a guest mid-trip.
    internal sealed class CrewFoldray : CrewReplica
    {
        internal CrewFoldray(CrewSession crew,Expedition game):base(crew,game) {}
        internal override void Joined(int peer) => Share(peer);
        internal void Share(int target=-1)
        {
            if(!crew.IsHost || LifeLedger.Foldrays==null) return;
            using var bytes=new MemoryStream();
            using var writer=new BinaryWriter(bytes);
            LifeLedger.Foldrays.Write(writer);
            Send(bytes.ToArray(),target);
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            if(crew.IsHost) return Verdict.Malformed;
            var family=FoldrayFamily.Read(reader);
            if(family==null || reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
            LifeLedger.Foldrays=family;
            return Verdict.Applied;
        }
    }

    public sealed partial class FaunaField
    {
        List<FloraField.RayRoute> rayRoutes;
        FloraField.RaySurvey pendingRays;
        IEnumerator<int> raySearch;
        readonly Knotbloom.Patch rayPatch=new();
        FoldrayNest stone;
        FoldrayAudio rays;
        GameObject raySounds;
        double surveyRays,tryRay;
        bool rayDay;

        void LeaveRays()
        {
            rayRoutes=null;
            raySearch?.Dispose();
            raySearch=null;
            pendingRays=null;
            surveyRays=tryRay=0;
            stone?.Dispose();
            stone=null;
            if(raySounds!=null) UnityEngine.Object.Destroy(raySounds);
            rays=null;
            raySounds=null;
        }

        void Foldrays(float dt,bool draw)
        {
            const double e=FoldrayFamily.East,n=FoldrayFamily.North;
            if(!FoldrayFamily.Here || !MeadowPair.Arrived || flora==null || DistanceSq(eyeX-e,eyeZ-n)>32*32)
            {
                if(stone!=null || rayRoutes!=null || raySearch!=null) LeaveRays();
                return;
            }
            double now=BinarySystem.Time;
            float h=IntactHeight(e,n);
            var family=LifeLedger.Foldrays;
            if(game.Crew?.Active==true && !game.Crew.IsHost)
            {
                if(family==null) return;
                family.age=Math.Min(90,family.age+dt);
            }
            else if(dt>0)
            {
                if(now>=surveyRays)
                {
                    if(raySearch==null)
                    {
                        pendingRays=new FloraField.RaySurvey();
                        raySearch=flora.SurveyRays(e,n,now,pendingRays);
                    }
                    if(!raySearch.MoveNext())
                    {
                        raySearch.Dispose();
                        raySearch=null;
                        rayRoutes=pendingRays.routes;
                        if(!pendingRays.Funded) rayRoutes.Clear();
                        pendingRays=null;
                        surveyRays=now+(rayRoutes.Count==0?30:300);
                    }
                }
                if(family==null && rayRoutes is not {Count:>0}) return;
                bool changed=family==null;
                family=LifeLedger.Foldrays??=new FoldrayFamily();
                int old=family.pearls;
                bool loaded=family.paid;
                if(now>=tryRay)
                {
                    var day=WorldClimate.DayAt(WorldClimate.Way(0,now),0,e/Radius,n/Radius,h);
                    rayDay=day.Sun()>0;
                    tryRay=now+1;
                    if(!rayDay) family.upkeep=200;
                    if(family.wait<=0 && rayDay && rayRoutes is {Count:>0} && FoldrayFamily.Window(day,now))
                        changed|=family.Launch(flora,rayRoutes,rayPatch,now);
                }
                family.Advance(flora,rayPatch,now,dt,rayDay);
                if(old<family.pearls) rays?.Drop(inverse*Relative(e,n,h+FoldrayNest.Lip.y)+inverse*(FoldrayNest.Hollow(family.pearls-1)-FoldrayNest.Lip));
                if(changed || loaded!=family.paid || old!=family.pearls)
                    game.Crew?.Get<CrewFoldray>()?.Share();
            }
            if(!draw || family==null) return;
            if(stone==null)
            {
                stone=new FoldrayNest(game.weather.Rock);
                raySounds=new GameObject("Foldray bank");
                rays=new FoldrayAudio(raySounds.transform);
            }
            var lip=inverse*Relative(e,n,h+FoldrayNest.Lip.y);
            family.Draw(lip,inverse,stone,models,rays,game.eyes,(float)(now%4096));
            rays.Tick(game,dt);
        }
    }
}
