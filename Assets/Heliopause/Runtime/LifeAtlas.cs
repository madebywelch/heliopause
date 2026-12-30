using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using static Heliopause.FaunaKinds;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // One herd's year on the map: a summer ground, a winter ground and the path
    // between them. The bed is the hub, with a clear walk to every other site.
    internal sealed class HerdHome
    {
        internal const int Water=0,FeedA=1,FeedB=2,Bed=3,Lookout=4,Nursery=5,Display=6,Haunt=7,Roles=8;

        internal sealed class Ground
        {
            public readonly LifeSite[] sites;
            public Ground(int extra=0) => sites=new LifeSite[Roles+extra];
            public Vector2 bulls; // Where the bachelors stand from the band. Zero keeps them in it
            public bool Has(int role) => sites[role].Kind!=LifeStation.None;
            uint direct; // Pairs of sites with a clear walk between them
            static uint Pair(int a,int b) => 1u<<(a<b?b*(b-1)/2+a:a*(a-1)/2+b);
            internal void Join(int a,int b) => direct|=Pair(a,b);
            internal bool Joined(int a,int b) => a==b || a==Bed || b==Bed || (direct&Pair(a,b))!=0;
            // A missing site falls back on the bed.
            public ref LifeSite At(int role) => ref sites[Has(role)?role:Bed];
        }
        public uint key;
        public int species,seats,turn; // Turn: thirds of a round between herds at one water
        public Ground summer,winter;   // The same object for a herd that stays all year
        public (double east,double north)[] route;
        public float length;
        public bool Travels => route!=null;
    }

    // The country in squares of about two kilometres. Each is surveyed once from
    // the seed, then holds the same herds, waters and paths for everyone. A square
    // knows only itself, so the order in which squares are visited cannot matter.
    [AutoStaticsCleanup]
    internal static partial class LifeAtlas
    {
        const double Square=2048;
        const int Inner=32,Rim=2,Across=Inner+2*Rim,Nodes=Across*Across,Kept=25;

        sealed class Deme
        {
            public uint key,seed;
            public int world,used,surveyed;
            public bool ready;
            public readonly List<HerdHome> herds=new();
            public readonly List<LifeSite> waters=new(),colonies=new(),cliffs=new();
            public float fertile; // Share of the land that suits some grazer
        }

        static readonly Dictionary<uint,Deme> demes=new();
        static readonly List<uint> shed=new();
        [NoAutoStaticsCleanup] static readonly Stopwatch watch=new();
        static IEnumerator<int> work;
        static Deme current;
        static int clock,world=-1;
        static uint seed;

        static int Columns => ColumnsOn(World);
        static int ColumnsOn(int planet) => (int)Math.Min(8192,Math.Round(2*Math.PI*LifeLand.Radius(planet)/Square));
        internal static double Breadth => 2*Math.PI*LifeLand.Radius(World)/Columns;

        internal static uint Key(uint deme,int herd) => deme|(uint)herd;
        internal static uint DemeOf(uint herd) => herd&~127u;
        internal static int Member(uint herd) => (int)(herd&127);

        public static uint DemeAt(double east,double north)
        {
            int columns=Columns,row=(int)Math.Floor(east/Breadth)+2048,column=(int)Math.Floor(north/Breadth)%columns;
            if(column<0) column+=columns;
            return (uint)column<<19|(uint)Math.Clamp(row,0,4095)<<7;
        }

        // South west corner. The whole square lies on one side of the date line.
        internal static (double east,double north) Corner(uint deme) => Point(World,deme,0);
        internal static (double east,double north) Heart(uint deme) => Heart(World,deme);
        internal static (double east,double north) Heart(int planet,uint deme) => Point(planet,deme,.5);

        static (double east,double north) Point(int planet,uint deme,double offset)
        {
            int columns=ColumnsOn(planet),column=(int)(deme>>19);
            double breadth=2*Math.PI*LifeLand.Radius(planet)/columns;
            return (((int)(deme>>7&4095)-2048)*breadth+offset*breadth,
                (column>=(columns+1)/2?column-columns:column)*breadth+offset*breadth);
        }

        static Deme Find(uint deme)
        {
            Refresh();
            if(!demes.TryGetValue(deme,out var d) || !d.ready) return null;
            d.used=++clock;
            return d;
        }

        // Another world, or the same world from another seed, is another atlas.
        static void Refresh()
        {
            if(world==World && seed==Seed(World)) return;
            Forget();
            world=World;
            seed=Seed(World);
        }

        internal static void Forget()
        {
            demes.Clear();
            work=null;
            current=null;
            world=-1;
        }

        public static bool Ready(uint deme) => Find(deme)!=null;
        internal static float Fertile(uint deme) => Find(deme)?.fertile??0;
        internal static IReadOnlyList<HerdHome> Herds(uint deme) => Find(deme)?.herds??(IReadOnlyList<HerdHome>)Array.Empty<HerdHome>();
        internal static HerdHome Home(uint herd)
        {
            var d=Find(DemeOf(herd));
            if(d==null) return null;
            foreach(var h in d.herds) if(h.key==herd) return h;
            return null;
        }

        public static int Sites(uint herd,Span<LifeSite> into)
        {
            var home=Home(herd);
            if(home==null) return 0;
            int n=0;
            void Add(HerdHome.Ground g,Span<LifeSite> to)
            {
                foreach(var s in g.sites) if(s.Kind!=LifeStation.None && n<to.Length) to[n++]=s;
            }
            Add(home.summer,into);
            if(home.winter!=home.summer) Add(home.winter,into);
            return n;
        }
        static int Copy(List<LifeSite> from,Span<LifeSite> into)
        {
            int n=Math.Min(into.Length,from?.Count??0);
            for(int i=0;i<n;i++) into[i]=from[i];
            return n;
        }
        public static int Colonies(uint deme,Span<LifeSite> into) => Copy(Find(deme)?.colonies,into);
        public static int Cliffs(uint deme,Span<LifeSite> into) => Copy(Find(deme)?.cliffs,into);
        internal static int Waters(uint deme,Span<LifeSite> into) => Copy(Find(deme)?.waters,into);

        // Survey the nine squares round a place, nearest first, for no longer than
        // the budget. An infinite budget finishes them.
        public static void Tick(double east,double north,float budgetMs)
        {
            Refresh();
            watch.Restart();
            while(true)
            {
                if(work==null)
                {
                    uint next=Missing(east,north);
                    if(next==uint.MaxValue) return;
                    Begin(next);
                }
                if(!work.MoveNext()) Finish();
                if(watch.Elapsed.TotalMilliseconds>=budgetMs) return;
            }
        }

        // Finish one square now.
        internal static void Survey(uint deme)
        {
            Refresh();
            if(demes.TryGetValue(deme,out var d) && d.ready) return;
            if(current==null || current.key!=deme) Begin(deme);
            while(work.MoveNext()) {}
            Finish();
        }

        internal static bool Settled(double east,double north) { Refresh(); return Missing(east,north)==uint.MaxValue; }

        static uint Missing(double east,double north)
        {
            double best=double.MaxValue;
            uint found=uint.MaxValue;
            for(int i=-1;i<=1;i++)
            for(int j=-1;j<=1;j++)
            {
                uint deme=DemeAt(east+i*Breadth,north+j*Breadth);
                if(demes.TryGetValue(deme,out var d) && d.ready) continue;
                var (e,n)=Heart(deme);
                double x=e-east,z=LifeLand.Nearest(n,north)-north,far=x*x+z*z;
                if(far<best) (best,found)=(far,deme);
            }
            return found;
        }

        static void Begin(uint deme)
        {
            if(demes.Count>=Kept)
            {
                // Forget the squares that nobody has asked about for longest.
                shed.Clear();
                shed.AddRange(demes.Keys);
                shed.Sort((a,b)=>demes[a].used.CompareTo(demes[b].used));
                for(int i=0;i<=demes.Count-Kept;i++) demes.Remove(shed[i]);
            }
            demes[deme]=current=new Deme{key=deme,world=World,seed=Seed(World),used=++clock};
            work=Chart(current);
        }

        static void Finish()
        {
            current.ready=true;
            current.used=++clock;
            work=null;
            current=null;
        }
    }
}
