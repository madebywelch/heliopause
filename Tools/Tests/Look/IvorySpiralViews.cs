using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The wild ivory spiral where the game itself puts it, at dusk. Searches
        // damp meadow outwards from a herd (KNOT_SEEDS) and logs how many of the
        // visited hollows hold one.
        [LookView("ivory-spiral")]
        static IEnumerator IvorySpiral(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            Helmet(false);
            game.Pack.Stow();
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            RunChecks.Planting t=null;
            int seed=int.Parse(Environment.GetEnvironmentVariable("KNOT_SEEDS")??"722");
            foreach(var step in RunChecks.Plant(game,seed,4,true,x=>t=x)) yield return step;
            if(t.fault!=null) throw new InvalidOperationException(t.fault);
            var field=t.plants;
            for(int lod=0;lod<3;lod++)
            {
                var mesh=Knotbloom.Build(Knotbloom.Ivory,lod);
                Debug.Log($"LOOK ivory lod {lod}: {mesh.triangles.Length/3} triangles");
                UnityEngine.Object.Destroy(mesh);
            }

            var hollows=new List<(double e,double n)>();
            var clock=System.Diagnostics.Stopwatch.StartNew();
            int damp=0,looked=0;
            for(int i=0;i<60000 && hollows.Count<24 && clock.Elapsed.TotalSeconds<40;i++)
            {
                double r=9*Math.Sqrt(i),e=t.east+r*Math.Cos(i*2.39996),n=t.north+r*Math.Sin(i*2.39996);
                looked++;
                if(i%500==0) yield return null;
                float y=OceanWorld.IntactHeight(e,n);
                var h=Habitat.Sample(0,e,n,y,Vector3.up);
                if(h.BiomeName!="Meadow" || h.Moisture<.80f || h.Soil<=.4f || h.Abundance(0)>=.30f || h.Zone.Celsius<=3) continue;
                damp++;
                if(!FloraField.Channel(e,n,y,out _) || hollows.Exists(o=>Math.Abs(o.e-e)<40 && Math.Abs(o.n-n)<40)) continue;
                hollows.Add((e,n));
            }
            Debug.Log($"LOOK ivory {looked} points looked at, {damp} damp meadow, {hollows.Count} hollows");

            Vector3 Sun() => SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time).Direction;
            IEnumerator Run(int frames)
            {
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(false);
                    yield return Frames(1);
                }
            }
            Knotbloom.Flower best=default;
            int holding=0,visited=0,spirals=0,ordinary=0;
            foreach(var (e,n) in hollows)
            {
                OceanWorld.TryLand(e,n,out float deck,out _);
                game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,deck+1.4f,Vector3.zero);
                (t.east,t.north,t.feetEast,t.feetNorth)=(e,n,e+3,n);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                t.Stand(false);
                yield return Run(50);
                visited++;
                // On to the evening here: the sun sinks and stands just over the land.
                for(double d=0;d<SolarSystem.DayOf(0)*1.2;d+=120)
                {
                    float At(double time) => SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,time).Direction.y;
                    if(At(BinarySystem.Time+d)<.13f || At(BinarySystem.Time+d+120)>=.13f) continue;
                    BinarySystem.Advance(d);
                    break;
                }
                yield return Run(30);
                int here=0;
                foreach(var f in field.Blooms(BinarySystem.Time))
                {
                    if(f.form!=Knotbloom.Ivory) { ordinary++; continue; }
                    here++;
                    if(f.scale>best.scale) best=f;
                }
                spirals+=here;
                if(here>0) holding++;
                Debug.Log(FormattableString.Invariant($"LOOK ivory hollow {visited} at {e:F0},{n:F0}: {here} spirals"));
                if(holding>=3) break;
            }
            Debug.Log($"LOOK ivory {holding} of {visited} hollows hold one, {spirals} spirals among {ordinary} ordinary flowers");
            if(best.family==0) throw new InvalidOperationException("No hollow holds an ivory spiral");

            OceanWorld.TryLand(best.east,best.north,out float floor,out _);
            game.Local.ManualEntry(best.east/OceanWorld.Radius,best.north/OceanWorld.Radius,floor+1.4f,Vector3.zero);
            (t.east,t.north,t.feetEast,t.feetNorth)=(best.east,best.north,best.east+3,best.north);
            t.Stand(false);
            yield return Run(60);
            HideShip(true);
            var inv=Quaternion.Inverse(game.Rotation);
            var up=inv*Vector3.up;
            var root=t.At(best.east,best.north,0);
            var sun=Vector3.ProjectOnPlane(inv*Sun(),up).normalized;
            // Look on the face of the curl from the side the evening sun lights.
            var face=Vector3.ProjectOnPlane(inv*(best.rotation*Vector3.forward),up).normalized;
            if(Vector3.Dot(face,sun)<0) face=-face;
            var edge=Vector3.Cross(up,face);
            Debug.Log(FormattableString.Invariant($"LOOK ivory spiral at {best.east:F1},{best.north:F1} scale {best.scale:F2}, sun {Sun().y:F2}, landing {(best.rotation*Knotbloom.Heads(best.form)[0].centre).y*best.scale-Knotbloom.Soil*best.scale:F2} m over the soil"));
            IEnumerator Take(string label,Vector3 from,float high,float aim,float fov)
            {
                game.eyes.nearClipPlane=.05f;
                game.eyes.fieldOfView=fov;
                var target=root+up*aim;
                var eye=root+from;
                int fewest=int.MaxValue;
                // Walk around the flower at the same range until the petals
                // and stem are clear of foreground fronds.
                for(int i=0;i<12;i++)
                {
                    float angle=((i+1)/2)*(i%2==0?-30:30);
                    var offset=game.Rotation*(Quaternion.AngleAxis(angle,up)*from);
                    var at=t.At(best.east+offset.x,best.north+offset.z,high);
                    game.eyes.transform.SetPositionAndRotation(at,Quaternion.LookRotation(target-at,up));
                    if(from.magnitude<=10) { eye=at; break; }
                    yield return Run(2);
                    field.Refresh(true);
                    int blocked=0;
                    for(int j=0;j<5;j++)
                    {
                        var way=root+up*((.3f+.16f*j)*best.scale)-at;
                        if(field.Identify(new Ray(at,way.normalized),way.magnitude-.25f,out _,out _,out _)) blocked++;
                    }
                    if(blocked<fewest) (eye,fewest)=(at,blocked);
                    if(blocked==0) break;
                }
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
                yield return Run(40);
                Save("ivory-"+label);
            }
            yield return Take("meet",face*2.3f+edge*.5f,1.55f,.72f,58);
            yield return Take("face",face*1.5f,.85f,.55f,46);
            yield return Take("side",edge*1.9f+face*.3f,1.3f,.55f,46);
            yield return Take("twelve",face*12f+edge*2,1.65f,.6f,40);
            yield return Take("far",face*25f+edge*3,1.65f,.6f,30);
            HideShip(false);
        }
    }
}
