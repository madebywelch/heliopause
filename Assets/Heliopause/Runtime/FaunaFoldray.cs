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
            internal int Rations => Math.Min(routes.Count,Spare(clear,wick))/40;
            internal bool Funded => Rations>0;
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

    // Each terrain revision has its own lip with two days of funded flights.
    internal sealed class FoldrayFamily
    {
        internal static readonly (int id,double east,double north) Bank821=(821,7960.6219379901886,-76664.856123924255);
        internal static (int id,double east,double north) Bank => ReliefMap.Revision==2
            ? (72,6950.9311468338283,-76674.8454062497)
            : Bank821;
        internal static double East => Bank.east;
        internal static double North => Bank.north;
        internal static bool Here => World==0 && ReliefMap.Revision is 1 or 2 && Seed(0)==DefaultSeed(0);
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

        // One wild departure per bank. The first five grow here, the sixth
        // must leave a different breeding pair. Never reuse a departed id.
        int lineage;
        int helpers,rounds,today,stores,mate;
        bool departed;
        internal FoldrayFamily(int lineage=821) => this.lineage=lineage;

        internal readonly struct Departure
        {
            internal readonly int home,mate,pearls;
            internal Departure(int home,int mate,int pearls) =>
                (this.home,this.mate,this.pearls)=(home,mate,pearls);
            internal uint Occupant(int index) => index switch {
                >=0 and <5 => 0x80000000u+(uint)(home*10+index),
                5 => 0x80000000u+(uint)(mate*10),
                _ => throw new ArgumentOutOfRangeException(nameof(index))
            };
        }

        // Both banks must have a current two-ration survey. The caller
        // verifies the route between them before moving the donor's only young.
        internal bool JoinMate(FoldrayFamily donor,FloraField.RaySurvey local,FloraField.RaySurvey other)
        {
            if(local is not {Rations:>=2} || other is not {Rations:>=2} || local==other ||
                helpers!=5 || mate!=0 || Flying || Paused || stores<Reserve ||
                donor==null || donor.lineage==lineage || donor.helpers!=1 ||
                donor.youngMg!=0 || donor.Flying || donor.Paused) return false;
            donor.helpers=0;
            donor.departed=true;
            mate=donor.lineage;
            return true;
        }

        // A paid arrival can feed the cradle once. Take the sugar from the
        // loose batch only, never break a pearl or count it twice.
        internal byte Visits { get; private set; }
        internal bool Gathering => mate!=0 && !Paused && stores>=Reserve;
        internal Departure HandCase { get; private set; }
        internal bool Cased => HandCase.home!=0;
        internal double ReserveWh { get; private set; }
        internal const double CapacityWh=80,HoldW=10;
        bool waking;

        internal bool Feed()
        {
            if(!Gathering || Visits>=2 || sugar<16*SugarMg) return false;
            sugar-=16*SugarMg;
            Visits++;
            return true;
        }

        internal bool Seal()
        {
            if(!Gathering || Visits!=2 || Flying) return false;
            HandCase=new Departure(lineage,mate,stores);
            ReserveWh=CapacityWh;
            departed=true;
            Visits=0;
            helpers=mate=stores=0;
            return true;
        }

        internal void Power(double deltaWh) => ReserveWh=Math.Clamp(ReserveWh+deltaWh,0,CapacityWh);

        internal bool Wake(Departure expected,Func<Departure,bool> install)
        {
            if(waking || !Cased || ReserveWh<=0 || expected.home!=HandCase.home ||
                expected.mate!=HandCase.mate || expected.pearls!=HandCase.pearls) return false;
            waking=true;
            try
            {
                if(!install(HandCase)) return false;
                HandCase=default;
                ReserveWh=0;
                return true;
            }
            finally { waking=false; }
        }

        int Extra => helpers+(mate==0?0:1);
        internal void Night()
        {
            upkeep=200+Extra*34;
            today=0;
        }

        void Grow()
        {
            // A full second cup covers all six even before the first
            // helper grows up. Old pollen carries over, never old round credit.
            if(helpers==5 || stores<Reserve || today>=200) return;
            if(today==0) rounds=Math.Min(4,rounds+1);
            today+=PollenMg;
            youngMg=Math.Min(800,youngMg+PollenMg);
            if(youngMg<800 || rounds<4) return;
            helpers++;
            youngMg=rounds=0;
            today=200; // next clutch waits for another dawn
        }

        internal const double PearlJoules=740, RestWatts=.022;
        double Cost(double seconds,bool day,double flight) =>
            seconds*((day?.034:RestWatts)+Extra*(day?.005:.003))+flight*(.032583-.005);

        // A paid throat promises a delivery, but its sugar is unavailable until
        // touchdown. Only the outstanding trip works during the resting gap.
        internal double FeedGap(double forecast) => paid && Flying ? 2*distance-age : forecast;

        internal double Remaining(double forecast,int take)
        {
            double gap=FeedGap(forecast);
            double flight=Flying?2*distance-age:0;
            if(!double.IsFinite(gap) || gap<flight) return double.NegativeInfinity;
            return (pearls+stores-take)*PearlJoules+opened+sugar*.8-Cost(gap-flight,false,0)-Cost(flight,true,flight);
        }

        // Gross J of sugar and usable J remaining in the last opened pearl.
        // Only attended time reaches this method. No catch-up on stream or load.
        internal void Work(double seconds,bool day,double flight)
        {
            double need=Cost(seconds,day,flight);
            double used=Math.Min(sugar,need/.8);
            sugar-=used;
            need-=used*.8;
            while(need>opened+1e-9 && (pearls>0 || stores>0))
            {
                if(pearls>Reserve || stores==0) pearls--;
                else stores--;
                opened+=PearlJoules;
            }
            opened=Math.Max(0,opened-need);
        }

        // A shutter supplies the gap from landing to the following feed.
        // NaN pauses its brood. Wild banks use their own funded nursery.
        internal void Return(bool funded=false,double? keeperGap=null)
        {
            if(!paid) return;
            paid=false;
            // There is room for ten solid pearls and one batch being made.
            sugar+=16*SugarMg;
            if(sugar>=1600 && pearls<FoldrayNest.Hollows) { sugar-=1600; pearls++; }
            else if(sugar>=1600 && !keeperGap.HasValue && funded && !departed && stores<FoldrayNest.Hollows)
            {
                sugar-=1600;
                stores++;
            }
            sugar=Math.Min(1600,sugar);
            // Repair, skins and waste have first call on each day's pollen.
            if(upkeep>0) upkeep-=PollenMg;
            else if(keeperGap.HasValue)
            {
                if(Remaining(keeperGap.Value,0)>=0) youngMg=Math.Min(800,youngMg+PollenMg);
            }
            else if(funded && !departed && !Paused) Grow();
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

        internal bool Advance(FloraField field,Knotbloom.Patch patch,double now,double dt,bool day,bool funded=false,double? keeperGap=null)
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
            if(!(before<2*distance && age>=2*distance && paid)) return false;
            Return(funded,keeperGap);
            return true;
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
            w.Write(lineage); w.Write(helpers); w.Write(rounds); w.Write(today);
            w.Write(stores); w.Write(mate); w.Write(departed);
            w.Write(Visits); w.Write(HandCase.mate); w.Write(HandCase.pearls); w.Write(ReserveWh);
        }

        internal static FoldrayFamily Read(BinaryReader b,int version=LifeLedger.Version)
        {
            var f=new FoldrayFamily {
                upkeep=b.ReadInt32(),pearls=b.ReadInt32(),youngMg=b.ReadInt32(),flier=b.ReadInt32(),
                sugar=b.ReadDouble(),opened=b.ReadDouble(),wait=b.ReadDouble(),age=b.ReadDouble(),
                distance=b.ReadDouble(),dx=b.ReadDouble(),dz=b.ReadDouble(),head=b.ReadSingle(),
                x=b.ReadInt32(),z=b.ReadInt32(),site=b.ReadInt32(),paid=b.ReadBoolean()
            };
            for(int i=0;i<4;i++) f.dust[i]=b.ReadUInt32();
            if(version>=3)
            {
                f.lineage=b.ReadInt32(); f.helpers=b.ReadInt32(); f.rounds=b.ReadInt32(); f.today=b.ReadInt32();
                f.stores=b.ReadInt32(); f.mate=b.ReadInt32(); f.departed=b.ReadBoolean();
                if(f.lineage is <=0 or >200000000 || f.helpers is <0 or >5 || f.rounds is <0 or >4 ||
                    f.today is <0 or >200 || f.stores is <0 or >FoldrayNest.Hollows ||
                    f.mate is <0 or >200000000 || f.mate==f.lineage || f.mate!=0 && f.helpers!=5 ||
                    (f.departed || f.helpers==5) && (f.youngMg!=0 || f.rounds!=0) ||
                    f.departed && f.helpers!=0) return null;
            }
            if(version>=4)
            {
                f.Visits=b.ReadByte();
                int donor=b.ReadInt32(),stock=b.ReadInt32();
                f.ReserveWh=b.ReadDouble();
                if(f.Visits>2 || f.Visits!=0 && f.mate==0) return null;
                if(donor==0)
                {
                    if(stock!=0 || f.ReserveWh!=0) return null;
                }
                else
                {
                    if(!f.departed || f.stores!=0 || donor is <1 or >200000000 || donor==f.lineage ||
                        stock is <Reserve or >FoldrayNest.Hollows || !(f.ReserveWh is >=0 and <=CapacityWh)) return null;
                    f.HandCase=new Departure(f.lineage,donor,stock);
                }
            }
            return f.upkeep is >=0 and <=404 && f.pearls is >=0 and <=FoldrayNest.Hollows && f.youngMg is >=0 and <=800 && f.flier is >=0 and <4 &&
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
            if(crew.IsHost || source!=0) return Verdict.Malformed;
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
        bool rayDay,twoRations;

        // Homes validates the shutter and its own delivery gap inside install.
        // Return true only after storing all six IDs and the full stock together.
        internal bool WakeFoldrays(FoldrayFamily.Departure expected,Func<FoldrayFamily.Departure,bool> install)
        {
            if(game.Crew is {Active:true,IsHost:false} || LifeLedger.Foldrays is not {} family ||
                !family.Wake(expected,install)) return false;
            game.Crew?.Get<CrewFoldray>()?.Share();
            return true;
        }

        void LeaveRays()
        {
            twoRations=false;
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
            var (_,e,n)=FoldrayFamily.Bank;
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
                        twoRations=pendingRays.Rations>=2;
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
                    if(!rayDay) family.Night();
                    if(family.wait<=0 && rayDay && rayRoutes is {Count:>0} && FoldrayFamily.Window(day,now))
                        changed|=family.Launch(flora,rayRoutes,rayPatch,now);
                }
                if(family.Advance(flora,rayPatch,now,dt,rayDay,twoRations && now<surveyRays))
                {
                    rayReturn=Time.frameCount;
                    changed=true;
                }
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
