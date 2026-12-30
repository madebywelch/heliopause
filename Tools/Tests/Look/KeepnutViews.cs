using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    // The wild view uses the field alone. The gallery and walk pose all ages.
    public static partial class LookViews
    {
        [LookView("keepnut-wild")]
        static IEnumerator KeepnutWild(Vector3 spot,Vector3 light) => WildEdge(false);

        [LookView("keepnut-home")]
        static IEnumerator KeepnutHome(Vector3 spot,Vector3 light) => WildEdge(false,true);

        [LookView("keepnut-cost")]
        static IEnumerator KeepnutCost(Vector3 spot,Vector3 light) => WildEdge(true);

        static IEnumerator WildEdge(bool timing,bool home=false)
        {
            bool previous=KeepnutPair.Arrived;
            KeepnutPair.Arrived=true;
            try { yield return KeepnutEdge(false,true,timing,home); }
            finally { KeepnutPair.Arrived=previous; }
        }

        [LookView("keepnut")]
        static IEnumerator KeepnutStills(Vector3 spot,Vector3 light) => KeepnutEdge(false);

        // Away from one shrub through both changes of mesh. It keeps its size in the
        // picture, so whatever jumps between two of them is the mesh.
        [LookView("keepnut-walk")]
        static IEnumerator KeepnutWalk(Vector3 spot,Vector3 light) => KeepnutEdge(true);

        static IEnumerator KeepnutEdge(bool walk,bool wild=false,bool timing=false,bool home=false)
        {
            deadline+=600;
            Helmet(false);
            HideShip(true);
            game.enabled=false;
            var field=game.weather.GetComponent<FloraField>();
            var ground=Internal<RootGround>(typeof(FloraField),"Ground");
            Habitat Sample(double x,double z) => ground(x,z,0,out float y,out var normal) ? Habitat.Sample(x,z,y,normal) : default;
            // A dense wood with open ground beside it, on a map of 20 m squares.
            const int Half=70;
            typeof(Expedition).GetMethod("MoveSite",Instance).Invoke(game,new object[]{LandingSite.First});
            var site=LandingSite.Current;
            var wood=new float[2*Half+1,2*Half+1];
            var damp=new float[2*Half+1,2*Half+1];
            for(int i=0;i<=2*Half;i++)
            for(int j=0;j<=2*Half;j++)
            {
                double x=site.East+20*(i-Half),z=site.North+20*(j-Half);
                float h=OceanWorld.Height(x,z);
                var normal=new Vector3(OceanWorld.Height(x-4,z)-OceanWorld.Height(x+4,z),8,OceanWorld.Height(x,z-4)-OceanWorld.Height(x,z+4)).normalized;
                var life=Habitat.Sample(x,z,h,normal);
                wood[i,j]=h>3 && normal.y>.95f && life.Suitable(0) ? life.Abundance(0) : 0;
                damp[i,j]=h>3 && normal.y>.95f ? life.Soil : 0;
            }
            double east=0,north=0;
            float best=0;
            for(int i=3;i<=2*Half-3;i++)
            for(int j=3;j<=2*Half-3;j++)
            {
                if(damp[i,j]<.45f) continue;
                foreach(var (a,b) in new[]{(1,0),(-1,0),(0,1),(0,-1)})
                {
                    float score=0;
                    for(int k=1;k<=3;k++) for(int m=-1;m<=1;m++)
                        score+=wood[i+a*k+b*m,j+b*k+a*m]-(k==3 ? 0 : .6f*wood[i-a*k+b*m,j-b*k+a*m]);
                    if(score>best) (east,north,best)=(site.East+20*(i-Half),site.North+20*(j-Half),score);
                }
            }
            if(best==0) throw new InvalidOperationException("No edge of a wood near the first Vesper site.");
            game.StopTurn(Quaternion.identity);
            game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,OceanWorld.Height(east,north)+12,Vector3.zero);
            if(wild)
            {
                double start=LifeClock.Year(0,LifeClock.Now);
                BinarySystem.Advance((Math.Ceiling(start)+.68-start)*LifeClock.YearSeconds);
            }
            // On to the forenoon, with the sun half way up.
            Vector3 Sun() => SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time).Direction;
            for(double d=0;d<SolarSystem.DayOf(0)*1.2;d+=600)
            {
                float a=SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+d).Direction.y;
                float b=SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+d+600).Direction.y;
                if(b>a && a<=.5f && b>.5f) { BinarySystem.Advance(d); break; }
            }
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            game.eyes.transform.position=Place(east,north,Sample(east,north).Ground+1.7f);
            for(int i=0;i<200;i++) { game.weather.Simulate(game,1f/60); field.Refresh(false); yield return Frames(1); }
            field.Refresh(true);

            double e0=game.Latitude*OceanWorld.Radius,n0=game.SurfaceAngle*OceanWorld.Radius;
            var inverse=Quaternion.Inverse(game.Rotation);
            var up=inverse*Vector3.up;
            Vector2 Plan(Vector3 p) { var q=game.Rotation*p; return new Vector2((float)(q.x+e0-east),(float)(q.z+n0-north)); }
            Vector3 At(Vector2 p,float lift=0) => Place(east+p.x,north+p.y,Sample(east+p.x,north+p.y).Ground+lift);
            var trees=UnityEngine.Object.FindObjectsByType<FloraTrunk>().Where(t=>t.field==field && t.shape.enabled)
                .Select(t=>Plan(t.transform.position)).Where(p=>p.magnitude<60).ToArray();
            var ferns=field.Portraits(1,game.Rotation*game.eyes.transform.position,60).Select(f=>new Vector2((float)(f.at.x+e0-east),(float)(f.at.z+n0-north))).ToArray();
            var sun=Sun();
            var flat=new Vector2(sun.x,sun.z).normalized;
            Debug.Log(FormattableString.Invariant($"LOOK keepnut edge {east:F0},{north:F0} score {best:F1}, {trees.Length} trees, {ferns.Length} ferns, sun {sun}"));
            if(trees.Length==0) throw new InvalidOperationException("No standing trees at the edge.");

            // The hero stands six metres before a tree and is seen from the open, lit from the side.
            float Clear(Vector2 p,Vector2[] others) => others.Length==0 ? 99 : others.Min(o=>(o-p).magnitude);
            var random=new System.Random(5);
            // Distance of the nearest one to the line of sight from the first pictures.
            float Bar(Vector2 p,Vector2 o,Vector2[] others) => others.Where(t=>Vector2.Dot(t-p,o) is >1 and <13)
                .Select(t=>Mathf.Abs((t-p).x*o.y-(t-p).y*o.x)).DefaultIfEmpty(9).Min();
            Vector2 hero=default,look=default;
            float top=-99;
            foreach(var tree in trees)
            for(int k=0;k<16;k++)
            {
                var o=new Vector2(Mathf.Cos(k*Mathf.PI/8),Mathf.Sin(k*Mathf.PI/8));
                var p=tree+o*6.2f;
                if(Clear(p,trees)<4.5f) continue;
                float score=-Mathf.Abs(Vector2.Dot(o,flat)-.45f)*3+Mathf.Min(1.5f,Clear(p,ferns))+Mathf.Min(8,Clear(p+o*7,trees))*.4f
                    +.25f*trees.Count(t=>Vector2.Dot((t-p).normalized,-o)>.8f)-.02f*p.magnitude+1.6f*Mathf.Min(3.5f,Bar(p,o,trees))+1.2f*Mathf.Min(1.6f,Bar(p,o,ferns));
                if(score>top) (top,hero,look)=(score,p,-o);
            }
            var side=new Vector2(look.y,-look.x);
            if(wild)
            {
                field.CheckKeepnutSites();
                var subjects=field.Portraits(1,game.Rotation*game.eyes.transform.position,110)
                    .Where(f=>f.name=="Keepnut").ToArray();
                if(subjects.Length==0) throw new InvalidOperationException("No mature Keepnut in view");
                top=float.NegativeInfinity;
                foreach(var subject in subjects)
                for(int k=0;k<16;k++)
                {
                    var p=new Vector2((float)(subject.at.x+e0-east),(float)(subject.at.z+n0-north));
                    var o=new Vector2(Mathf.Cos(k*Mathf.PI/8),Mathf.Sin(k*Mathf.PI/8));
                    float score=subject.tall*3-Mathf.Abs(Vector2.Dot(o,flat)-.55f)*3+
                        Mathf.Min(5,Bar(p,o,trees))+Mathf.Min(2,Bar(p,o,ferns))-.05f*p.magnitude;
                    if(score>top) (top,hero,look)=(score,p,-o);
                }
                Vector3 eye,target;
                if(home)
                {
                    // Sample rejects rocky ground under the camera and returns zero there.
                    var bed=field.CheckKeepnutMove(east+hero.x,north+hero.y);
                    eye=Place(bed.e-look.x*1.6,bed.n-look.y*1.6,bed.ground+1.55f);
                    target=Place(bed.e,bed.n,bed.ground+.42f);
                }
                else
                {
                    eye=At(hero-look*4.5f,1.55f);
                    target=At(hero,1.18f);
                }
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
                game.eyes.fieldOfView=46;
                for(int i=0;i<60 || ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(true);
                    yield return Frames(1);
                }
                if(!timing) Save(home?"keepnut-home":"keepnut-wild");
                else
                {
                    var frame=new FrameTiming[1];
                    foreach(bool enabled in new[]{false,true,true,false})
                    {
                        field.SwitchKeepnuts(enabled);
                        var samples=new List<double>();
                        for(int i=-30;i<100;i++)
                        {
                            game.weather.Simulate(game,1e-6f);
                            field.Refresh(true);
                            FrameTimingManager.CaptureFrameTimings();
                            yield return Frames(1);
                            if(i>=0 && FrameTimingManager.GetLatestTimings(1,frame)>0 && frame[0].gpuFrameTime>0)
                                samples.Add(frame[0].gpuFrameTime);
                        }
                        if(samples.Count<80) throw new InvalidOperationException("Missing GPU frame times");
                        samples.Sort();
                        Debug.Log($"LOOK keepnut enabled {enabled} fern layer {field.Count(1)} GPU ms median {samples[samples.Count/2]:F3} p95 {samples[samples.Count*95/100]:F3}");
                    }
                }
                game.enabled=true;
                yield break;
            }
            var forms=new Mesh[Keepnut.Forms,Keepnut.Ages,3];
            for(int f=0;f<Keepnut.Forms;f++) for(int a=0;a<Keepnut.Ages;a++) for(int l=0;l<3;l++)
            {
                var mesh=forms[f,a,l]=Keepnut.Build(f,a,l);
                Debug.Log($"LOOK keepnut form {f} age {a} lod {l}: {mesh.triangles.Length/3} triangles, {mesh.vertexCount} vertices, {mesh.bounds.size}");
            }
            var plants=new List<(Matrix4x4 pose,Vector2 at,int form,int age)>();
            void Put(Vector2 p,int form,int age,float scale,float yaw) =>
                plants.Add((Matrix4x4.TRS(At(p)-up*(Keepnut.Soil*scale),Quaternion.FromToRotation(Vector3.up,up)*Quaternion.Euler(0,yaw,0),Vector3.one*scale),p,form,age));
            Put(hero,0,2,1,40);
            // A knee-high one and a half grown one beside it, then groups along the edge.
            var young=hero+side*2.3f-look*1.1f;
            Put(young,0,0,1.05f,0);
            Put(hero-side*3.4f+look*1.6f,1,1,1,100);
            if(!walk) for(int i=0;i<9000 && plants.Count<70;i++)
            {
                var p=new Vector2(110*(float)random.NextDouble()-55,110*(float)random.NextDouble()-55);
                float near=Clear(p,trees);
                bool view=Vector2.Dot(p-hero,look)<0 && Mathf.Abs(Vector2.Dot(p-hero,side))<4;
                if(near<4.5f || near>13 || view || trees.Count(t=>(t-p).magnitude<12)>3 || plants.Any(q=>(q.at-p).magnitude<2.6f)) continue;
                double roll=random.NextDouble();
                Put(p,random.Next(Keepnut.Forms),roll<.25 ? 0 : roll<.5 ? 1 : 2,.85f+.27f*(float)random.NextDouble(),360*(float)random.NextDouble());
            }
            Debug.Log($"LOOK keepnut {plants.Count} shrubs");
            var skin=new RenderParams(field.leaves){receiveShadows=true,worldBounds=new Bounds(Vector3.zero,Vector3.one*900)};
            float year=.72f;
            const float near0=18,mid0=50,far0=160;
            void Grow()
            {
                var cover=new Vector4[1]; var life=new Vector4[]{Keepnut.Life(year,1,0)}; var pose=new Matrix4x4[1];
                foreach(var p in plants)
                {
                    float d=Vector3.Distance(p.pose.GetPosition(),game.eyes.transform.position);
                    float coverage=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.75f,1,d/far0));
                    if(coverage<=0) continue;
                    int lod=d<near0*1.1f ? 0 : 1;
                    float edge=lod==0 ? near0 : mid0,mix=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.86f*edge,1.1f*edge,d));
                    for(int k=0;k<2;k++)
                    {
                        float weight=coverage*(k==0 ? 1-mix : mix);
                        if(weight<=0) continue;
                        cover[0]=new Vector4(lod+k==1 ? -weight : weight,0,0,0);
                        pose[0]=p.pose;
                        var props=new MaterialPropertyBlock();
                        props.SetVectorArray("_PlantCoverage",cover);
                        props.SetVectorArray("_PlantLife",life);
                        skin.matProps=props;
                        skin.shadowCastingMode=lod+k==2 ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
                        Graphics.RenderMeshInstanced(skin,forms[p.form,p.age,lod+k],0,pose);
                    }
                }
            }
            IEnumerator Take(string label,Vector3 eye,Vector3 mark,float fov,int frames=40)
            {
                game.eyes.nearClipPlane=.03f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark-eye,up));
                game.eyes.fieldOfView=fov;
                for(int i=0;i<frames || ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(false);
                    Grow();
                    yield return Frames(1);
                }
                Save("keepnut-"+label);
            }
            Vector3 By(float f,float r,float u) => At(hero+look*f+side*r)+up*u;
            // Low flight looks at a shrub that no crown hides, from where most others are in the open too.
            Vector2 seen=hero,from=-look;
            float open=-99;
            foreach(var p in plants)
            for(int k=0;k<16;k++)
            {
                var o=new Vector2(Mathf.Cos(k*Mathf.PI/8),Mathf.Sin(k*Mathf.PI/8));
                if(p.age!=Keepnut.Grown || p.at.magnitude>38) continue;
                float score=trees.Where(t=>Vector2.Dot(t-p.at,o) is >0 and <34).Select(t=>Mathf.Abs((t-p.at).x*o.y-(t-p.at).y*o.x)).DefaultIfEmpty(9).Min();
                score=Mathf.Min(score,7)+.5f*plants.Count(q=>q.age>0 && (q.at-p.at).magnitude<14)+Vector2.Dot(o,flat);
                if(score>open) (open,seen,from)=(score,p.at,o);
            }
            Vector3 Over(float back,float lift)
            {
                var p=seen+from*back;
                return Place(east+p.x,north+p.y,Mathf.Max(Sample(east+p.x,north+p.y).Ground,Sample(east+seen.x,north+seen.y).Ground)+lift);
            }
            if(walk)
            {
                // High over the wood, for a bough before the eye hides every step.
                var hung=plants[0];
                hung.pose=Matrix4x4.Translate(up*60)*hung.pose;
                plants.Clear();
                plants.Add(hung);
                var stage=At(hero)+up*61.3f;
                foreach(float d in new[]{14f,16,18,20,22,32,42,46,50,54,58,60})
                    yield return Take(FormattableString.Invariant($"walk-{d:00}"),stage+(inverse*new Vector3(-look.x,0,-look.y)+up*.25f).normalized*d,stage,2*Mathf.Atan(2.1f/d)*Mathf.Rad2Deg,6);
                game.enabled=true;
                yield break;
            }
            yield return Take("near",By(-4.4f,.3f,1.55f),By(0,-.1f,1.25f),46,70);
            // The best pair of nuts from where a hand would be.
            var mesh0=forms[0,2,0];
            var uv=new List<Vector4>(); mesh0.GetUVs(0,uv);
            var points=mesh0.vertices;
            var eye0=By(-4.4f,.3f,1.55f);
            var nuts=Enumerable.Range(0,points.Length).Where(i=>uv[i].y>=14).Select(i=>plants[0].pose.MultiplyPoint3x4(points[i]))
                .Where(p=>Mathf.Abs(Vector3.Dot(p-At(hero),up)-1.5f)<.5f).OrderBy(p=>(p-eye0).magnitude).First();
            yield return Take("nuts",nuts+(eye0-nuts).normalized*.62f-up*.10f,nuts,38);
            yield return Take("ten",By(-10,0,1.7f),By(0,0,1.3f),50);
            yield return Take("young",At(young-look*1.5f)+up*.75f,At(young)+up*.25f,48);
            yield return Take("air",Over(24,11),At(seen)+up,56);
            yield return Take("air-high",Over(52,30),At(seen)+up,50);
            foreach(var (label,when) in new[]{("greenup",.05f),("plenty",.45f),("turning",.835f),("bare",.95f)})
            {
                year=when;
                yield return Take(label,By(-4.4f,.3f,1.55f),By(0,-.1f,1.25f),46);
            }
            yield return Take("bare-air",Over(24,11),At(seen)+up,56);
            game.enabled=true;
        }
    }
}
