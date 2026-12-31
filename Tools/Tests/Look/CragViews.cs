using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // The great rocks of Vesper on a trial square of today's land, on foot and from a
    // low pass, drawn as on his Mac: preset Low.
    public static partial class LookViews
    {
        static CragField Crags => game.weather.Islands.Crags;
        static double cragEast, cragNorth;

        static Vector3 CragAt(double east, double north, float up) => Place(east,north,OceanWorld.IntactHeight(east,north)+up);

        static IEnumerator CragPicture(string label,double east,double north,float up,double toEast,double toNorth,float toUp,float fov=62)
        {
            yield return Still(label,CragAt(east,north,up),CragAt(toEast,toNorth,toUp),Quaternion.Inverse(game.Rotation)*Vector3.up,fov);
            Debug.Log($"LOOK {label} rocks {string.Join(" ",Crags.Drawn)} triangles {Crags.Triangles}");
        }

        // The square kilometre near the first landing where the rule has most to say.
        static IEnumerator CragLand(bool low)
        {
            Helmet(false);
            game.enabled=false;
            if(low)
            {
                var chosen=FlightSettings.Parse(game.Settings.Write());
                chosen.Choose("Low");
                chosen.Revision++;
                game.Settings=chosen;
                PictureOptions.Forced=true;
                yield return Frames(3);
                PictureOptions.Forced=false;
            }
            typeof(Expedition).GetMethod("MoveSite",Instance).Invoke(game,new object[]{LandingSite.First});
            var site=LandingSite.Current;
            CragRule.Trial=(site.East,site.North,1e5f);
            double best=double.NegativeInfinity;
            var found=new List<Crag>();
            for(int j=-4;j<=4;j++) for(int i=-4;i<=4;i++)
            {
                found.Clear();
                int x=(int)Math.Floor(site.East/CragRule.Side)+4*i, z=(int)Math.Floor(site.North/CragRule.Side)+4*j;
                for(int b=0;b<4;b++) for(int a=0;a<4;a++) CragRule.Lay(x+a,z+b,found);
                int Of(CragShapes.Kind kind) => found.Count(c=>CragShapes.Forms[c.form].Kind==kind);
                int walls=Of(CragShapes.Kind.Wall), tors=Of(CragShapes.Kind.Tor), stones=Of(CragShapes.Kind.Boulder);
                double score=Math.Min(walls,30)+Math.Min(tors,40)+.2*Math.Min(stones,100)-.6*Math.Sqrt(i*i+j*j);
                if(score<=best) continue;
                (best,cragEast,cragNorth)=(score,(x+2)*(double)CragRule.Side,(z+2)*(double)CragRule.Side);
            }
            found.Clear();
            for(int b=-4;b<4;b++) for(int a=-4;a<4;a++) CragRule.Lay((int)(cragEast/CragRule.Side)+a,(int)(cragNorth/CragRule.Side)+b,found);
            Debug.Log($"LOOK crags on one square kilometre: {string.Join(", ",found.GroupBy(c=>CragShapes.Forms[c.form].Kind).Select(g=>$"{g.Key} {g.Count()}"))}, {found.Count(c=>c.High>1.8f)} higher than a person");
            CragRule.Trial=(site.East,site.North,1e5f);
            yield return CragStand(cragEast,cragNorth);
        }

        static IEnumerator CragStand(double east,double north)
        {
            float bed=Mathf.Max(0,OceanWorld.IntactHeight(east,north));
            game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,bed+30,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<900 && (i<160 || !Crags.Settled);i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
            if(!Crags.Settled) throw new InvalidOperationException("The great rocks never settled");
            game.weather.GetComponent<FloraField>().Refresh(true);
            yield return Frames(10);
        }

        // Where water has rolled most stones, within three kilometres of the landing.
        static bool CragShore(out double east,out double north)
        {
            var site=LandingSite.Current;
            var found=new List<Crag>();
            int most=0;
            (east,north)=(0,0);
            for(int j=-24;j<=24;j+=2) for(int i=-24;i<=24;i+=2)
            {
                found.Clear();
                CragRule.Lay((int)Math.Floor(site.East/CragRule.Side)+i,(int)Math.Floor(site.North/CragRule.Side)+j,found);
                var stones=found.Where(c=>CragShapes.Forms[c.form].Kind==CragShapes.Kind.Boulder).ToList();
                if(stones.Count<=most) continue;
                (most,east,north)=(stones.Count,stones[0].east,stones[0].north);
            }
            Debug.Log($"LOOK crags {most} boulders in the square at {east:F0},{north:F0}, ground {OceanWorld.IntactHeight(east,north):F1}, flow {ReliefMap.Sample(east,north,0).flow:F2}");
            return most>0;
        }

        // The rocks of a kind, the highest first.
        static List<Crag> CragsOf(CragShapes.Kind kind) => Crags.All().Where(c=>CragShapes.Forms[c.form].Kind==kind)
            .OrderByDescending(c=>c.High).ToList();

        // A high one that stands in company.
        static Crag CragBest(List<Crag> all) =>
            all.Take(40).OrderByDescending(c=>all.Count(o=>Math.Abs(o.east-c.east)+Math.Abs(o.north-c.north)<45)*c.High).First();

        [LookView("crags")]
        static IEnumerator CragViews(Vector3 spot,Vector3 light)
        {
            HideShip(true);
            yield return CragLand(true);
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var lot=new List<Crag>();
            for(int k=0;k<49;k++) CragRule.Lay((int)(cragEast/CragRule.Side)+k%7-3,(int)(cragNorth/CragRule.Side)+k/7-3,lot);
            Debug.Log($"LOOK crags one square takes {watch.Elapsed.TotalMilliseconds/49:F2} ms, sun {game.weather.daylight.transform.forward}");
            var sun=Quaternion.Inverse(Quaternion.Inverse(game.Rotation))*light;
            sun.y=0;
            sun.Normalize();
            var side=new Vector3(sun.z,0,-sun.x);
            // Walk round the best of each kind with the sun over one shoulder.
            foreach(var (name,kind) in new[]{("tor",CragShapes.Kind.Tor),("wall",CragShapes.Kind.Wall),("bed",CragShapes.Kind.Boulder)})
            {
                if(kind==CragShapes.Kind.Boulder && !CragShore(out cragEast,out cragNorth)) { Debug.Log("LOOK crags no water in reach"); continue; }
                if(kind==CragShapes.Kind.Boulder) yield return CragStand(cragEast,cragNorth);
                var all=CragsOf(kind);
                if(all.Count==0) { Debug.Log($"LOOK crags no {name}"); continue; }
                var best=CragBest(all);
                yield return CragStand(best.east,best.north);
                CragContact();
                var way=(sun+.8f*side).normalized;
                if(kind==CragShapes.Kind.Wall) { var front=(Vector3)Unity.Mathematics.math.rotate(best.turn,new Unity.Mathematics.float3(.5f,0,1)); way=front.normalized; }
                float far=kind==CragShapes.Kind.Boulder ? 7 : best.Reach+best.High*1.3f+5;
                yield return CragPicture($"crag-{name}",best.east+way.x*far,best.north+way.z*far,1.7f,best.east,best.north,.38f*best.High);
                yield return CragPicture($"crag-{name}-wide",best.east+way.x*far*3,best.north+way.z*far*3,1.7f,best.east,best.north,.3f*best.High);
                yield return CragPicture($"crag-{name}-pass",best.east+way.x*170,best.north+way.z*170,45,best.east,best.north,0);
            }
            HideShip(false);
            game.enabled=true;
        }

        // Solid where it is seen: rays from above onto the rocks around the ship.
        static void CragContact()
        {
            Physics.SyncTransforms();
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            int asked=0, met=0;
            foreach(var crag in Crags.All())
            {
                double dx=crag.east-game.Latitude*OceanWorld.Radius, dz=crag.north-game.SurfaceAngle*OceanWorld.Radius;
                if(dx*dx+dz*dz>40*40 || CragShapes.Forms[crag.form].Kind==CragShapes.Kind.Block) continue;
                asked++;
                var from=Place(crag.east,crag.north,crag.height+crag.High+6);
                if(Physics.Raycast(from,-up,out var hit,crag.High+6.5f) && hit.collider.name=="Fractured basalt") met++;
            }
            Debug.Log($"LOOK crags solid {met} of {asked} within 40 m, probe {OceanWorld.OverlapsRock(cragEast,cragNorth,60)}");
        }

        // HELIOPAUSE_SHARED=0 HELIOPAUSE_LOOK_SIZE=3456x2168 HELIOPAUSE_LOOK_VIEWS=crag-cost bash Tools/Tests/Look/render.sh . "$OUT/look"
        // The same view with and without the rocks in turns, on foot and in a low pass.
        [LookView("crag-cost")]
        static IEnumerator CragCost(Vector3 spot,Vector3 light)
        {
            HideShip(true);
            yield return CragLand(true);
            // Close to the highest group, where rocks in full shape fill the view.
            var best=CragBest(CragsOf(CragShapes.Kind.Tor));
            (cragEast,cragNorth)=(best.east+best.Reach+best.High*1.3f+5,best.north);
            yield return CragStand(cragEast,cragNorth);
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            game.enabled=false;
            var pipeline=(UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            foreach(var (name,high) in new[]{("foot",1.7f),("flight",45f)})
            {
                // Look the way that shows most rocks.
                var from=CragAt(cragEast,cragNorth,high);
                int most=-1;
                float turn=0;
                for(int k=0;k<12;k++)
                {
                    game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(Quaternion.AngleAxis(30*k,up)*Vector3.ProjectOnPlane(Vector3.forward,up)-.06f*up,up));
                    yield return Frames(2);
                    int seen=Crags.Drawn[0]+Crags.Drawn[1]+Crags.Drawn[2];
                    if(seen>most) (most,turn)=(seen,30*k);
                }
                game.eyes.transform.rotation=Quaternion.LookRotation(Quaternion.AngleAxis(turn,up)*Vector3.ProjectOnPlane(Vector3.forward,up)-.06f*up,up);
                yield return Frames(120);
                var frame=new FrameTiming[1];
                var gpu=new[]{new List<double>(),new List<double>()};
                for(int block=0;block<12;block++)
                {
                    int arm=block%4 is 1 or 2 ? 1 : 0;
                    Crags.Shown=arm==1;
                    for(int i=0;i<60;i++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        yield return Frames(1);
                        if(i>=12 && FrameTimingManager.GetLatestTimings(1,frame)>0 && frame[0].gpuFrameTime>0) gpu[arm].Add(frame[0].gpuFrameTime);
                    }
                }
                Crags.Shown=true;
                yield return Frames(4);
                Save("crag-cost-"+name);
                foreach(var samples in gpu) { if(samples.Count==0) throw new InvalidOperationException("Missing GPU timings"); samples.Sort(); }
                double bare=gpu[0][gpu[0].Count/2], full=gpu[1][gpu[1].Count/2];
                Debug.Log(FormattableString.Invariant($"LOOK crag-cost {name} {game.eyes.pixelWidth}x{game.eyes.pixelHeight} scale {pipeline.renderScale} rocks {string.Join(" ",Crags.Drawn)} triangles {Crags.Triangles} GPU median without {bare:F3} ms with {full:F3} ms added {full-bare:F3} ms samples {gpu[0].Count}/{gpu[1].Count}"));
            }
            HideShip(false);
            game.enabled=true;
        }
    }
}
