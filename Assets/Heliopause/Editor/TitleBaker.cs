using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Unity.Collections;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Makes the light copy of a ship that hangs behind the title, from the ship
    // as the game itself draws it. Tools/Title/bake.sh runs this for every
    // ship on offer. It keeps what an eye outside can see, thins that out and
    // stores the shade and lamp light that would otherwise need shadow maps. The
    // layout of the file belongs to TitleHull.
    [InitializeOnLoad, NoAutoStaticsCleanup]
    static class TitleBaker
    {
        const int Triangles=145000, Survey=1024, Views=44, Rays=32;
        // Metres: parts smaller than this go, and surfaces may move by this much.
        const float Smallest=.06f, Slack=.005f, Cone=30;
        // A figure's parts, as TitleHull tells them apart.
        const byte Hull=0, Body=85, Head=170;
        static string Output => Environment.GetEnvironmentVariable("HELIOPAUSE_TITLE_BAKE");
        static Expedition game;
        static float Reach => game.Hull.Size.magnitude*.5f+1;

        struct Finish { public Color albedo; public Vector3 glow; public float rough, metal; public bool glass; public byte part; }
        struct Corner { public Vector3 at, normal; }

        static TitleBaker()
        {
            if(string.IsNullOrEmpty(Output)) return;
            EditorApplication.playModeStateChanged+=state=>{
                if(state!=PlayModeStateChange.EnteredPlayMode) return;
                // A host that outlives the change to another ship's scene.
                var host=new GameObject("Title baker").AddComponent<Volume>();
                Object.DontDestroyOnLoad(host.gameObject);
                host.StartCoroutine(Guard(Run()));
            };
        }

        public static void Start()
        {
            if(string.IsNullOrEmpty(Output) || !Application.isBatchMode) throw new InvalidOperationException("Run Tools/Title/bake.sh.");
            TitleMaps.Bake();
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Application.runInBackground=true;
            // Only the numbered pass has to be right. The game may draw as it can.
            ShaderUtil.allowAsyncCompilation=true;
            EditorApplication.EnterPlaymode();
        }

        // Unity abandons a coroutine that throws. Exit instead of waiting.
        static IEnumerator Guard(IEnumerator run)
        {
            while(true)
            {
                object next;
                try
                {
                    if(!run.MoveNext()) yield break;
                    next=run.Current;
                }
                catch(Exception error)
                {
                    Debug.LogException(error);
                    EditorApplication.Exit(1);
                    yield break;
                }
                yield return next;
            }
        }

        static void Set(string property,object value) => typeof(Expedition).GetProperty(property).SetValue(game,value);

        static IEnumerator Run()
        {
            Time.captureDeltaTime=1f/30;
            string only=Environment.GetEnvironmentVariable("HELIOPAUSE_TITLE_SHIP");
            foreach(var ship in ShipType.Offered.ToArray())
            {
                if(!string.IsNullOrEmpty(only) && ship.Name!=only) continue;
                if(ship!=Fleet.Active)
                {
                    Fleet.Select(ship);
                    SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                }
                yield return null;
                yield return null;
                game=Object.FindAnyObjectByType<Expedition>();
                foreach(var step in Portrait()) yield return step;
            }
            EditorApplication.Exit(0);
        }

        static IEnumerable<object> Portrait()
        {
            for(int i=0;i<40;i++) yield return null;
            // As it flies: legs and stair folded away, porch lamps off.
            game.steps.Toggle();
            for(int i=0;i<150 && !game.steps.Stowed;i++) yield return null;
            typeof(Expedition).GetProperty("Path").SetValue(game,new Orbit(game.Local.Longitude,game.Local.Latitude));
            Set("InOrbit",true);
            Set("GearDown",false);
            if(game.systems.IsOn("Porch")) game.systems.Toggle("Porch");
            for(int i=0;i<150;i++) yield return null;
            Debug.Log($"TITLE {game.Hull.Name} stair {game.steps.Deployment:F2}");
            Build(Path.Combine(Output,game.Hull.Name+".bytes"));
        }

        static void Build(string file)
        {
            var finishes=new List<Finish>();
            var known=new Dictionary<(Material,Renderer,byte),int>();
            var soup=new List<Corner>();
            var kinds=new List<int>();
            var seen=new Dictionary<string,int>();
            var ship=game.weather.transform;

            void Add(MeshRenderer part,Matrix4x4 place,byte role)
            {
                var filter=part.GetComponent<MeshFilter>();
                if(!filter || !filter.sharedMesh) return;
                var mesh=filter.sharedMesh;
                var (points,normals,order)=Unpack(mesh);
                if(points==null) { Debug.Log($"TITLE cannot read {part.name} {mesh.name}"); return; }
                var turn=place.inverse.transpose;
                var slots=part.sharedMaterials;
                for(int s=0;s<mesh.subMeshCount;s++)
                {
                    var material=slots.Length==0 ? null : slots[Mathf.Min(s,slots.Length-1)];
                    if(!material || mesh.GetTopology(s)!=MeshTopology.Triangles) continue;
                    var key=(material,part.HasPropertyBlock()?part:null,role);
                    if(!known.TryGetValue(key,out int kind))
                    {
                        known[key]=kind=finishes.Count;
                        var finish=Read(material,part,s);
                        finish.part=role;
                        finishes.Add(finish);
                    }
                    seen[material.name+" | "+material.shader.name]=seen.GetValueOrDefault(material.name+" | "+material.shader.name)+(int)mesh.GetIndexCount(s)/3;
                    foreach(int i in order[s])
                    {
                        soup.Add(new Corner{at=place.MultiplyPoint3x4(points[i]),normal=turn.MultiplyVector(normals[i]).normalized});
                        if(soup.Count%3==0) kinds.Add(kind);
                    }
                }
            }

            var home=game.Hull.Size;
            foreach(var part in Object.FindObjectsByType<MeshRenderer>())
            {
                if(!part.enabled || part.forceRenderingOff || part.shadowCastingMode==ShadowCastingMode.ShadowsOnly) continue;
                if(game.suit && part.transform.IsChildOf(game.suit) || part.transform.IsChildOf(game.transform)) continue;
                var box=part.bounds;
                if(Mathf.Abs(box.center.x)>home.x*.75f || Mathf.Abs(box.center.y)>home.y || Mathf.Abs(box.center.z)>home.z*.75f || box.size.magnitude>home.magnitude*1.3f) continue;
                Add(part,ship.worldToLocalMatrix*part.localToWorldMatrix,Hull);
            }
            int own=kinds.Count;
            foreach(var line in seen) Debug.Log($"TITLE material {line.Key} {line.Value}");

            var solid=Collide(soup,kinds,finishes);
            Physics.SyncTransforms();
            var stand=Stand(solid);
            var neck=stand;
            if(game.suit)
            {
                // Everything the walking rig wears, upright and turned to the light.
                var place=Matrix4x4.TRS(stand,Quaternion.Euler(0,-68,0),Vector3.one)*
                    Matrix4x4.Rotate(Quaternion.Euler(0,180,0))*Matrix4x4.Scale(game.suit.lossyScale);
                float low=float.MaxValue;
                foreach(var part in game.suit.GetComponentsInChildren<MeshRenderer>(true))
                {
                    int first=soup.Count;
                    bool head=part.name.Contains("Helmet") || part.name.Contains("Dome") || part.name.Contains("Collar");
                    Add(part,place*(game.suit.worldToLocalMatrix*part.localToWorldMatrix),head?Head:Body);
                    for(int i=first;i<soup.Count;i++) low=Mathf.Min(low,soup[i].at.y);
                    Debug.Log($"TITLE suit {part.name} {(soup.Count-first)/3}");
                }
                var foot=Vector3.up*(stand.y-low);
                var ring=new Bounds();
                bool any=false;
                for(int t=own;t<kinds.Count;t++)
                    for(int k=0;k<3;k++)
                    {
                        var c=soup[t*3+k];
                        c.at+=foot;
                        soup[t*3+k]=c;
                        if(finishes[kinds[t]].part!=Head) continue;
                        if(!any) ring=new Bounds(c.at,Vector3.zero);
                        any=true;
                        ring.Encapsulate(c.at);
                    }
                neck=any ? new Vector3(ring.center.x,ring.min.y,ring.center.z) : stand;
            }
            Debug.Log($"TITLE source {kinds.Count} triangles, figure at {stand:F2} neck {neck:F2}");

            var hits=Visible(soup,kinds,finishes);
            var (at,normal,kindOf,index,seenOf)=Weld(soup,kinds,hits,finishes);
            Debug.Log($"TITLE visible {index.Count/3} triangles, {at.Count} corners");
            index=Tidy(at,index,kindOf,finishes,seenOf);
            index=Thin(at,normal,kindOf,finishes,index);
            Lamps(at,index,kindOf,finishes);
            Write(file,at,normal,kindOf,index,finishes,neck,ship);
        }

        // Most meshes left the processor once they were drawn. Fetch those back.
        static (Vector3[],Vector3[],int[][]) Unpack(Mesh mesh)
        {
            var order=new int[mesh.subMeshCount][];
            if(mesh.isReadable)
            {
                for(int s=0;s<order.Length;s++) order[s]=mesh.GetIndices(s);
                return mesh.normals.Length==mesh.vertexCount ? (mesh.vertices,mesh.normals,order) : default;
            }
            Vector3[] Fetch(VertexAttribute kind)
            {
                if(mesh.GetVertexAttributeFormat(kind)!=VertexAttributeFormat.Float32) return null;
                int stream=mesh.GetVertexAttributeStream(kind), offset=mesh.GetVertexAttributeOffset(kind), stride=mesh.GetVertexBufferStride(stream);
                using var buffer=mesh.GetVertexBuffer(stream);
                var raw=new byte[mesh.vertexCount*stride];
                buffer.GetData(raw);
                var all=new Vector3[mesh.vertexCount];
                for(int i=0;i<all.Length;i++)
                    all[i]=new Vector3(BitConverter.ToSingle(raw,i*stride+offset),BitConverter.ToSingle(raw,i*stride+offset+4),BitConverter.ToSingle(raw,i*stride+offset+8));
                return all;
            }
            if(!mesh.HasVertexAttribute(VertexAttribute.Position) || !mesh.HasVertexAttribute(VertexAttribute.Normal)) return default;
            var (points,normals)=(Fetch(VertexAttribute.Position),Fetch(VertexAttribute.Normal));
            if(points==null || normals==null) return default;
            using var indices=mesh.GetIndexBuffer();
            bool small=mesh.indexFormat==IndexFormat.UInt16;
            var bytes=new byte[indices.count*indices.stride];
            indices.GetData(bytes);
            for(int s=0;s<order.Length;s++)
            {
                var part=mesh.GetSubMesh(s);
                order[s]=new int[part.indexCount];
                for(int i=0;i<part.indexCount;i++)
                {
                    int at=part.indexStart+i;
                    order[s][i]=part.baseVertex+(small ? BitConverter.ToUInt16(bytes,at*2) : BitConverter.ToInt32(bytes,at*4));
                }
            }
            return (points,normals,order);
        }

        static Finish Read(Material material,Renderer part,int slot)
        {
            var block=new MaterialPropertyBlock();
            part.GetPropertyBlock(block);
            if(block.isEmpty) part.GetPropertyBlock(block,slot);
            Color Paint(string name) => block.HasColor(name) ? block.GetColor(name) : material.HasColor(name) ? material.GetColor(name) : Color.clear;
            string shader=material.shader.name;
            var finish=new Finish{rough=.6f,albedo=Color.gray*.4f};
            finish.glass=shader.Contains("lass") || material.renderQueue>=2900;
            if(material.HasColor("_BaseColor")) finish.albedo=Paint("_BaseColor").linear;
            if(material.HasColor("_Tint")) finish.albedo=(finish.albedo+Paint("_Tint").linear)*.5f;
            if(material.HasFloat("_Smoothness")) finish.rough=1-material.GetFloat("_Smoothness");
            if(material.HasFloat("_Metallic")) finish.metal=material.GetFloat("_Metallic");
            var light=Paint("_EmissionColor");
            if(material.IsKeywordEnabled("_EMISSION")) finish.glow=new Vector3(light.r,light.g,light.b);
            // A lit display is a picture of its own. From out here it is one tone.
            if(shader.Contains("Instrument") || material.HasTexture("_BaseMap") && material.GetTexture("_BaseMap") is RenderTexture)
                (finish.albedo,finish.glow)=(Color.black,new Vector3(.05f,.16f,.22f));
            return finish;
        }

        static MeshCollider Collide(List<Corner> soup,List<int> kinds,List<Finish> finishes)
        {
            var points=new List<Vector3>();
            for(int t=0;t<kinds.Count;t++)
                if(!finishes[kinds[t]].glass) for(int k=0;k<3;k++) points.Add(soup[t*3+k].at);
            var mesh=new Mesh{indexFormat=IndexFormat.UInt32};
            mesh.SetVertices(points);
            var order=new int[points.Count];
            for(int i=0;i<order.Length;i++) order[i]=i;
            mesh.SetIndices(order,MeshTopology.Triangles,0);
            // Nothing else may stand in the way of these rays.
            foreach(var shape in Object.FindObjectsByType<Collider>()) shape.enabled=false;
            var body=new GameObject("Title survey").AddComponent<MeshCollider>();
            body.sharedMesh=mesh;
            return body;
        }

        // A free place on the flight deck where the title sees a whole person
        // through the glass with the sky behind them, near the middle of it.
        static Vector3 Stand(MeshCollider solid)
        {
            var best=Vector3.zero;
            float most=0, deck=game.Hull.Deck.HelmExit.y;
            for(float z=game.Hull.Size.z*.5f;z>1;z-=.1f)
            for(float x=-3;x<=3;x+=.1f)
            {
                if(!solid.Raycast(new Ray(new Vector3(x,deck+1.1f,z),Vector3.down),out var floor,1.4f) || Mathf.Abs(floor.point.y-deck)>.1f) continue;
                // Indoors, with room for a tall helmet.
                if(!solid.Raycast(new Ray(floor.point+Vector3.up*1.2f,Vector3.up),out var roof,2) || roof.distance<.75f) continue;
                if(Physics.CheckCapsule(floor.point+Vector3.up*.42f,floor.point+Vector3.up*1.6f,.27f)) continue;
                float seen=0;
                for(float y=.5f;y<1.8f;y+=.1f)
                {
                    var p=floor.point+Vector3.up*y;
                    bool open=!Physics.Raycast(p,TitleView.Sight,30), sky=!Physics.Raycast(p,-TitleView.Sight,30);
                    seen+=open ? sky ? 1 : .2f : 0;
                }
                seen-=.9f*Mathf.Abs(z-.22f*game.Hull.Size.z);
                if(seen>most) (most,best)=(seen,floor.point);
            }
            if(most<=0) throw new InvalidOperationException("Nowhere to stand in sight.");
            Debug.Log($"TITLE stands at {best:F2} score {most:F1}");
            return best;
        }

        // Draw every triangle in a colour of its own from all round the side the
        // title shows, and count the pixels in which each one turns up.
        static int[] Visible(List<Corner> soup,List<int> kinds,List<Finish> finishes)
        {
            var points=new Vector3[soup.Count];
            for(int i=0;i<points.Length;i++) points[i]=soup[i].at;
            for(int t=0;t<kinds.Count;t++)
                if(finishes[kinds[t]].glass) points[t*3]=points[t*3+1]=points[t*3+2]=Vector3.zero;
            using var buffer=new GraphicsBuffer(GraphicsBuffer.Target.Structured,points.Length,12);
            buffer.SetData(points);
            ShaderUtil.allowAsyncCompilation=false;
            var draw=new Material(Shader.Find("Hidden/Heliopause/Title survey"));
            draw.SetBuffer("_Points",buffer);
            var target=new RenderTexture(Survey,Survey,32,RenderTextureFormat.RFloat,RenderTextureReadWrite.Linear){antiAliasing=1};
            var image=new Texture2D(Survey,Survey,TextureFormat.RFloat,false,true);
            var hits=new int[kinds.Count];
            float reach=Reach;
            for(int v=0;v<Views;v++)
            {
                // Evenly over a cap around the title's own line of sight.
                float cap=1-Mathf.Cos(Cone*Mathf.Deg2Rad), c=1-cap*(v+.5f)/Views, s=Mathf.Sqrt(1-c*c), a=v*2.39996f;
                var look=Quaternion.LookRotation(-TitleView.Sight)*new Vector3(s*Mathf.Cos(a),s*Mathf.Sin(a),c);
                var view=Matrix4x4.Scale(new Vector3(1,1,-1))*Matrix4x4.TRS(-look*reach*2,Quaternion.LookRotation(look),Vector3.one).inverse;
                var clip=GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-reach,reach,-reach,reach,.1f,reach*4),true)*view;
                draw.SetMatrix("_Clip",clip);
                RenderTexture.active=target;
                GL.Clear(true,true,Color.clear);
                draw.SetPass(0);
                Graphics.DrawProceduralNow(MeshTopology.Triangles,points.Length);
                image.ReadPixels(new Rect(0,0,Survey,Survey),0,0);
                foreach(float id in image.GetPixelData<float>(0)) if(id>=1) hits[(int)id-1]++;
            }
            RenderTexture.active=null;
            foreach(var owned in new Object[]{draw,target,image}) Object.DestroyImmediate(owned);
            ShaderUtil.allowAsyncCompilation=true;
            return hits;
        }

        static (List<Vector3>,List<Vector3>,List<int>,List<int>,List<int>) Weld(List<Corner> soup,List<int> kinds,int[] hits,List<Finish> finishes)
        {
            static Vector3Int Grid(Vector3 p,float n) => new(Mathf.RoundToInt(p.x*n),Mathf.RoundToInt(p.y*n),Mathf.RoundToInt(p.z*n));
            // A sliver no pixel hit would leave a hole, so keep its neighbours too.
            var touched=new HashSet<Vector3Int>();
            for(int t=0;t<kinds.Count;t++) if(hits[t]>0) for(int k=0;k<3;k++) touched.Add(Grid(soup[t*3+k].at,2000));
            var at=new List<Vector3>();
            var normal=new List<Vector3>();
            var kindOf=new List<int>();
            var index=new List<int>();
            var seen=new List<int>();
            var map=new Dictionary<(Vector3Int,Vector3Int,int),int>();
            for(int t=0;t<kinds.Count;t++)
            {
                int near=0;
                for(int k=0;k<3;k++) if(touched.Contains(Grid(soup[t*3+k].at,2000))) near++;
                if(hits[t]==0 && near<2 && !finishes[kinds[t]].glass) continue;
                var tri=new int[3];
                for(int k=0;k<3;k++)
                {
                    var c=soup[t*3+k];
                    var key=(Grid(c.at,2000),Grid(c.normal,5),kinds[t]);
                    if(!map.TryGetValue(key,out tri[k]))
                    {
                        map[key]=tri[k]=at.Count;
                        at.Add(c.at);
                        normal.Add(c.normal);
                        kindOf.Add(kinds[t]);
                    }
                }
                if(tri[0]==tri[1] || tri[1]==tri[2] || tri[0]==tri[2]) continue;
                index.AddRange(tri);
                seen.Add(hits[t]);
            }
            return (at,normal,kindOf,index,seen);
        }

        // Which corners hang together, as the number of one of them, and how large
        // each of those pieces is.
        static (int[],Dictionary<int,Bounds>) Pieces(List<Vector3> at,List<int> index)
        {
            var root=new int[at.Count];
            for(int i=0;i<root.Length;i++) root[i]=i;
            int Find(int i) { while(root[i]!=i) i=root[i]=root[root[i]]; return i; }
            var place=new Dictionary<Vector3Int,int>();
            for(int i=0;i<at.Count;i++)
            {
                var cell=Vector3Int.RoundToInt(at[i]*1000);
                if(place.TryGetValue(cell,out int j)) root[Find(i)]=Find(j); else place[cell]=i;
            }
            for(int i=0;i<index.Count;i+=3) { root[Find(index[i+1])]=Find(index[i]); root[Find(index[i+2])]=Find(index[i]); }
            var size=new Dictionary<int,Bounds>();
            for(int i=0;i<at.Count;i++)
            {
                root[i]=Find(i);
                if(size.TryGetValue(root[i],out var b)) { b.Encapsulate(at[i]); size[root[i]]=b; } else size[root[i]]=new Bounds(at[i],Vector3.zero);
            }
            return (root,size);
        }

        // Pieces smaller than a pixel only crawl. A sheet that shows no more than
        // its edge through a slit would fight with the panel in front of it, once
        // both have moved a little. The figure keeps all of its own.
        static List<int> Tidy(List<Vector3> at,List<int> index,List<int> kindOf,List<Finish> finishes,List<int> seen)
        {
            var (root,size)=Pieces(at,index);
            var shown=new Dictionary<int,(float area,float pixels)>();
            float pixel=2*Reach/Survey;
            for(int i=0;i<index.Count;i+=3)
            {
                var (area,pixels)=shown.GetValueOrDefault(root[index[i]]);
                area+=Vector3.Cross(at[index[i+1]]-at[index[i]],at[index[i+2]]-at[index[i]]).magnitude*.5f;
                shown[root[index[i]]]=(area,pixels+seen[i/3]*pixel*pixel/Views);
            }
            var kept=new List<int>();
            for(int i=0;i<index.Count;i+=3)
            {
                var extent=size[root[index[i]]].size;
                var finish=finishes[kindOf[index[i]]];
                var (area,pixels)=shown[root[index[i]]];
                if(finish.part==Hull && (Mathf.Max(extent.x,Mathf.Max(extent.y,extent.z))<Smallest || !finish.glass && pixels<.03f*area)) continue;
                kept.AddRange(new[]{index[i],index[i+1],index[i+2]});
            }
            Debug.Log($"TITLE after small parts {kept.Count/3}");
            return kept;
        }

        // Fold short edges away, cheapest first, as long as the surface stays within
        // a fraction of a pixel. Each fold keeps one of the two old corners, so
        // paint and shading stay exact.
        static List<int> Thin(List<Vector3> at,List<Vector3> normal,List<int> kindOf,List<Finish> finishes,List<int> index)
        {
            var spot=new List<int>(at.Count);
            var where=new List<Vector3>();
            var cells=new Dictionary<Vector3Int,int>();
            for(int i=0;i<at.Count;i++)
            {
                var cell=Vector3Int.RoundToInt(at[i]*2000);
                if(!cells.TryGetValue(cell,out int n)) { cells[cell]=n=where.Count; where.Add(at[i]); }
                spot.Add(n);
            }
            int count=where.Count, live=index.Count/3;
            var corner=index.ToArray();
            var gone=new bool[live];
            var faces=new List<int>[count];
            var alike=new List<int>[count];
            for(int i=0;i<count;i++) (faces[i],alike[i])=(new List<int>(6),new List<int>(2));
            for(int i=0;i<spot.Count;i++) alike[spot[i]].Add(i);
            // Squared distances to every plane around a corner. They add up, so the
            // sum is never less than the worst of them.
            var sum=new double[count*10];
            void Plane(int v,Vector3 n,double d)
            {
                double x=n.x, y=n.y, z=n.z;
                var q=new[]{x*x,x*y,x*z,x*d,y*y,y*z,y*d,z*z,z*d,d*d};
                for(int k=0;k<10;k++) sum[v*10+k]+=q[k];
            }
            double Away(int from,Vector3 p)
            {
                int q=from*10;
                double x=p.x, y=p.y, z=p.z;
                double e=sum[q]*x*x+2*sum[q+1]*x*y+2*sum[q+2]*x*z+2*sum[q+3]*x+sum[q+4]*y*y+2*sum[q+5]*y*z+2*sum[q+6]*y+sum[q+7]*z*z+2*sum[q+8]*z+sum[q+9];
                return Math.Max(0,e);
            }
            var edges=new Dictionary<(int,int),(int a,int b,int c,int d)>();
            var facing=new Vector3[live];
            for(int t=0;t<live;t++)
            {
                int a=spot[corner[t*3]], b=spot[corner[t*3+1]], c=spot[corner[t*3+2]];
                var n=Vector3.Cross(where[b]-where[a],where[c]-where[a]);
                facing[t]=n=n.normalized;
                foreach(int v in new[]{a,b,c}) { faces[v].Add(t); Plane(v,n,-Vector3.Dot(n,where[a])); }
                foreach(var (u,v) in new[]{(a,b),(b,c),(c,a)}) 
                {
                    // Up to four faces on an edge, as their numbers and one.
                    var key=u<v?(u,v):(v,u);
                    var on=edges.GetValueOrDefault(key);
                    edges[key]=on.a==0 ? (t+1,0,0,0) : on.b==0 ? (on.a,t+1,0,0) : on.c==0 ? (on.a,on.b,t+1,0) : (on.a,on.b,on.c,t+1);
                }
            }
            // Where a surface ends. The back of a thin sheet does not continue its
            // front, though both use the same corners.
            var rim=new List<int>[count];
            for(int i=0;i<count;i++) rim[i]=new List<int>(0);
            foreach(var ((u,v),on) in edges)
            {
                int[] four={on.a-1,on.b-1,on.c-1,on.d-1};
                bool ends=false;
                foreach(int t in four)
                {
                    if(t<0) continue;
                    bool goes=false;
                    foreach(int o in four) goes|=o>=0 && o!=t && Vector3.Dot(facing[t],facing[o])>-.7f;
                    ends|=!goes;
                }
                if(!ends) continue;
                rim[u].Add(v);
                rim[v].Add(u);
            }
            var queue=new SortedSet<(double cost,int from,int to)>();
            var cost=new Dictionary<(int,int),double>();
            void Offer(int from,int to)
            {
                if(cost.TryGetValue((from,to),out double old)) queue.Remove((old,from,to));
                // Of two equal folds the shorter one goes first.
                double c=Away(from,where[to])+1e-6*(where[from]-where[to]).sqrMagnitude;
                cost[(from,to)]=c;
                queue.Add((c,from,to));
            }
            foreach(var (u,v) in edges.Keys) { Offer(u,v); Offer(v,u); }
            // The corner at the other end that carries the same paint and shading.
            int Twin(int old,int to)
            {
                int best=-1;
                float near=.90f;
                foreach(int c in alike[to])
                    if(kindOf[c]==kindOf[old] && Vector3.Dot(normal[c],normal[old]) is float d && d>near) (near,best)=(d,c);
                return best;
            }
            // A flat panel keeps its own shading where it runs into a bevel. On a
            // curve the other end knows better which way it faces.
            int Shade(int old,int to,Vector3 face)
            {
                int twin=Twin(old,to);
                if(Vector3.Dot(face,normal[old])<.998f || Vector3.Dot(normal[twin],normal[old])>.998f) return twin;
                foreach(int c in alike[to]) if(kindOf[c]==kindOf[old] && Vector3.Dot(normal[c],normal[old])>.9995f) return c;
                at.Add(where[to]);
                normal.Add(normal[old]);
                kindOf.Add(kindOf[old]);
                spot.Add(to);
                alike[to].Add(at.Count-1);
                return at.Count-1;
            }
            // How far the surface has already moved at each corner that is left.
            var moved=new float[count];
            var old=new List<(Vector3,int)>();
            var cover=new List<(Vector3,float,int)>();
            for(float slack=Slack;;slack*=1.3f)
            {
            while(queue.Count>0)
            {
                var next=queue.Min;
                queue.Remove(next);
                cost.Remove((next.from,next.to));
                var (_,u,v)=next;
                // A corner where very many faces meet is slow here and shades badly.
                bool fits=faces[u].Count+faces[v].Count<26;
                // The end of a surface only slides along itself.
                if(rim[u].Count>0 && (rim[u].Count!=2 || !rim[u].Contains(v))) continue;
                old.Clear();
                cover.Clear();
                Vector3 Face(int t,int swap) // with u moved to v, or as it is
                {
                    Vector3 a=where[spot[corner[t*3]]], b=where[spot[corner[t*3+1]]], c=where[spot[corner[t*3+2]]];
                    if(swap==0) a=where[v]; else if(swap==1) b=where[v]; else if(swap==2) c=where[v];
                    var n=Vector3.Cross(b-a,c-a).normalized;
                    int paint=kindOf[corner[t*3]];
                    if(swap==-2) old.Add((n,paint)); else cover.Add((n,(Nearest(where[u],a,b,c)-where[u]).magnitude,paint));
                    return n;
                }
                if(fits) foreach(int t in faces[u])
                {
                    if(gone[t]) continue;
                    int[] c={spot[corner[t*3]],spot[corner[t*3+1]],spot[corner[t*3+2]]};
                    var was=Face(t,-2);
                    if(Array.IndexOf(c,v)>=0) continue;
                    int k=Array.IndexOf(c,u);
                    if(Twin(corner[t*3+k],v)<0 || Vector3.Dot(was,Face(t,k))<.6f) { fits=false; break; }
                }
                if(!fits) continue;
                foreach(int t in faces[v])
                    if(!gone[t] && spot[corner[t*3]]!=u && spot[corner[t*3+1]]!=u && spot[corner[t*3+2]]!=u) Face(t,-1);
                // Every side that met in the old corner must still pass close by it.
                // Neither the wall beside a panel nor the sheet behind it will do.
                float off=0;
                foreach(var (n,paint) in old)
                {
                    float near=float.MaxValue;
                    foreach(var (m,d,other) in cover) if(other==paint && Vector3.Dot(n,m)>.8f) near=Mathf.Min(near,d);
                    off=Mathf.Max(off,near);
                }
                off+=moved[u];
                // The figure is a few pixels wide and can lose far more.
                bool person=finishes[kindOf[alike[u][0]]].part!=Hull;
                if(off>(person ? slack*4 : slack)) continue;
                moved[v]=Mathf.Max(moved[v],off);
                foreach(int t in faces[u])
                {
                    if(gone[t]) continue;
                    int k=0, has=-1;
                    for(int i=0;i<3;i++) { if(spot[corner[t*3+i]]==u) k=i; if(spot[corner[t*3+i]]==v) has=i; }
                    if(has>=0) { gone[t]=true; live--; continue; }
                    Vector3 p=where[spot[corner[t*3+(k+1)%3]]], q=where[spot[corner[t*3+(k+2)%3]]];
                    corner[t*3+k]=Shade(corner[t*3+k],v,Vector3.Cross(p-where[v],q-where[v]).normalized);
                    faces[v].Add(t);
                }
                faces[u].Clear();
                foreach(int x in rim[u])
                {
                    rim[x].Remove(u);
                    if(x==v || rim[x].Contains(v)) continue;
                    rim[x].Add(v);
                    rim[v].Add(x);
                }
                rim[u].Clear();
                for(int k=0;k<10;k++) sum[v*10+k]+=sum[u*10+k];
                faces[v].RemoveAll(t=>gone[t]);
                var around=new HashSet<int>();
                foreach(int t in faces[v]) for(int i=0;i<3;i++) around.Add(spot[corner[t*3+i]]);
                around.Remove(v);
                foreach(int w in around) { Offer(v,w); Offer(w,v); }
            }
            if(live<=Triangles) { Debug.Log($"TITLE surfaces moved by up to {slack*1000:F0} mm"); break; }
            for(int t=0;t<gone.Length;t++)
                if(!gone[t]) for(int i=0;i<3;i++) { int a=spot[corner[t*3+i]], b=spot[corner[t*3+(i+1)%3]]; Offer(a,b); Offer(b,a); }
            }
            var all=new List<int>();
            for(int t=0;t<gone.Length;t++) if(!gone[t]) all.AddRange(new[]{corner[t*3],corner[t*3+1],corner[t*3+2]});
            Debug.Log($"TITLE thinned to {all.Count/3}");
            return all;
        }

        static Vector3 Nearest(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
        {
            Vector3 ab=b-a, ac=c-a, ap=p-a, bp=p-b, cp=p-c;
            float d1=Vector3.Dot(ab,ap), d2=Vector3.Dot(ac,ap), d3=Vector3.Dot(ab,bp), d4=Vector3.Dot(ac,bp), d5=Vector3.Dot(ab,cp), d6=Vector3.Dot(ac,cp);
            if(d1<=0 && d2<=0) return a;
            if(d3>=0 && d4<=d3) return b;
            if(d6>=0 && d5<=d6) return c;
            float vc=d1*d4-d3*d2, vb=d5*d2-d1*d6, va=d3*d6-d5*d4;
            if(vc<=0 && d1>=0 && d3<=0) return a+ab*(d1/(d1-d3));
            if(vb<=0 && d2>=0 && d6<=0) return a+ac*(d2/(d2-d6));
            if(va<=0 && d4>=d3 && d5>=d6) return b+(c-b)*((d4-d3)/(d4-d3+d5-d6));
            float scale=1/(va+vb+vc);
            return a+ab*(vb*scale)+ac*(vc*scale);
        }

        // Three dim lamps mark the outside. All the others there would read as a
        // string of fairy lights from this far away.
        static void Lamps(List<Vector3> at,List<int> index,List<int> kindOf,List<Finish> finishes)
        {
            var (root,size)=Pieces(at,index);
            var outside=new List<int>();
            Physics.queriesHitBackfaces=true;
            foreach(int v in index)
            {
                int piece=root[v];
                if(finishes[kindOf[v]].glow.sqrMagnitude<1e-6f || outside.Contains(piece)) continue;
                var c=size[piece].center;
                bool room=true;
                foreach(var way in new[]{Vector3.up,Vector3.down})
                    room&=Physics.Raycast(c+way*.12f,way,3.2f);
                if(!room) outside.Add(piece);
            }
            Physics.queriesHitBackfaces=false;
            outside.Sort((a,b)=>size[a].center.z.CompareTo(size[b].center.z));
            // The side that the title shows keeps its first, middle and last lamp.
            var near=outside.FindAll(p=>size[p].center.x>0 && size[p].center.y<1.6f);
            var kept=near.Count<3 ? near : new List<int>{near[0],near[near.Count/2],near[^1]};
            Debug.Log($"TITLE {outside.Count} lamps outside, kept {string.Join(" ",kept.ConvertAll(p=>size[p].center.ToString("F1")))}");
            var dim=new Dictionary<(int,bool),int>();
            for(int v=0;v<kindOf.Count;v++)
            {
                if(finishes[kindOf[v]].glow.sqrMagnitude<1e-6f || !outside.Contains(root[v])) continue;
                var key=(kindOf[v],kept.Contains(root[v]));
                if(!dim.TryGetValue(key,out int other))
                {
                    var finish=finishes[kindOf[v]];
                    finish.glow*=key.Item2 ? .4f : 0;
                    if(!key.Item2) finish.albedo*=.15f;
                    dim[key]=other=finishes.Count;
                    finishes.Add(finish);
                }
                kindOf[v]=other;
            }
        }

        // How open the surface is around each corner. A corner often lies under the
        // edge of some trim, which would darken the whole panel, so look from a
        // little way into each face instead.
        static float[] Open(List<Vector3> at,List<Vector3> normal,List<int> back,List<int> faces,float lift,float reach)
        {
            int count=faces.Count;
            using var rays=new NativeArray<RaycastCommand>(count*Rays,Allocator.TempJob);
            using var hits=new NativeArray<RaycastHit>(count*Rays,Allocator.TempJob);
            var query=new QueryParameters(~0,false,QueryTriggerInteraction.Ignore,true);
            var orders=rays;
            var weight=new float[count];
            for(int i=0;i<count;i++)
            {
                int t=i-i%3;
                Vector3 a=at[back[faces[t]]], b=at[back[faces[t+1]]], c=at[back[faces[t+2]]], n=normal[back[faces[i]]];
                weight[i]=Vector3.Cross(b-a,c-a).magnitude+1e-7f;
                var from=Vector3.Lerp(at[back[faces[i]]],(a+b+c)/3,.35f)+n*lift;
                var turn=Quaternion.FromToRotation(Vector3.forward,n);
                for(int r=0;r<Rays;r++)
                {
                    float u=(r+.5f)/Rays, w=2.39996f*r+i*1.7f, s=Mathf.Sqrt(u);
                    orders[i*Rays+r]=new RaycastCommand(from,turn*new Vector3(s*Mathf.Cos(w),s*Mathf.Sin(w),Mathf.Sqrt(1-u)),query,reach);
                }
            }
            RaycastCommand.ScheduleBatch(rays,hits,256).Complete();
            var open=new float[back.Count];
            var total=new float[back.Count];
            for(int i=0;i<count;i++)
            {
                float sum=0;
                for(int r=0;r<Rays;r++)
                {
                    var hit=hits[i*Rays+r];
                    sum+=hit.colliderEntityId==default ? 1 : Mathf.SmoothStep(0,1,hit.distance/reach);
                }
                open[faces[i]]+=weight[i]*sum/Rays;
                total[faces[i]]+=weight[i];
            }
            for(int i=0;i<open.Length;i++) open[i]=total[i]>0 ? open[i]/total[i] : 1;
            return open;
        }

        static void Write(string file,List<Vector3> at,List<Vector3> normal,List<int> kindOf,List<int> index,List<Finish> finishes,Vector3 neck,Transform ship)
        {
            var solid=new List<int>();
            var glass=new List<int>();
            var used=new Dictionary<int,int>();
            var back=new List<int>();
            for(int i=0;i<index.Count;i+=3)
                for(int k=0;k<3;k++)
                {
                    int v=index[i+k];
                    if(!used.TryGetValue(v,out int n)) { used[v]=n=back.Count; back.Add(v); }
                    (finishes[kindOf[v]].glass ? glass : solid).Add(n);
                }
            int count=back.Count;
            var box=new Bounds(at[back[0]],Vector3.zero);
            foreach(int v in back) box.Encapsulate(at[v]);

            // Contact shade from a hemisphere of rays, first beyond the small trim
            // that lies on the hull and then right at the surface. Lamp light comes
            // from the cabin's own fixtures wherever one can see the other.
            var shade=Open(at,normal,back,solid,.07f,2.6f);
            var close=Open(at,normal,back,solid,.012f,.45f);
            var light=new Vector3[count];
            // The long lamps outside stay dark. They would light the hull like a stage.
            foreach(var lamp in Object.FindObjectsByType<Light>())
            {
                if(!lamp.isActiveAndEnabled || lamp.type==LightType.Directional || lamp.intensity<=0 || lamp.range>8) continue;
                var from=ship.InverseTransformPoint(lamp.transform.position);
                if(from.magnitude>game.Hull.Size.z) continue;
                var tint=lamp.color.linear;
                var power=new Vector3(tint.r,tint.g,tint.b)*lamp.intensity;
                if(lamp.useColorTemperature)
                {
                    var warm=Mathf.CorrelatedColorTemperatureToRGB(lamp.colorTemperature);
                    power=Vector3.Scale(power,new Vector3(warm.r,warm.g,warm.b));
                }
                var axis=ship.InverseTransformDirection(lamp.transform.forward);
                float outer=Mathf.Cos(lamp.spotAngle*.5f*Mathf.Deg2Rad), inner=Mathf.Cos(lamp.innerSpotAngle*.5f*Mathf.Deg2Rad);
                Debug.Log($"TITLE lamp {lamp.name} {from:F2} {power:F2} range {lamp.range:F1} {lamp.type}");
                for(int i=0;i<count;i++)
                {
                    var p=at[back[i]]+normal[back[i]]*.015f;
                    var to=from-p;
                    float d=to.magnitude;
                    if(d>lamp.range || d<.02f) continue;
                    float facing=Vector3.Dot(to/d,normal[back[i]]);
                    if(facing<=0) continue;
                    float gain=facing/Mathf.Max(.04f,d*d);
                    float edge=Mathf.Clamp01(1-Mathf.Pow(d/lamp.range,4));
                    gain*=edge*edge;
                    if(lamp.type==LightType.Spot) gain*=Mathf.Pow(Mathf.Clamp01((Vector3.Dot(axis,-to/d)-outer)/Mathf.Max(.001f,inner-outer)),2);
                    if(gain<=.0005f || Physics.Raycast(p,to/d,Mathf.Max(0,d-.12f))) continue;
                    light[i]+=power*gain;
                }
            }
            // Bright enough for the lit half of the cabin. Lamp housings clip.
            var bright=new List<float>();
            foreach(var l in light) if(l.sqrMagnitude>1e-5f) bright.Add(Mathf.Max(l.x,Mathf.Max(l.y,l.z)));
            bright.Sort();
            float scale=bright.Count==0 ? 1 : bright[(int)(bright.Count*.97f)];

            static byte B(float x) => (byte)Mathf.Clamp(Mathf.RoundToInt(x*255),0,255);
            static sbyte S(float x) => (sbyte)Mathf.Clamp(Mathf.RoundToInt(x*127),-127,127);
            using var writer=new BinaryWriter(File.Create(file));
            writer.Write(TitleHull.Magic);
            foreach(int n in new[]{count,solid.Count,glass.Count}) writer.Write(n);
            foreach(var v in new[]{box.center,box.extents,neck}) { writer.Write(v.x); writer.Write(v.y); writer.Write(v.z); }
            writer.Write(scale);
            for(int i=0;i<count;i++)
            {
                int v=back[i];
                var f=finishes[kindOf[v]];
                var p=at[v]-box.center;
                for(int k=0;k<3;k++) writer.Write((short)Mathf.RoundToInt(32767*p[k]/box.extents[k]));
                writer.Write((short)32767);
                for(int k=0;k<3;k++) writer.Write(S(normal[v][k]));
                writer.Write(S(0));
                // Square roots keep the dark end of eight bits.
                for(int k=0;k<3;k++) writer.Write(B(Mathf.Sqrt(Mathf.Max(0,f.albedo[k]))));
                writer.Write(B(shade[i]));
                for(int k=0;k<3;k++) writer.Write(B(Mathf.Sqrt(light[i][k]/scale)));
                writer.Write(B(f.rough));
                float glow=Mathf.Max(f.glow.x,Mathf.Max(f.glow.y,f.glow.z));
                writer.Write(B(f.metal));
                writer.Write(B(Mathf.Sqrt(Mathf.Min(1,glow/8))));
                writer.Write(f.part);
                writer.Write(B(close[i]));
            }
            foreach(int i in solid) writer.Write(i);
            foreach(int i in glass) writer.Write(i);
            Debug.Log($"TITLE wrote {file} {count} corners {solid.Count/3} solid {glass.Count/3} glass box {box.center:F2} {box.size:F2} scale {scale:F3}");
        }
    }
}
