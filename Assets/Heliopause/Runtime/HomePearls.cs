using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Inspect the pocket and approach. A covered route is neither a claim on a
    // shared flower nor a forecast of a loaded return.
    internal sealed class HomeRaySurvey
    {
        double east,north;
        HomeSite home;
        int lastFrame,revision;
        float refresh;
        IEnumerator<int> search;
        string result;

        static string Air(Expedition game,double e,double n,out float y)
        {
            if(!game.Home.Ground(0,e,n,out y)) return "Check ground under shutter";
            var air=WorldAtmosphere.Sample(0,y,game.weather.Airflow.PressureSeverity);
            if(air.PressureKPa is <80 or >105) return $"Air {air.PressureKPa:0.#} kPa, needs 80 to 105";
            if(air.OxygenKPa is <15 or >22) return $"Oxygen {air.OxygenKPa:0.#} kPa, needs 15 to 22";
            return null;
        }

        internal string Read(Expedition game,HomeSite site,HomeFitting shutter)
        {
            if(site.Anchor.World!=0) return "Needs a Vesper meadow";
            site.Plan(shutter.Position,out double e,out double n);
            string fault=Air(game,e,n,out float y);
            if(fault!=null) return fault;
            if(!MeadowPair.Arrived || !game.weather.TryGetComponent<FloraField>(out var flora) || !flora.Foraging)
                return "Meadow unavailable";

            // Discard a partial survey after looking away. Its patches can
            // stream out while the keeper is elsewhere.
            if(home!=site || revision!=site.Revision || east!=e || north!=n || Time.frameCount-lastFrame>1)
            {
                search?.Dispose();
                search=null;
                result=null;
                (home,revision,east,north)=(site,site.Revision,e,n);
            }
            lastFrame=Time.frameCount;
            if(search==null && (result==null || Time.time>=refresh))
            {
                search=Inspect(game,flora,shutter,y);
            }
            if(search!=null && !search.MoveNext())
            {
                search.Dispose();
                search=null;
                refresh=Time.time+30;
            }
            return result??"Checking Knotbloom routes";
        }

        // FoldrayBanks uses a metre of uninterrupted fall as the bedding
        // drainage test. At a home use the ground the keeper has shaped.
        static bool Drains(double e,double n,float height)
        {
            for(int i=0;i<16;i++)
            {
                double dx=.125*Math.Cos(i*Math.PI/8),dz=.125*Math.Sin(i*Math.PI/8);
                float previous=height;
                for(int j=1;j<=8;j++)
                {
                    if(!OceanWorld.TryGround(e+j*dx,n+j*dz,out float y) || !(y>0 && y<previous)) break;
                    if(j==8) return true;
                    previous=y;
                }
            }
            return false;
        }

        static string Pocket(double e,double n,float height,double now)
        {
            if(!Drains(e,n,height)) return "Bedding needs 1 m of dry downhill ground";
            var day=WorldClimate.DayAt(0,e/OceanWorld.Radius,n/OceanWorld.Radius,height,now);
            // Sample the 128 linear climate intervals from sunrise. Check
            // both sides of each light change under the shaded slab.
            for(int half=0;half<2;half++)
            {
                bool lit=half==0;
                int low=lit?6:4,high=lit?24:18;
                for(int i=0;i<=64;i++)
                {
                    double t=day.Sunrise+(half*64+i)*day.Length/128;
                    float heat=WorldClimate.Felt(day.At(t),day.Mean,1,1,lit);
                    if(!(heat>=low && heat<=high))
                        return $"{(lit?"Day":"Night")} pocket {heat:0.##} C, needs {low} to {high}";
                }
            }
            return null;
        }

        static string RouteFault(FloraField.RaySurvey survey)
        {
            if(survey.Funded) return null;
            return survey.routes.Count<40?$"{survey.routes.Count}/40 sheltered routes to Knotbloom":
                $"{FloraField.Spare(survey.clear,survey.wick)}/40 spare Knotbloom roots";
        }

        IEnumerator<int> Inspect(Expedition game,FloraField flora,HomeFitting shutter,float height)
        {
            string fault=Pocket(east,north,height,BinarySystem.Time);
            if(fault!=null)
            {
                result=fault;
                yield break;
            }
            var first=new FloraField.RaySurvey();
            using(var scan=flora.SurveyRays(east,north,BinarySystem.Time,first))
                while(scan.MoveNext()) yield return scan.Current;
            result=RouteFault(first);
            if(result!=null) yield break;
            int routes=first.routes.Count;

            HomeFitting nearest=default;
            float distance=float.PositiveInfinity;
            foreach(var other in home.Fittings.Values)
            {
                if(other.Kind!=HomeKind.FoldrayShutter || other.Id==shutter.Id || other.KeeperFull) continue;
                var offset=other.Position-shutter.Position;
                float d=offset.x*offset.x+offset.z*offset.z;
                if(d<=0 || d>distance || (d==distance && other.Id>=nearest.Id)) continue;
                (nearest,distance)=(other,d);
            }
            if(float.IsPositiveInfinity(distance))
            {
                result=$"{routes} sheltered routes    Split needs a second shutter here";
                yield break;
            }
            result=$"{routes} sheltered routes    Checking nearest shutter";
            home.Plan(nearest.Position,out double e,out double n);
            fault=Air(game,e,n,out float y)??Pocket(e,n,y,BinarySystem.Time);
            if(fault!=null)
            {
                result="Nearest shutter    "+fault;
                yield break;
            }
            var second=new FloraField.RaySurvey();
            using(var scan=flora.SurveyRays(e,n,BinarySystem.Time,second))
                while(scan.MoveNext()) yield return scan.Current;
            result=$"{routes} routes    "+SplitFood(flora,first,second,BinarySystem.Time);
        }

        // Count a shared root once, even when the two approaches differ.
        // Read both balances at the same instant without spending a landing.
        static string SplitFood(FloraField flora,FloraField.RaySurvey first,FloraField.RaySurvey second,double now)
        {
            string fault=RouteFault(second);
            if(fault!=null) return "Nearest shutter    "+fault;
            var roots=new Dictionary<(int x,int z,int site),int>();
            var patches=new HashSet<(int x,int z)>();
            void Include(FloraField.RaySurvey survey,int side)
            {
                foreach(var route in survey.routes)
                {
                    patches.Add((route.x,route.z));
                    var key=(route.x,route.z,route.site);
                    roots.TryGetValue(key,out int sides);
                    roots[key]=sides|side;
                }
            }
            Include(first,1);
            Include(second,2);
            int here=0,there=0,total=0;
            var patch=new Knotbloom.Patch();
            foreach(var (x,z) in patches)
            {
                flora.Flowers(x,z,now,patch);
                if(!patch.Blooming(now)) continue;
                for(int i=0;i<patch.Flowers.Count;i++)
                {
                    if(!roots.Remove((x,z,patch.Flowers[i].site),out int sides) ||
                        patch.Sips(i)!=FoldrayFlight.SipsPerRoot) continue;
                    if((sides&1)!=0) here++;
                    if((sides&2)!=0) there++;
                    total++;
                }
            }
            // With two shelters each needs forty options and their union needs eighty.
            if(here<40) return $"Split food here    {here}/40 full Knotbloom roots";
            if(there<40) return $"Nearest shutter    {there}/40 full Knotbloom roots";
            return $"Both shutters    {total}/80 distinct full roots";
        }
    }

    // Six resting Foldrays and their brood. The gap runs to a reliable delivery,
    // including flying time. Sunrise alone does not promise food.
    internal sealed class HomePearls
    {
        internal static void DrawShutter(FoldrayNest nest,Matrix4x4 pose,bool open,int count=0)
        {
            nest.Draw(pose,count);
            // Pull clear of the overhanging stone before lifting the panel.
            if(open) pose*=Matrix4x4.Translate(new Vector3(0,.058f,.052f));
            var (mesh,finish)=HomeParts.Drawing(HomeParts.Part.Shutter);
            for(int i=0;i<finish.Length;i++)
                Graphics.RenderMesh(new RenderParams(finish[i]) { layer=Sightlines.Landscape },mesh,i,pose);
        }

        readonly FoldrayFamily family;
        internal int Count => family.pearls;
        internal HomePearls(FoldrayFamily family) => this.family=family;

        internal HomePearls(int count):this(new FoldrayFamily { pearls=count })
        {
            if(count<0 || count>FoldrayNest.Hollows) throw new ArgumentOutOfRangeException(nameof(count));
        }

        internal static double Balance(int pearls,double gap) =>
            gap>=0 ? pearls*FoldrayFamily.PearlJoules-gap*FoldrayFamily.RestWatts : double.NegativeInfinity;

        internal bool BroodPaused(double gap) => family.Remaining(gap,0)<0;

        internal string Preview(double gap)
        {
            double seconds=family.FeedGap(gap);
            string feed=seconds>=0 && double.IsFinite(seconds)
                ? seconds<60 ? "Feed in under a minute" : seconds<3600 ? $"Feed in {Math.Ceiling(seconds/60)} min" : $"Feed in {seconds/3600:0.#} h"
                : "No reliable feed";
            return $"{Count} {(Count==1?"pearl":"pearls")}    {feed}    {NextTake(gap)}";
        }

        string NextTake(double gap)
        {
            if(Count==0) return "No pearls left.";
            if(Count==1) return "Last pearl kept for retreat.";
            int left=Count-1;
            double balance=family.Remaining(gap,1);
            if(double.IsNegativeInfinity(balance)) return $"{left} left. Breeding will pause.";
            if(balance>=0) return $"{left} left. Enough until the next feed.";
            double hours=-balance/(FoldrayFamily.RestWatts*3600);
            string shortfall=hours<1 ? "Less than an hour" : hours<1.5 ? "About an hour" : $"About {hours:F0} hours";
            return $"{left} left. {shortfall} short. Breeding will pause.";
        }

        internal bool Take(ref int carried)
        {
            if(Count<=1 || carried<0 || carried==int.MaxValue) return false;
            family.pearls--;
            carried++;
            return true;
        }

        internal bool PutBack(ref int carried)
        {
            if(Count==FoldrayNest.Hollows || carried<=0) return false;
            family.pearls++;
            carried--;
            return true;
        }
    }

    internal sealed class PearlLight
    {
        internal double Seconds { get; private set; }
        internal bool Lit => Seconds>0;

        internal bool Ignite(ref int carried)
        {
            if(Lit || carried<=0) return false;
            carried--;
            Seconds=900;
            return true;
        }

        // A palm-sized version of the ground lamp, independent of the grid.
        internal static Matrix4x4 Pose(Vector3 at,Quaternion turn) =>
            Matrix4x4.TRS(at,turn*Quaternion.Euler(-90,0,0),Vector3.one*.32f);

        internal void Draw(Vector3 at,Quaternion turn,Light light)
        {
            var pose=Pose(at,turn);
            var (body,finish)=HomeParts.Drawing(HomeParts.Part.Lamp);
            for(int i=0;i<finish.Length;i++)
                Graphics.RenderMesh(new RenderParams(finish[i]) { layer=Sightlines.Landscape },body,i,pose);
            var (lens,glass)=HomeParts.Drawing(HomeParts.Part.Lens);
            Graphics.RenderMesh(new RenderParams(Lit?glass[0]:HomeParts.Finish[0]) { layer=Sightlines.Landscape },lens,0,pose);
            if(!light) return;
            light.enabled=Lit;
            if(!Lit) return;
            light.transform.position=at+turn*Vector3.up*.052f;
            light.type=LightType.Point;
            light.color=HomeParts.Warm;
            light.range=1.5f;
            light.intensity=.085f;
        }

        // Advance only by time played here. Never catch up from a timestamp.
        internal void Advance(double elapsed)
        {
            if(elapsed>0 && double.IsFinite(elapsed)) Seconds=Math.Max(0,Seconds-elapsed);
        }
    }
}
