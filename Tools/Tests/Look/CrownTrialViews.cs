using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public static partial class LookViews
    {
        const int CrownSide=128;

        // Project actual triangles into one mask per kind. Keep empty texels
        // around every edge so clamped mip sampling doesn't grow a border.
        static Vector2 CrownMask(Texture2DArray atlas,int kind)
        {
            const int n=CrownSide;
            var pixels=new byte[n*n];
            Vector2 span;
            if(kind<2)
            {
                var mesh=FloraGeometry.Build(0,kind,0,0);
                var p=mesh.vertices;
                var faces=mesh.triangles;
                float width=2*p.Max(a=>Mathf.Abs(a.x)),height=p.Max(a=>a.y);
                span=new Vector2(width,height)*1.05f;
                for(int i=0;i<p.Length;i++)
                    p[i]=new Vector3(n*(.5f+p[i].x/span.x),n*(.015f+p[i].y/span.y));
                static float Cross(Vector2 a,Vector2 b) => a.x*b.y-a.y*b.x;
                for(int i=0;i<faces.Length;i+=3)
                {
                    Vector2 a=p[faces[i]],b=p[faces[i+1]],c=p[faces[i+2]];
                    float area=Cross(b-a,c-a);
                    if(Mathf.Abs(area)<1e-6f) continue;
                    var lo=Vector2.Min(a,Vector2.Min(b,c));
                    var hi=Vector2.Max(a,Vector2.Max(b,c));
                    for(int y=Mathf.Max(0,(int)lo.y);y<=hi.y && y<n;y++)
                    for(int x=Mathf.Max(0,(int)lo.x);x<=hi.x && x<n;x++)
                    {
                        var r=new Vector2(x+.5f,y+.5f)-a;
                        float u=Cross(r,c-a)/area,v=Cross(b-a,r)/area;
                        if(u>=0 && v>=0 && u+v<=1) pixels[y*n+x]=255;
                    }
                }
                Debug.Log($"LOOK crown kind {kind} near {faces.Length/3} triangles, mask {span} m");
                Object.Destroy(mesh);
            }
            else
            {
                span=kind==2?new Vector2(6,17):new Vector2(15,10);
                for(int y=0;y<n;y++)
                for(int x=0;x<n;x++)
                {
                    float h=(y+.5f)/n,t=(x+.5f)/n-.5f;
                    float r=Mathf.Abs(t+.025f*h);
                    bool leaves=kind==2
                        ? h>.19f && r<(.98f-h)*(.45f+.13f*Mathf.Sin(h*51))
                        : Mathf.Pow(t/.47f,2)+Mathf.Pow((h-.78f-.05f*Mathf.Sin(17*t))/.15f,2)<1 ||
                          h>.34f && h<.8f && Mathf.Abs(r-.78f*(h-.34f))<.017f;
                    if(leaves || r<.026f && h<.72f) pixels[y*n+x]=255;
                }
            }
            atlas.SetPixelData(pixels,0,kind);
            return span;
        }

        // Pick a rising, occupied hillside in the current flight. Look uphill
        // along the gradient, high enough to clear intervening ridges.
        static (double x,double z,float y,Vector3 way) CrownSlope()
        {
            var site=LandingSite.Current;
            float best=-1;
            (double,double,float,Vector3) result=default;
            for(int i=-12;i<=12;i++)
            for(int j=-12;j<=12;j++)
            {
                double x=site.East+64*i,z=site.North+64*j;
                float y=OceanWorld.Height(x,z);
                if(y<1) continue;
                var rise=new Vector3(OceanWorld.Height(x+16,z)-OceanWorld.Height(x-16,z),0,
                    OceanWorld.Height(x,z+16)-OceanWorld.Height(x,z-16))/32;
                var h=Habitat.Sample(x,z,y,(Vector3.up-rise).normalized);
                if(!h.Suitable(0) || rise.sqrMagnitude<.001f) continue;
                float score=h.Abundance(0)*Mathf.Min(.25f,rise.magnitude);
                if(score>best) { best=score; result=(x,z,y,rise.normalized); }
            }
            if(best<=0) throw new InvalidOperationException("No wooded slope near landing");
            return result;
        }

        [LookView("crown-trial")]
        static IEnumerator CrownTrial(Vector3 spot,Vector3 light)
        {
            deadline+=1800;
            Call(game,"MoveSite",LandingSite.First);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return Frames(240);
            Helmet(false);
            HideShip(true);
            game.enabled=false;
            var field=game.weather.GetComponent<FloraField>();
            field.Refresh(true);
            var (x,z,y,way)=CrownSlope();
            var inv=Quaternion.Inverse(game.Rotation);
            var up=inv*Vector3.up;
            var target=Place(x,z,y+4);
            float pitch=.14f;
            for(int d=40;d<=3000;d+=20)
                pitch=Mathf.Max(pitch,(OceanWorld.Height(x-way.x*d,z-way.z*d)-y+8)/d);
            Vector3 Eye(float distance) => target+inv*(Vector3.up*pitch-way).normalized*distance;
            // Give flora the actual ceiling at each existing level for this seed.
            for(int species=0;species<2;species++)
            for(int lod=0;lod<3;lod++)
            {
                var costs=new List<int>();
                for(int v=0;v<FloraLineage.Varieties;v++)
                for(int pop=0;pop<FloraLineage.Populations;pop++)
                {
                    var model=FloraGeometry.Build(FloraLineage.For(0,species,v,pop),lod);
                    costs.Add((int)model.GetIndexCount(0)/3);
                    Object.Destroy(model);
                }
                Debug.Log($"LOOK crown species {species} lod {lod} triangles {costs.Min()} to {costs.Max()}");
            }
            var atlas=new Texture2DArray(CrownSide,CrownSide,4,TextureFormat.R8,true,true)
                {wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            var sizes=Enumerable.Range(0,4).Select(k=>CrownMask(atlas,k)).ToArray();
            atlas.Apply(true,true);
            var mat=new Material(Shader.Find("Hidden/Look/CrownTrial"));
            mat.SetTexture("_Crowns",atlas);
            mat.SetVector("_StandUp",up);
            var group=new GameObject("Distant crown trial");
            var meshes=new List<Mesh>();
            int[] counts=new int[4];
            var colors=new[]{new Color(.052f,.116f,.044f),new Color(.11f,.19f,.055f),
                new Color(.028f,.076f,.052f),new Color(.088f,.144f,.052f)};
            int cx=(int)Math.Round(x/64),cz=(int)Math.Round(z/64);
            var centre=game.Rotation*Place(cx*64,cz*64,y);
            for(int i=cx-6;i<cx+6;i++)
            for(int j=cz-6;j<cz+6;j++)
            {
                if(j==cz-6) yield return Frames(1);
                var roots=new List<(Vector3 root,int kind,float size,uint id)>();
                void Add(double e,double n,float bed,int kind,float size,uint id) =>
                    roots.Add((Place(e,n,bed),kind,size,id));
                field.CrownSites(i,j,0,Add);
                for(int a=0;a<4;a++) field.CrownSites(i*2+a%2,j*2+a/2,1,Add);
                if(roots.Count==0) continue;
                var points=new List<Vector3>();
                var rect=new List<Vector3>();
                var uv=new List<Vector3>();
                var tint=new List<Color32>();
                var indices=new List<int>();
                foreach(var (root,kind,size,id) in roots.OrderByDescending(r=>Vector3.Dot(r.root,inv*way)))
                {
                    counts[kind]++;
                    int first=points.Count;
                    var local=game.Rotation*root;
                    float edge=Mathf.Max(Mathf.Abs(local.x-centre.x),Mathf.Abs(local.z-centre.z));
                    float weight=Mathf.SmoothStep(1,0,Mathf.InverseLerp(360,384,edge));
                    var span=sizes[kind]*size;
                    var shade=colors[kind]*Mathf.Lerp(.68f,1.24f,OceanWorld.Hash(id));
                    for(int k=0;k<4;k++)
                    {
                        int u=k%2,v=k/2;
                        points.Add(root);
                        rect.Add(new Vector3((u-.5f)*span.x,(v-.015f)*span.y,weight));
                        uv.Add(new Vector3(u,v,kind));
                        tint.Add(shade*(v==0?.46f:1.2f));
                    }
                    indices.AddRange(new[]{first,first+1,first+2,first+1,first+3,first+2});
                }
                var mesh=new Mesh();
                mesh.SetVertices(points);
                mesh.SetUVs(0,rect);
                mesh.SetUVs(1,uv);
                mesh.SetColors(tint);
                mesh.SetTriangles(indices,0);
                var bounds=mesh.bounds;
                bounds.Expand(80);
                mesh.bounds=bounds;
                mesh.UploadMeshData(true);
                meshes.Add(mesh);
                var stand=new GameObject("Stand");
                stand.transform.SetParent(group.transform);
                stand.AddComponent<MeshFilter>().sharedMesh=mesh;
                var draw=stand.AddComponent<MeshRenderer>();
                draw.shadowCastingMode=ShadowCastingMode.Off;
                draw.sharedMaterial=mat;
            }
            Debug.Log($"LOOK crown ({x},{z}) height {y} direction {way} pitch {pitch} stands {meshes.Count} roots {string.Join("/",counts)} triangles {2*counts.Sum()}");
            if(counts.Any(c=>c==0)) throw new InvalidOperationException("Missing trial outline");
            void Switch(bool trial)
            {
                group.SetActive(trial);
                Shader.SetGlobalVector("_TrialStand",new Vector4(centre.x,centre.z,384,trial?1:0));
            }
            var eyes=game.eyes;
            eyes.fieldOfView=38;
            void Pose(float d) => eyes.transform.SetPositionAndRotation(Eye(d),Quaternion.LookRotation(target-Eye(d),up));
            bool measure=Environment.GetEnvironmentVariable("HELIOPAUSE_SHARED")=="0";
            // render.sh starts a fresh editor per preset so High never inherits
            // the paused Low camera's render history.
            string level=Environment.GetEnvironmentVariable("HELIOPAUSE_CROWN_LEVEL");
            if(level!="High" && level!="Low") throw new InvalidOperationException("Choose High or Low for crown-trial");
            var settings=FlightSettings.Parse(game.Settings.Write());
            settings.Choose(level);
            settings.size=level=="Low"?.7f:1;
            settings.Revision++;
            game.Settings=settings;
            PictureOptions.Forced=true;
            yield return Frames(4);
            PictureOptions.Forced=false;
            var pipeline=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            pipeline.renderScale=settings.size;
            mat.SetFloat("_FernEnd",120*FloraField.Distance);
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            Debug.Log($"LOOK crown {level} shadows {pipeline.shadowDistance} pixels {eyes.pixelWidth}x{eyes.pixelHeight} scale {pipeline.renderScale}");
            foreach(int d in new[]{300,1000,3000})
            {
                Pose(d);
                Switch(true);
                for(int i=0;i<150;i++) { game.weather.Simulate(game,1e-6f); yield return Frames(1); }
                mat.SetVector("_GroundTint",Shader.GetGlobalVector("_GroundLight"));
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                int pass=0;
                foreach(bool on in measure?new[]{false,true,true,false}:new[]{false,true})
                {
                    Switch(on);
                    yield return Frames(24);
                    if(!measure) Save($"crown-{level}-{d}-{(on?"trial":"today")}");
                    else
                    {
                        var samples=new List<double>();
                        var latest=new FrameTiming[1];
                        for(int i=0;i<120;i++)
                        {
                            game.weather.Simulate(game,1e-6f);
                            FrameTimingManager.CaptureFrameTimings();
                            yield return Frames(1);
                            if(i>=16 && FrameTimingManager.GetLatestTimings(1,latest)>0 && latest[0].gpuFrameTime>0)
                                samples.Add(latest[0].gpuFrameTime);
                        }
                        samples.Sort();
                        if(samples.Count==0) throw new InvalidOperationException("No GPU timing samples");
                        Debug.Log($"LOOK crown GPU {level} {d} pass {pass++} trial {on} n {samples.Count} median {samples[samples.Count/2]:F3} mean {samples.Average():F3} p99 {samples[(int)(samples.Count*.99)]:F3} ms");
                    }
                }
            }
            if(!measure && level=="High")
            {
                Switch(true);
                Pose(440);
                yield return Frames(130);
                var image=new Texture2D(1679,862,TextureFormat.RGB24,false);
                for(int frame=0;frame<72;frame++)
                {
                    Pose(440-frame*3);
                    game.weather.Simulate(game,1e-6f);
                    yield return Frames(1);
                    Grab(image);
                    File.WriteAllBytes(Path.Combine(Folder,$"pass-{frame:D3}.jpg"),image.EncodeToJPG(96));
                }
                Object.Destroy(image);
            }
            Switch(false);
            Object.Destroy(group);
            foreach(var mesh in meshes) Object.Destroy(mesh);
            Object.Destroy(mat);
            Object.Destroy(atlas);
            HideShip(false);
            game.enabled=true;
        }
    }
}
