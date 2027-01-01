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
            var trees=new List<(double e,double n,float reach)>();
            foreach(var stand in layers[0].patches)
                for(int k=0;k<stand.count;k++)
                {
                    var r=stand.plants[k].root;
                    double x=stand.x*64d+r.x,z=stand.z*64d+r.z;
                    if(!Fallen(stand,layers[0],stand.plants[k].site) && Math.Abs(x-e)<24 && Math.Abs(z-n)<24)
                        trees.Add((x,z,FaunaField.WillowFoot*stand.plants[k].scale+.2f));
                }
            bool Route(double dx,double dz,double distance)
            {
                int steps=(int)Math.Ceiling(distance*4);
                for(int j=0;j<=steps;j++)
                {
                    double x=e+dx*j/steps,z=n+dz*j/steps;
                    if(OverlapsRock(x,z,.2f) || FaunaField.LooseStone(x,z,.2f) ||
                        Homes.Inside(0,x,z,.2f)>0 || IntactHeight(x,z)<=0) return false;
                    foreach(var tree in trees)
                        if((tree.e-x)*(tree.e-x)+(tree.n-z)*(tree.n-z)<tree.reach*tree.reach) return false;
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
        internal static (int id,double east,double north) Bank => ReliefMap.Revision>=2
            ? (72,6950.9311468338283,-76674.8454062497)
            : Bank821;
        internal static double East => Bank.east;
        internal static double North => Bank.north;
        internal static bool Here => World==0 && ReliefMap.Revision >= 1 && Seed(0)==DefaultSeed(0);
        internal static readonly (int x,int z) OldBank=(int.MinValue,0);
        internal (int x,int z) cell=OldBank;
        internal static (int x,int z) Cell(double e,double n)
        {
            int side=FloraField.RaySide;
            int i=(int)Math.Floor(e/side),j=(int)Math.Floor(n/side);
            return e==(i+.5)*side && n==(j+.5)*side?(i,j):OldBank;
        }

        internal static uint Identity((int x,int z) cell,int seat) =>
            unchecked((uint)(cell.x*73856093^cell.z*19349663)+8210u+(uint)seat);
        internal static uint Key((int x,int z) cell) => LifeHash.Seeded(821,(uint)cell.x,(uint)cell.z)|1u;
        internal static FoldrayFamily Saved((int x,int z) origin) => origin==OldBank?LifeLedger.Foldrays:
            LifeLedger.Meadows.TryGetValue(origin,out var saved)?saved:null;
        internal int size=6;
        internal bool Legacy => cell==OldBank;
        internal (double e,double n)? bed;
        internal double E => bed?.e ?? (Legacy?East:(cell.x+.5)*FloraField.RaySide);
        internal double N => bed?.n ?? (Legacy?North:(cell.z+.5)*FloraField.RaySide);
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

        int helpers,rounds,today,stores;

        internal void Night()
        {
            upkeep=200+helpers*34;
            today=0;
        }

        void Grow()
        {
            // A full second cup covers the young even before the first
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
            seconds*((day?.034:RestWatts)+helpers*(day?.005:.003))+flight*(.032583-.005);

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

        internal void Return(bool funded=false)
        {
            if(!paid) return;
            paid=false;
            // There is room for ten solid pearls and one batch being made.
            sugar+=16*SugarMg;
            if(sugar>=1600 && pearls<FoldrayNest.Hollows) { sugar-=1600; pearls++; }
            else if(sugar>=1600 && funded && stores<FoldrayNest.Hollows)
            {
                sugar-=1600;
                stores++;
            }
            sugar=Math.Min(1600,sugar);
            // Repair, skins and waste have first call on each day's pollen.
            if(upkeep>0) upkeep-=PollenMg;
            else if(funded && !Paused) Grow();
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

        internal static bool Window(in WorldClimate.Day day,double now,double east,double north)
        {
            for(int i=0;i<=Slot;i+=10)
            {
                float sun=day.Sun(i);
                if(sun<=0 || sun<=.32f && day.Sun(i+1)<sun || day.At(i) is <10 or >28) return false;
                var gust=Squall.Sample(Point(east/Radius,north/Radius),(float)(now+i),out _).Wind;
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
                if(patch.Sips(i)==0 || patch.Opening<.5f || !Safe(E,N,r,now)) continue;
                (x,z,site,dx,dz,distance,head)=(r.x,r.z,r.site,r.dx,r.dz,r.d,r.head);
                age=0;
                wait=Slot/4;
                flier=(flier+1)%Math.Min(size,4);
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

        internal bool Advance(FloraField field,Knotbloom.Patch patch,double now,double dt,bool day,bool funded=false)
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
            Return(funded);
            return true;
        }

        internal Vector3? flierPosition;

        internal void Draw(Vector3 lip,Quaternion turn,FoldrayNest stone,FaunaModels models,FoldrayAudio rays,Camera eyes,float seconds,float heading=0)
        {
            flierPosition=null;
            var frame=turn;
            turn*=Quaternion.Euler(0,heading,0);
            var home=Matrix4x4.TRS(lip-turn*FoldrayNest.Lip,turn,Vector3.one);
            stone.Draw(home,pearls);
            float scale=FaunaModels.Build(FaunaKinds.Foldray).Size;
            var up=turn*Vector3.up;
            for(int i=0;i<size;i++)
            {
                var (bed,q)=FoldrayNest.Bed(i);
                var a=new FaunaContact { Species=FaunaKinds.Foldray,Id=Identity(cell,i),Scale=scale,FullScale=scale,
                    Position=home.MultiplyPoint3x4(bed),Forward=turn*q*Vector3.forward,Normal=turn*q*Vector3.up,
                    Up=up,Travel=Vector2.up,Maturity=1,Vitality=1,Rest=1 };
                if(i==flier && distance>0 && age<2*distance+3)
                {
                    bool back=age>=distance;
                    float left=(float)Math.Max(0,back?2*distance-age:age);
                    var way=frame*new Vector3((float)dx,0,(float)dz).normalized;
                    a.Rest=0;
                    a.Throat=paid?1:0;
                    FoldrayFlight.Home(ref a,lip,way,up,left,0);
                    if(!back) a.Forward=-a.Forward;
                    float u=Mathf.Clamp01(Distance(left)/Distance((float)distance));
                    float rise=IntactHeight(E+dx*u,N+dz*u)-IntactHeight(E,N);
                    var aim=lip+way*(float)(u*distance)+up*(rise+Mathf.Lerp(.075f,head,Mathf.InverseLerp(.9f,1,u))-FoldrayNest.Lip.y);
                    a.Position=Vector3.Lerp(a.Position,aim,Mathf.Clamp01(left/.4f));
                    if(!Flying)
                    {
                        float settle=Mathf.SmoothStep(0,1,(float)(age-2*distance-1)*.5f);
                        a.Position=Vector3.Lerp(lip,home.MultiplyPoint3x4(bed),settle);
                        a.Rest=settle;
                    }
                }
                if(i==flier && Flying) flierPosition=a.Position;
                if(!FoldrayMotion.Seen(a.Position,eyes)) continue;
                models.Draw(in a,true,seconds);
                rays.Hear(in a,seconds);
            }
        }

        internal void Write(BinaryWriter w)
        {
            w.Write(cell.x); w.Write(cell.z); w.Write((byte)size);
            w.Write(upkeep); w.Write(pearls); w.Write(youngMg); w.Write(flier);
            w.Write(sugar); w.Write(opened); w.Write(wait); w.Write(age);
            w.Write(distance); w.Write(dx); w.Write(dz); w.Write(head);
            w.Write(x); w.Write(z); w.Write(site); w.Write(paid);
            foreach(uint pollen in dust) w.Write(pollen);
            w.Write(helpers); w.Write(rounds); w.Write(today); w.Write(stores);
        }

        internal static FoldrayFamily Read(BinaryReader b,int version=LifeLedger.Version)
        {
            var f=new FoldrayFamily {
                cell=version>=7?(b.ReadInt32(),b.ReadInt32()):OldBank,
                size=version>=7?b.ReadByte():6,
                upkeep=b.ReadInt32(),pearls=b.ReadInt32(),youngMg=b.ReadInt32(),flier=b.ReadInt32(),
                sugar=b.ReadDouble(),opened=b.ReadDouble(),wait=b.ReadDouble(),age=b.ReadDouble(),
                distance=b.ReadDouble(),dx=b.ReadDouble(),dz=b.ReadDouble(),head=b.ReadSingle(),
                x=b.ReadInt32(),z=b.ReadInt32(),site=b.ReadInt32(),paid=b.ReadBoolean()
            };
            if(f.size is <2 or >6 || f.flier>=f.size || (f.Legacy?f.size!=6:
                Math.Abs((long)f.cell.x)>int.MaxValue/FloraField.RaySide || Math.Abs((long)f.cell.z)>int.MaxValue/FloraField.RaySide)) return null;
            for(int i=0;i<4;i++) f.dust[i]=b.ReadUInt32();
            if(version>=3)
            {
                // Versions 3 and 4 wrapped growth in departure data. Validate
                // the retired fields without restoring a second family.
                bool legacy=version<=4;
                int lineage=legacy?b.ReadInt32():0;
                f.helpers=b.ReadInt32(); f.rounds=b.ReadInt32(); f.today=b.ReadInt32(); f.stores=b.ReadInt32();
                if(f.helpers is <0 or >5 || f.rounds is <0 or >4 || f.today is <0 or >200 ||
                    f.stores is <0 or >FoldrayNest.Hollows ||
                    f.helpers==5 && (f.youngMg!=0 || f.rounds!=0)) return null;
                if(legacy)
                {
                    int mate=b.ReadInt32();
                    bool departed=b.ReadBoolean();
                    if(lineage is <=0 or >200000000 || mate is <0 or >200000000 || mate==lineage ||
                        mate!=0 && f.helpers!=5 || departed && (f.helpers!=0 || f.youngMg!=0 || f.rounds!=0)) return null;
                    if(version==4)
                    {
                        byte visits=b.ReadByte();
                        int donor=b.ReadInt32(),stock=b.ReadInt32();
                        double charge=b.ReadDouble();
                        if(visits>2 || visits!=0 && mate==0) return null;
                        if(donor==0)
                        {
                            if(stock!=0 || charge!=0) return null;
                        }
                        else if(!departed || f.stores!=0 || donor is <1 or >200000000 || donor==lineage ||
                            stock is <Reserve or >FoldrayNest.Hollows || !(charge is >=0 and <=80)) return null;
                    }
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
        internal override void Joined(int peer)
        {
            if(LifeLedger.Foldrays!=null) Share(LifeLedger.Foldrays,peer);
            foreach(var family in LifeLedger.Meadows.Values) Share(family,peer);
        }

        internal void Share(FoldrayFamily family,int target=-1)
        {
            if(!crew.IsHost) return;
            using var bytes=new MemoryStream();
            using var writer=new BinaryWriter(bytes);
            family.Write(writer);
            Send(bytes.ToArray(),target);
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            if(crew.IsHost || source!=0) return Verdict.Malformed;
            var family=FoldrayFamily.Read(reader);
            if(family==null || reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
            LifeLedger.Remember(family);
            return Verdict.Applied;
        }
    }

    public sealed partial class FaunaField
    {
        sealed class RayHome
        {
            internal (int x,int z) cell;
            internal uint key;
            internal float report,heading;
            internal FoldrayFamily family;
            internal FloraField.RaySurvey survey,pending;
            internal IEnumerator<int> search;
            internal double nextSurvey,attempt;
            internal bool day;
        }

        // A 32 m view can touch only the current 40 m square and its neighbours.
        // Cache empty squares too. Only a flight makes a new entry in the save.
        readonly RayHome[] rayHomes=new RayHome[9];
        const int RayBank=-4;
        RayHome oldHome,keptHome;

        bool AtFamily(Ray ray,Vector3 feet,out FoldrayFamily family)
        {
            bool Aimed(FoldrayFamily f)
            {
                if(f==null || flora.pairs.Spent(seed,FoldrayFamily.Key(f.cell)) ||
                    DistanceSq(f.E-eyeX,f.N-eyeZ)>9 || !TryGround(f.E,f.N,out float h)) return false;
                var lip=inverse*Relative(f.E,f.N,h+FoldrayNest.Lip.y);
                float along=Vector3.Dot(lip-ray.origin,ray.direction);
                return along>0 && along<=Expedition.HandReach && (feet-lip).sqrMagnitude<=2.25f && (ray.GetPoint(along)-lip).sqrMagnitude<=.14f*.14f &&
                    !Physics.Linecast(ray.origin,lip,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            }
            family=oldHome?.family;
            if(Aimed(family)) return true;
            foreach(var home in rayHomes)
                if(Aimed(home?.family)) { family=home.family; return true; }
            family=null;
            return false;
        }

        bool FamilyNearby(double x,double z)
        {
            bool Near(FoldrayFamily f) => f!=null && f.cell!=flora.Sleepers.Origin &&
                DistanceSq(f.E-x,f.N-z)<.36f;
            foreach(var home in placedRays) if(DistanceSq(home.family.E-x,home.family.N-z)<.36f) return true;
            if(Near(oldHome?.family)) return true;
            foreach(var home in rayHomes) if(Near(home?.family)) return true;
            return false;
        }
        readonly Knotbloom.Patch rayPatch=new();
        FoldrayNest stone;
        FoldrayAudio rays;
        GameObject raySounds;

        void PrepareRayBank()
        {
            if(stone!=null) return;
            stone=new FoldrayNest(game.weather.Rock);
            raySounds=new GameObject("Foldray bank");
            rays=new FoldrayAudio(raySounds.transform);
        }

        void LeaveRays()
        {
            foreach(var home in placedRays) home.search?.Dispose();
            placedRays.Clear();
            wildSites.Clear();
            foreach(var home in rayHomes) home?.search?.Dispose();
            Array.Clear(rayHomes,0,rayHomes.Length);
            oldHome?.search?.Dispose();
            oldHome=null;
            keptHome?.search?.Dispose();
            keptHome=null;
            stone?.Dispose();
            stone=null;
            if(raySounds!=null) UnityEngine.Object.Destroy(raySounds);
            rays=null;
            raySounds=null;
        }

        void Foldrays(float dt,bool draw)
        {
            if(World!=0 || !MeadowPair.Arrived || flora==null) return;
            const int side=FloraField.RaySide;
            int x=(int)Math.Floor(eyeX/side),z=(int)Math.Floor(eyeZ/side);
            var old=FoldrayFamily.Here?LifeLedger.Foldrays:null;
            var pair=flora.Sleepers;
            bool Vacant((int x,int z) cell) => pair.Family && pair.Origin==cell ||
                flora.pairs.Spent(seed,FoldrayFamily.Key(cell));
            if(pair.Family && pair.awake && pair.seed==seed && DistanceSq(eyeX-pair.bedEast,eyeZ-pair.bedNorth)<=32*32)
            {
                var family=FoldrayFamily.Saved(pair.Origin);
                if(family==null)
                {
                    family=new FoldrayFamily {cell=pair.Origin,size=pair.foldrays};
                    LifeLedger.Remember(family);
                }
                // The donor cell stays the identity. Only the flight routes move.
                if(keptHome?.family!=family || family.bed!=(pair.bedEast,pair.bedNorth))
                {
                    keptHome?.search?.Dispose();
                    family.bed=(pair.bedEast,pair.bedNorth);
                    keptHome=new RayHome {family=family};
                }
                Attend(keptHome,dt,draw);
            }
            if(old!=null && !Vacant(old.cell) && DistanceSq(eyeX-old.E,eyeZ-old.N)<=32*32)
            {
                if(oldHome?.family!=old) oldHome=new RayHome {family=old};
                Attend(oldHome,dt,draw);
            }
            bool sampled=false;
            for(int i=x-1;i<=x+1;i++)
            for(int j=z-1;j<=z+1;j++)
            {
                double e=(i+.5)*side,n=(j+.5)*side;
                if(DistanceSq(eyeX-e,eyeZ-n)>32*32) continue;
                // A saved stone has first claim on its whole feeding disc.
                if(old!=null && DistanceSq(FoldrayFamily.East-e,FoldrayFamily.North-n)<40*40) continue;
                if(Vacant((i,j))) continue;
                int slot=((i%3+3)%3)*3+(j%3+3)%3;
                var home=rayHomes[slot];
                LifeLedger.Meadows.TryGetValue((i,j),out var saved);
                if(home==null || home.cell!=(i,j))
                {
                    if(saved==null && sampled) continue;
                    home?.search?.Dispose();
                    rayHomes[slot]=home=new RayHome {cell=(i,j)};
                    if(saved==null)
                    {
                        sampled=true;
                        int size=FloraField.FoldrayMeadow(i,j).size;
                        if(size>0) home.family=new FoldrayFamily {cell=(i,j),size=size};
                    }
                }
                if(saved!=null) home.family=saved;
                if(home.family!=null) Attend(home,dt,draw);
            }
            for(int i=placedRays.Count-1;i>=0;i--)
            {
                var home=placedRays[i];
                if(Time.unscaledTime-home.report>2)
                {
                    home.search?.Dispose();
                    placedRays.RemoveAt(i);
                }
                else if(DistanceSq(eyeX-home.family.E,eyeZ-home.family.N)<=32*32) Attend(home,dt,draw);
            }
            if(draw) rays?.Tick(game,dt);
        }

        void Attend(RayHome home,float dt,bool draw)
        {
            var family=home.family;
            double e=family.E,n=family.N,now=BinarySystem.Time;
            if(!TryGround(e,n,out float h)) return;
            if(game.Crew?.Active==true && !game.Crew.IsHost)
                family.age=Math.Min(90,family.age+dt);
            else if(dt>0)
            {
                if(now>=home.nextSurvey)
                {
                    if(home.search==null)
                    {
                        home.pending=new FloraField.RaySurvey();
                        home.search=flora.SurveyRays(e,n,now,home.pending);
                    }
                    if(!home.search.MoveNext())
                    {
                        home.search.Dispose();
                        home.search=null;
                        home.survey=home.pending;
                        home.pending=null;
                        home.nextSurvey=now+(home.survey.routes.Count==0?30:300);
                    }
                }
                int old=family.pearls;
                bool loaded=family.paid,changed=false;
                if(now>=home.attempt)
                {
                    var day=WorldClimate.DayAt(WorldClimate.Way(0,now),0,e/Radius,n/Radius,h);
                    home.day=day.Sun()>0;
                    home.attempt=now+1;
                    if(!home.day) family.Night();
                    if(family.wait<=0 && home.day && home.survey?.routes.Count>0 &&
                        FoldrayFamily.Window(day,now,e,n))
                        changed=family.Launch(flora,home.survey.routes,rayPatch,now);
                }
                changed|=family.Advance(flora,rayPatch,now,dt,home.day,home.survey?.Rations>=2 && now<home.nextSurvey);
                if(old<family.pearls) rays?.Drop(inverse*Relative(e,n,h+FoldrayNest.Lip.y)+inverse*Quaternion.Euler(0,home.heading,0)*(FoldrayNest.Hollow(family.pearls-1)-FoldrayNest.Lip));
                if(home.key==0 && (changed || loaded!=family.paid || old!=family.pearls))
                {
                    LifeLedger.Remember(family);
                    game.Crew?.Get<CrewFoldray>()?.Share(family);
                }
            }
            if(!draw) return;
            PrepareRayBank();
            var lip=inverse*Relative(e,n,h+FoldrayNest.Lip.y);
            family.Draw(lip,inverse,stone,models,rays,game.eyes,(float)(now%4096),home.heading);
        }
    }
}
