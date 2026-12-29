using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    // The Wickwing in a real meadow at dusk, beside the flowers of the sketch that
    // was approved (hp-pmmje). They stand in until Knotbloom has its own body.
    public static partial class LookViews
    {
        sealed class WickSketch
        {
            readonly List<Vector3> points=new(), normals=new();
            readonly List<Color> colors=new();
            readonly List<Vector4> blades=new(), joints=new(), crowns=new();
            readonly List<int> faces=new();
            readonly System.Random random;
            internal float glow=1.5f;
            internal WickSketch(int seed) => random=new System.Random(seed);
            internal float Draw(float a,float b) => a+(b-a)*(float)random.NextDouble();

            int Point(Vector3 p,Vector3 n,Color c,float shade)
            {
                points.Add(p); normals.Add(n.normalized);
                c.a=1; colors.Add(c);
                blades.Add(new Vector4(0,.5f,0,100)); joints.Add(new Vector4(0,0,.5f,2)); crowns.Add(new Vector4(shade,0,0,glow));
                return points.Count-1;
            }

            // A strip along a bent line, hollowed across like a spoon.
            internal void Petal(Vector3 from,Vector3 along,Vector3 bend,Vector3 across,float width,float cup,Func<float,float> shape,Color low,Color high,int steps,float shade=0)
            {
                int first=points.Count;
                for(int i=0;i<=steps;i++)
                {
                    float t=i/(float)steps, w=width*shape(t);
                    var p=from+along*t+bend*t*t;
                    var way=(along+2*t*bend).normalized;
                    var side=Vector3.ProjectOnPlane(across,way).normalized;
                    var n=Vector3.Cross(way,side); if(n.y<0) n=-n;
                    var c=Color.Lerp(low,high,t);
                    for(int k=-1;k<=1;k++) Point(p+side*(k*w)+n*(cup*w*k*k),n-side*(k*cup),k==0 ? c*.88f : c,shade*(1-t));
                }
                for(int i=0;i<steps;i++)
                for(int k=0;k<2;k++)
                {
                    int a=first+3*i+k;
                    faces.AddRange(new[]{a,a+3,a+1,a+1,a+3,a+4});
                }
            }

            internal void Tube(Vector3 a,Vector3 m,Vector3 b,float r0,float r1,Color c0,Color c1,int steps=6,int sides=6)
            {
                int first=points.Count;
                for(int i=0;i<=steps;i++)
                {
                    float t=i/(float)steps;
                    var p=(1-t)*(1-t)*a+2*t*(1-t)*m+t*t*b;
                    var way=((1-t)*(m-a)+t*(b-m)).normalized;
                    var u=Vector3.Cross(way,Mathf.Abs(way.y)>.8f ? Vector3.right : Vector3.up).normalized;
                    var v=Vector3.Cross(way,u);
                    for(int k=0;k<sides;k++)
                    {
                        float q=k*2*Mathf.PI/sides;
                        var o=u*Mathf.Cos(q)+v*Mathf.Sin(q);
                        Point(p+o*Mathf.Lerp(r0,r1,t),o,Color.Lerp(c0,c1,t),0);
                    }
                }
                for(int i=0;i<steps;i++)
                for(int k=0;k<sides;k++)
                {
                    int p=first+i*sides+k,q=first+i*sides+(k+1)%sides;
                    faces.AddRange(new[]{p,p+sides,q,q,p+sides,q+sides});
                }
            }

            internal void Egg(Vector3 at,Vector3 axis,float radius,Func<float,Color> skin,int rings=12,int sides=14)
            {
                int first=points.Count;
                var way=axis.normalized;
                var u=Vector3.Cross(way,Mathf.Abs(way.y)>.8f ? Vector3.right : Vector3.up).normalized;
                var v=Vector3.Cross(way,u);
                for(int i=0;i<=rings;i++)
                {
                    float q=Mathf.PI*i/rings;
                    for(int k=0;k<sides;k++)
                    {
                        float a=k*2*Mathf.PI/sides;
                        var o=u*Mathf.Cos(a)+v*Mathf.Sin(a);
                        Point(at-axis*Mathf.Cos(q)+o*(radius*Mathf.Sin(q)),o*Mathf.Sin(q)*axis.magnitude-way*(Mathf.Cos(q)*radius),skin(i/(float)rings),0);
                    }
                }
                for(int i=0;i<rings;i++)
                for(int k=0;k<sides;k++)
                {
                    int p=first+i*sides+k,q=first+i*sides+(k+1)%sides;
                    faces.AddRange(new[]{p,p+sides,q,q,p+sides,q+sides});
                }
            }

            internal Mesh Finish(string name)
            {
                var mesh=new Mesh{name=name,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
                mesh.SetVertices(points); mesh.SetNormals(normals); mesh.SetColors(colors);
                mesh.SetUVs(0,blades); mesh.SetUVs(1,joints); mesh.SetUVs(2,blades.ConvertAll(_=>Vector4.zero)); mesh.SetUVs(3,crowns);
                mesh.SetTriangles(faces,0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        static Mesh BloomSketch(int seed,out List<Vector3> heads)
        {
            var s=new WickSketch(seed);
            heads=new List<Vector3>();
            Color stem=new(.33f,.40f,.20f),deep=new(.17f,.31f,.22f),leaf=new(.31f,.47f,.30f),
                rose=new(.72f,.30f,.33f),cream=new(.96f,.86f,.66f),spent=new(.52f,.34f,.22f);
            int leaves=11+seed%4;
            for(int i=0;i<leaves;i++)
            {
                float a=i*2.4f+s.Draw(-.3f,.3f),out_=s.Draw(.035f,.095f),high=s.Draw(.035f,.085f);
                var o=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var tip=o*out_+Vector3.up*high;
                s.Tube(Vector3.down*.01f,o*out_*.35f+Vector3.up*high*.9f,tip,.0011f,.0008f,stem,stem,5,5);
                // Two half moons on a hinge, open by day.
                var side=Vector3.Cross(Vector3.up,o);
                for(int k=-1;k<=1;k+=2)
                    s.Petal(tip,(side*k*.75f+o*.55f+Vector3.up*.22f)*s.Draw(.026f,.036f),(o*.006f-Vector3.up*.010f),o-side*k*.4f,.0115f,.22f,
                        t=>Mathf.Pow(Mathf.Sin(Mathf.PI*Mathf.Pow(t*.96f+.02f,.72f)),.6f),deep,leaf,7,.25f);
            }
            int stems=4+seed%3;
            for(int i=0;i<stems;i++)
            {
                float a=i*2.4f+seed,lean=s.Draw(.015f,.075f),high=s.Draw(.12f,.185f);
                if(i==0) { lean=.012f; high=.185f; }
                var o=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var top=o*lean+Vector3.up*high;
                s.Tube(Vector3.down*.01f,o*lean*.25f+Vector3.up*high*.65f,top,.0016f,.0011f,stem,Color.Lerp(stem,rose,.35f),8,6);
                float size=i==0 ? 1 : s.Draw(.62f,1);
                var axis=(Vector3.up*3+o).normalized;
                var u=Vector3.Cross(axis,Vector3.right).normalized;
                var v=Vector3.Cross(axis,u);
                heads.Add(top+axis*.010f*size);
                const int florets=46;
                for(int f=0;f<florets;f++)
                {
                    float y=1-1.72f*(f+.5f)/florets,r=Mathf.Sqrt(1-y*y),q=f*2.39996f;
                    var d=axis*y+(u*Mathf.Cos(q)+v*Mathf.Sin(q))*r;
                    // All lean the same way round, so the head looks tied.
                    var turn=Vector3.Cross(axis,d)*(.85f*r);
                    bool old=y<-.45f;
                    float length=(old ? .010f : .0125f)*size*s.Draw(.9f,1.1f);
                    var from=top+axis*.010f*size+d*.0045f*size;
                    var along=(d+turn*.55f+axis*(old ? -.5f : .18f)).normalized*length;
                    var bend=(turn*.6f+axis*(old ? -.6f : .55f)-d*.25f)*length*.62f;
                    float t0=Mathf.InverseLerp(1,.55f,y);
                    s.Petal(from,along,bend,Vector3.Cross(along,axis+turn*.2f+Vector3.right*.01f),.0026f*size,.55f,
                        t=>(.42f+.80f*Mathf.Sin(Mathf.PI*Mathf.Min(.75f,.12f+.80f*t)))*Mathf.Sqrt(Mathf.Max(.02f,1-Mathf.Pow(t,5))),old ? spent*.8f : rose,
                        old ? spent : Color.Lerp(Color.Lerp(rose,cream,.62f),cream,t0),9,.30f);
                }
                s.Egg(top+axis*.010f*size,axis*.006f*size,.006f*size,_=>rose*.55f,6,8);
            }
            return s.Finish("Knotbloom");
        }

        [LookView("wickwing")]
        static IEnumerator WickwingViews(Vector3 spot,Vector3 light) => WickwingDusk(false);

        [LookView("wickwing-cost")]
        static IEnumerator WickwingCost(Vector3 spot,Vector3 light) => WickwingDusk(true);

        static IEnumerator WickwingDusk(bool cost)
        {
            deadline+=600;
            Helmet(false);
            game.Pack.Stow();
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            RunChecks.Planting t=null;
            foreach(int seed in Array.ConvertAll((Environment.GetEnvironmentVariable("WICK_SEEDS")??"722").Split(','),int.Parse))
            {
                foreach(var step in RunChecks.Plant(game,seed,4,true,x=>t=x)) yield return step;
                if(t.fault!=null) { Debug.Log($"LOOK wickwing seed {seed}: {t.fault}"); continue; }
                yield return WickMeadow(t,seed,cost);
            }
        }

        static IEnumerator WickMeadow(RunChecks.Planting t,int seed,bool cost)
        {
            var field=t.plants;
            double e0=t.east,n0=t.north;
            double lat=e0/OceanWorld.Radius,lon=n0/OceanWorld.Radius;
            OceanWorld.TryFloor(e0,n0,out float level);
            var wide=OceanWorld.Radius;
            Vector3 Sun() => SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time).Direction;
            float wanted=float.Parse(Environment.GetEnvironmentVariable("WICK_SUN")??".25",System.Globalization.CultureInfo.InvariantCulture);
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
            Debug.Log(FormattableString.Invariant($"LOOK wickwing seed {seed}: jump {jump:F0} s, sun {Sun()}, {day.Now:F1} C of {day.Low:F1} to {day.High:F1}, herd {t.Herd()}"));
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
            Debug.Log($"LOOK wickwing {found.Count} sedges, {swapped.Count} swapped");
            field.Refresh(true);
            // Forget the moves once the turf has grown without them, or bare soil shows where they stood.
            field.sedges.Clear();
            field.sedgeBeds.Clear();
            yield return Run(40);

            var made=new List<GameObject>();
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var forms=new Mesh[7];
            var heads=new List<Vector3>[7];
            for(int k=0;k<7;k++) forms[k]=BloomSketch(k+3,out heads[k]);
            var tops=new List<Vector3>();
            var rooted=Matrix4x4.identity;
            void Put(Mesh mesh,Vector3 at,Quaternion turn,float scale)
            {
                var body=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
                body.GetComponent<MeshFilter>().sharedMesh=mesh;
                body.GetComponent<MeshRenderer>().sharedMaterial=field.leaves;
                body.transform.SetPositionAndRotation(at,turn);
                body.transform.localScale=Vector3.one*scale;
                made.Add(body);
            }
            foreach(var (e,n,size) in swapped)
            {
                bool hero=tops.Count==0;
                int k=hero ? 0 : random.Next(7);
                float scale=hero ? 1.08f : .78f+.34f*(float)random.NextDouble();
                var turn=Quaternion.FromToRotation(Vector3.up,up)*Quaternion.Euler(0,360*(float)random.NextDouble(),0);
                var at=t.At(e,n,0);
                Put(forms[k],at,turn,scale);
                if(hero) rooted=Matrix4x4.TRS(at,turn,Vector3.one*scale);
                foreach(var h in heads[k]) tops.Add(at+turn*(h*scale));
            }
            var sun=Sun();
            var toSun=(Quaternion.Inverse(game.Rotation)*sun);
            var flatSun=Vector3.ProjectOnPlane(toSun,up).normalized;
            var bloom=tops[0];
            var models=new WickwingModels();
            MeadowPair.Arrived=true;
            var air=new List<WickwingModels.Pose>();
            WickwingModels.Pose Fly(Vector3 at,Vector3 nose,float beat,float seed) => new() {
                at=at,scale=1,turn=Quaternion.LookRotation(nose.normalized,up),beat=beat,stroke=1,lift=.75f,pollen=.4f+.6f*seed,seed=seed };
            WickwingModels.Pose Shut(Vector3 at,Quaternion turn,float fold) => new() {
                at=at,scale=1,turn=turn,fold=fold,lift=.75f,grip=1,pollen=.3f,seed=.3f };
            var cpu=new System.Diagnostics.Stopwatch();
            bool shown=true;
            IEnumerator Live(int frames)
            {
                for(int i=0;i<frames || ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(false);
                    game.Fauna.Tick(1f/60);
                    cpu.Start();
                    if(shown) foreach(var pose in air) models.Draw(pose,game.eyes);
                    models.Flush();
                    cpu.Stop();
                    yield return Frames(1);
                }
            }
            IEnumerator Take(string label,Vector3 eye,Vector3 mark,float fov,int frames)
            {
                game.eyes.nearClipPlane=.02f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark-eye,up));
                game.eyes.fieldOfView=fov;
                yield return Live(frames);
                Save("wickwing-"+label);
            }
            // Look with the light from the side, as in the approved picture.
            var ahead=Quaternion.AngleAxis(120,up)*flatSun;
            var side=Vector3.Cross(up,ahead);
            Vector3 By(float f,float r,float u) => bloom+ahead*f+side*r+up*u;
            if(!cost) {
            // It holds on to the upper petals and reaches down between them.
            var nose=(side*.80f+ahead*.18f-up*.52f).normalized;
            var drinks=Fly(bloom-ahead*.004f-nose*.0225f+Quaternion.LookRotation(nose,up)*Vector3.up*.004f,nose,0,.8f);
            (drinks.stroke,drinks.tongue,drinks.grip)=(0,1,1);
            air.Add(drinks);
            air.Add(Fly(By(.10f,.085f,.050f),-side*.8f+ahead*.5f+up*.1f,1.9f,.2f));
            air.Add(Fly(By(.30f,-.12f,.085f),side*.7f-ahead*.4f,.3f,.5f));
            air.Add(Fly(By(.8f,.06f,.21f),side*.9f+ahead*.3f,2.4f,.9f));
            air.Add(Fly(By(1.2f,.48f,.17f),-side*.6f-ahead*.6f,4.4f,.1f));
            yield return Take("flower",By(-.20f,.012f,.030f),By(0,.022f,.006f),38,60);
            yield return Take("drinks",drinks.at-ahead*.085f+up*.022f+side*.012f,drinks.at+side*.006f,36,20);
            // One stroke, from the top of the beat to the bottom and up again.
            air.Clear();
            for(int i=0;i<6;i++) air.Add(Fly(By(-.02f,-.105f+.042f*i,.075f),side*.75f-ahead*.55f+up*.15f,1.9f+i*Mathf.PI/3,.15f*i));
            yield return Take("stroke",By(-.24f,0,.085f),By(0,0,.072f),38,20);
            // Shutting up, step by step, on the stem of a flower.
            air.Clear();
            for(int i=0;i<5;i++) air.Add(Shut(By(-.02f,-.084f+.042f*i,.075f),Quaternion.LookRotation(side*.9f-ahead*.35f,up),i/4f));
            yield return Take("folding",By(-.22f,0,.105f),By(0,0,.072f),36,20);
            air.Clear();
            // The outermost stem, from the side.
            var lean=Vector3.zero;
            foreach(var h in heads[0]) if(new Vector2(h.x,h.z).magnitude>new Vector2(lean.x,lean.z).magnitude) lean=h;
            var o=new Vector3(lean.x,0,lean.z);
            var stem=rooted.MultiplyPoint3x4(.42f*o+Vector3.up*(.62f*lean.y));
            var away=rooted.MultiplyVector(o).normalized;
            var along=(rooted.MultiplyPoint3x4(lean)-rooted.MultiplyPoint3x4(.25f*o+Vector3.up*(.4f*lean.y))).normalized;
            air.Add(Shut(stem+away*.0068f,Quaternion.LookRotation(along,away),1));
            foreach(int hand in new[]{-1,1})
                yield return Take(hand<0?"folded":"folded-other",stem+away*.075f+Vector3.Cross(up,away)*(.075f*hand)+up*.03f,stem,38,20);
            }
            else

            // A hundred over the meadow, then a hundred at arm's length.
            foreach(var (label,from,to) in new[]{("hundred",1.3f,9f),("hundred-near",.35f,1.1f)})
            {
                air.Clear();
                var eye=By(-1.2f,0,.55f);
                for(int i=0;i<100;i++)
                {
                    float d=Mathf.Lerp(from,to,Mathf.Sqrt((float)random.NextDouble())),a=((float)random.NextDouble()-.5f)*1.25f;
                    var at=eye+(ahead*Mathf.Cos(a)+side*Mathf.Sin(a))*d-up*(d<1.2f?.35f*d*(float)random.NextDouble():.35f-.5f*(float)random.NextDouble());
                    var way=Quaternion.AngleAxis(360*(float)random.NextDouble(),up)*ahead;
                    air.Add(Fly(at,way,6.283f*(float)random.NextDouble(),(float)random.NextDouble()));
                }
                yield return Take(label,eye,eye+ahead-up*.16f,58,40);
                // In turns with and without them, so whatever else the machine does falls on both.
                var chip=new[]{new List<double>(),new List<double>()};
                var timing=new FrameTiming[1];
                double spent=0;
                int drawn=0;
                for(int i=0;i<800;i++)
                {
                    shown=i/20%2==0;
                    cpu.Reset();
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Live(1);
                    if(shown) { spent+=cpu.Elapsed.TotalMilliseconds; drawn++; }
                    if(i%20>7 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) chip[shown?0:1].Add(timing[0].gpuFrameTime);
                }
                shown=true;
                foreach(var list in chip) list.Sort();
                double Middle(List<double> list) => list.Count==0?0:list[list.Count/2];
                yield return Live(1);
                string line=FormattableString.Invariant($"{label}: {models.Detailed} detailed of {models.Triangles(true)} triangles, {models.Distant} distant of {models.Triangles(false)}, main thread {spent/drawn:F3} ms, graphics {Middle(chip[0]):F2} against {Middle(chip[1]):F2} ms without them, {chip[0].Count} samples, alone {Environment.GetEnvironmentVariable("HELIOPAUSE_SHARED")=="0"}");
                Debug.Log("LOOK wickwing "+line);
                System.IO.File.AppendAllText(System.IO.Path.Combine(Folder,"wickwing.txt"),line+"\n");
            }
            MeadowPair.Arrived=false;
            models.Dispose();
            foreach(var g in made) UnityEngine.Object.Destroy(g);
        }
    }
}
