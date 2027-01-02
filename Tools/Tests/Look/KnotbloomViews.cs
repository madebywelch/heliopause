using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    // Knotbloom (FloraKnotbloom.cs) in a real meadow at dusk. It grows nowhere in the
    // game yet, so this view clears one sedge in five and puts the flower there.
    // KNOT_SEEDS picks the meadow, KNOT_SUN how high the sun stands.
    public static partial class LookViews
    {
        [LookView("knotbloom")]
        static IEnumerator KnotbloomStills(Vector3 spot,Vector3 light) => KnotbloomDusk(false);

        // Back away through both changes of mesh, a metre at a time.
        [LookView("knotbloom-walk")]
        static IEnumerator KnotbloomWalk(Vector3 spot,Vector3 light) => KnotbloomDusk(true);

        static IEnumerator KnotbloomDusk(bool walk)
        {
            deadline+=600;
            Helmet(false);
            game.Pack.Stow();
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            RunChecks.Planting t=null;
            foreach(int seed in Array.ConvertAll((Environment.GetEnvironmentVariable("KNOT_SEEDS")??"722").Split(','),int.Parse))
            {
                foreach(var step in RunChecks.Plant(game,seed,4,true,x=>t=x)) yield return step;
                if(t.fault!=null) { Debug.Log($"LOOK knotbloom seed {seed}: {t.fault}"); continue; }
                yield return KnotMeadow(t,seed,walk);
            }
        }

        static IEnumerator KnotMeadow(RunChecks.Planting t,int seed,bool walk)
        {
            var field=t.plants;
            double e0=t.east,n0=t.north;
            double lat=e0/OceanWorld.Radius,lon=n0/OceanWorld.Radius;
            OceanWorld.TryFloor(e0,n0,out float level);
            Vector3 Sun() => SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time).Direction;
            float wanted=float.Parse(Environment.GetEnvironmentVariable("KNOT_SUN")??".25",System.Globalization.CultureInfo.InvariantCulture);
            // On to the evening: the sun sinks and stands this high.
            double jump=0;
            for(double d=0;d<SolarSystem.DayOf(0)*1.2;d+=300)
            {
                float a=SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+d).Direction.y;
                float b=SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+d+300).Direction.y;
                if(b<a && a>=wanted && b<wanted) { jump=d; break; }
            }
            BinarySystem.Advance(jump);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var day=WorldClimate.DayAt(0,lat,lon,level,BinarySystem.Time);
            Debug.Log(FormattableString.Invariant($"LOOK knotbloom seed {seed}: jump {jump:F0} s, sun {Sun()}, {day.Now:F1} C of {day.Low:F1} to {day.High:F1}, herd {t.Herd()}"));
            IEnumerator Run(int frames)
            {
                for(int i=0;i<frames || ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(false);
                    game.Fauna.Tick(1f/60);
                    yield return Frames(1);
                }
            }
            t.Stand(true);
            yield return Run(60);

            // One sedge in five makes room, more where they drift together.
            var found=new Dictionary<(int,int,int),CrewPlants.Change>();
            for(int i=-46;i<=46;i++)
            for(int j=-46;j<=46;j++)
                if(field.AimSedge(e0+.35*i,n0+.35*j,out var c,out _) && c.size>0) found[c.Bed]=c;
            var north=Sun(); north.y=0;
            float[] angles={120};
            var random=new System.Random(seed);
            var swapped=new List<(double e,double n,float size)>();
            found.Remove(t.Plug.Bed);
            swapped.Add((e0,n0,1));
            foreach(var (bed,c) in found)
            {
                FloraField.SedgePoint(bed,out double e,out double n);
                double far=Math.Sqrt((e-e0)*(e-e0)+(n-n0)*(n-n0));
                float drift=Mathf.PerlinNoise((float)(e-e0)*.42f+60,(float)(n-n0)*.42f+60);
                float chance=far<.9 ? .5f : Mathf.Lerp(.02f,.55f,Mathf.InverseLerp(.36f,.68f,drift));
                bool bar=false;
                foreach(float angle in angles)
                {
                    var look=Quaternion.AngleAxis(angle,Vector3.up)*north.normalized;
                    var d=new Vector3((float)(e-e0),0,(float)(n-n0));
                    float f=Vector3.Dot(d,look),b=(d-look*f).magnitude;
                    bar|=f<.10f && f>-1.1f && b<.30f || f>=.1f && f<.5f && b<.12f;
                }
                if(random.NextDouble()>chance && !bar) continue;
                var gone=c;
                gone.bedX+=4000; gone.carrier=-1; gone.time=game.EcologyTime;
                field.PutSedge(gone);
                if(!bar) swapped.Add((e,n,c.size));
            }
            var own=t.Plug; own.bedX+=4000; field.PutSedge(own);
            Debug.Log($"LOOK knotbloom {found.Count} sedges, {swapped.Count} swapped");
            field.Refresh(true);
            // Forget the moves once the turf has grown without them, or bare soil shows where they stood.
            field.sedges.Clear();
            field.sedgeBeds.Clear();
            yield return Run(40);

            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var forms=new Mesh[Knotbloom.OrdinaryForms,3];
            for(int f=0;f<Knotbloom.OrdinaryForms;f++)
            for(int lod=0;lod<3;lod++)
            {
                var mesh=forms[f,lod]=Knotbloom.Build(f,lod);
                Debug.Log($"LOOK knotbloom form {f} lod {lod}: {mesh.triangles.Length/3} triangles, {mesh.vertexCount} vertices");
            }
            var plants=new List<(Matrix4x4 pose,int form,float season,float range)>();
            void Put(double e,double n,int form,float scale,float season)
            {
                var turn=Quaternion.FromToRotation(Vector3.up,up)*Quaternion.Euler(0,360*(float)random.NextDouble(),0);
                plants.Add((Matrix4x4.TRS(t.At(e,n,0)-up*(Knotbloom.Soil*scale),turn,Vector3.one*scale),form,season,Mathf.Lerp(19,41,(float)random.NextDouble())));
            }
            foreach(var (e,n,size) in swapped)
            {
                bool hero=plants.Count==0;
                Put(e,n,hero ? 0 : random.Next(Knotbloom.OrdinaryForms),hero ? 1.08f : .78f+.34f*(float)random.NextDouble(),
                    hero ? .5f : Mathf.Lerp(.25f,.72f,(float)random.NextDouble()));
            }
            var skin=new RenderParams(field.leaves){receiveShadows=true,shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On,
                worldBounds=new Bounds(Vector3.zero,Vector3.one*400)};
            float opening=1,leaves=1;
            // Same changes of mesh and the same far edge as Sprout has for sedge.
            void Bloom()
            {
                var cover=new Vector4[1]; var life=new Vector4[1]; var pose=new Matrix4x4[1];
                foreach(var p in plants)
                {
                    float d=Vector3.Distance(p.pose.GetPosition(),game.eyes.transform.position);
                    float coverage=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.75f,1,d/p.range));
                    if(coverage<=0) continue;
                    int lod=d<8*1.1f ? 0 : 1;
                    float edge=lod==0 ? 8 : 17,mix=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.86f*edge,1.1f*edge,d));
                    for(int k=0;k<2;k++)
                    {
                        float weight=coverage*(k==0 ? 1-mix : mix);
                        if(weight<=0) continue;
                        cover[0]=new Vector4(lod+k==1 ? -weight : weight,0,0,0);
                        life[0]=Knotbloom.Life(p.season,0,opening,leaves);
                        pose[0]=p.pose;
                        var props=new MaterialPropertyBlock();
                        props.SetVectorArray("_PlantCoverage",cover);
                        props.SetVectorArray("_PlantLife",life);
                        skin.matProps=props;
                        Graphics.RenderMeshInstanced(skin,forms[p.form,lod+k],0,pose);
                    }
                }
            }
            IEnumerator Show(int frames)
            {
                for(int i=0;i<frames || ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(false);
                    game.Fauna.Tick(1f/60);
                    Bloom();
                    yield return Frames(1);
                }
            }
            var flatSun=Vector3.ProjectOnPlane(Quaternion.Inverse(game.Rotation)*Sun(),up).normalized;
            var ahead=Quaternion.AngleAxis(120,up)*flatSun;
            var side=Vector3.Cross(up,ahead);
            var bloom=plants[0].pose.MultiplyPoint3x4(Knotbloom.Heads(0)[0].centre);
            Vector3 By(float f,float r,float u) => bloom+ahead*f+side*r+up*u;
            IEnumerator Take(string label,Vector3 eye,Vector3 mark,float fov,int frames)
            {
                game.eyes.nearClipPlane=.02f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark-eye,up));
                game.eyes.fieldOfView=fov;
                yield return Show(frames);
                Save($"knotbloom-{label}");
            }
            if(walk)
            {
                // The picture narrows as the eye withdraws, so a flower keeps its size.
                for(float d=6;d<=20;d+=1)
                    yield return Take(FormattableString.Invariant($"walk-{d:00.00}"),By(-d,0,.22f*d),By(0,0,-.04f),2*Mathf.Atan(.45f/d)*Mathf.Rad2Deg,d==6 ? 50 : 4);
                yield break;
            }
            yield return Take("close",By(-.20f,.012f,.030f),By(0,.022f,.006f),38,50);
            yield return Take("low",By(-.36f,.03f,.075f),By(.05f,.03f,.005f),42,15);
            yield return Take("stand",By(-2.6f,0,1.35f),By(3,0,.1f),58,15);
            yield return Take("ten",By(-10,0,1.5f),By(0,0,0),58,15);
            yield return Take("far",By(-30,0,1.5f),By(0,0,0),58,15);
            opening=.5f;
            yield return Take("half",By(-.36f,.03f,.075f),By(.05f,.03f,.005f),42,15);
            opening=0;
            yield return Take("shut",By(-.36f,.03f,.075f),By(.05f,.03f,.005f),42,15);
            yield return Take("shut-ten",By(-10,0,1.5f),By(0,0,0),58,15);
            opening=1;
            // One plant through its season, from bud to seed, then after frost.
            var hero0=plants[0];
            foreach(float season in new[]{.02f,.25f,.75f,1f})
            {
                plants[0]=(hero0.pose,hero0.form,season,hero0.range);
                yield return Take($"season-{season*100:000}",By(-.36f,.03f,.075f),By(.05f,.0f,-.055f),46,12);
            }
            leaves=0;
            yield return Take("frost",By(-.36f,.03f,.075f),By(.05f,.0f,-.055f),46,12);
        }
    }
}
