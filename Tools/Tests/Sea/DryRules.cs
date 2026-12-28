#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // HELIOPAUSE_LOOK_VIEWS=dry-checks floats the ship through many waves and poses and
    // looks at it from the helm, the deck, outside and below. Five rules hold for the
    // sea that the camera draws. It never lies inside the ship. Where it lies over a
    // deck, water has had the time and a way to run there over the rim. It ends on a
    // deck in a clear film, not in a cut through opaque sea. Beside the hull it stands as
    // high as the sea does, with no shards that climb the glass. And it leaves no hole
    // around the ship. The ship itself is measured here with rays against its triangles,
    // not with the maps the game uses.
    public static partial class DryChecks
    {
        const int Solid=31;
        const float Plan=.125f, Flow=8, Memory=10, Slack=.05f;
        static readonly List<GameObject> walls=new();
        // The game takes any mesh with a collider for ground, so these stand only while
        // the clock stands too.
        static GameObject yard;
        static readonly int Mask=1<<Solid;

        // The camera's own depth, after the sea was drawn.
        sealed class Tap : ScriptableRenderPass
        {
            internal RTHandle into, seen;
            sealed class Data { internal TextureHandle from; }
            internal Tap() => renderPassEvent=RenderPassEvent.AfterRenderingTransparents+5;
            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var resources=frame.Get<UniversalResourceData>();
                void Copy(TextureHandle from,RTHandle to)
                {
                    using var builder=graph.AddRasterRenderPass<Data>("Copy for the dry checks",out var data);
                    data.from=from;
                    builder.UseTexture(from,AccessFlags.Read);
                    builder.SetRenderAttachment(graph.ImportTexture(to),0);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc(static (Data data,RasterGraphContext context) =>
                        Blitter.BlitTexture(context.cmd,data.from,new Vector4(1,1,0,0),0,false));
                }
                Copy(resources.activeDepthTexture,into);
                Copy(resources.activeColorTexture,seen);
            }
        }

        static Tap tap;
        static void Enqueue(ScriptableRenderContext _,Camera camera)
        {
            if(camera==game.eyes) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(tap);
        }

        static float[] Depth(out int width,out int height)
        {
            var from=tap.into.rt;
            (width,height)=(from.width,from.height);
            var read=AsyncGPUReadback.Request(from,0);
            read.WaitForCompletion();
            return read.GetData<float>().ToArray();
        }

        static Color[] Light()
        {
            var read=AsyncGPUReadback.Request(tap.seen.rt,0,TextureFormat.RGBAFloat);
            read.WaitForCompletion();
            return read.GetData<Color>().ToArray();
        }

        static void Enclose(KestrelModel model,SternGate gate)
        {
            walls.Clear();
            yard=new GameObject("Walls");
            var parts=new List<(Mesh mesh,Matrix4x4 pose)>();
            void Take(Transform root)
            {
                foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
                    if(ShipDetail.PhysicalMesh(filter) is {} mesh && mesh.isReadable) parts.Add((mesh,filter.transform.localToWorldMatrix));
            }
            if(model)
            {
                foreach(var part in model.Parts) parts.Add((part.Mesh,Matrix4x4.identity));
                // The leaves of a hull with a plan are parts of its model.
                if(gate is CargoRamp) Take(gate.Root);
            }
            else { Take(game.damage.skin.transform); Take(game.avionics.transform); }
            foreach(var (mesh,pose) in parts)
            {
                // A line of bolts cannot hide or hold any water.
                if(mesh.bounds.size.sqrMagnitude<.04f) continue;
                var wall=new GameObject("Wall") { layer=Solid };
                wall.transform.SetParent(yard.transform,false);
                wall.transform.SetPositionAndRotation(pose.GetPosition(),pose.rotation);
                wall.transform.localScale=pose.lossyScale;
                var shape=wall.AddComponent<MeshCollider>();
                shape.cookingOptions=MeshColliderCookingOptions.UseFastMidphase;
                shape.sharedMesh=mesh;
                walls.Add(wall);
            }
            Physics.SyncTransforms();
        }

        static readonly Vector3[] Around=Sphere(32);
        static Vector3[] Sphere(int n)
        {
            var way=new Vector3[n];
            for(int i=0;i<n;i++)
            {
                float y=1-(2*i+1f)/n, r=Mathf.Sqrt(1-y*y), a=i*2.399963f;
                way[i]=new(r*Mathf.Cos(a),y,r*Mathf.Sin(a));
            }
            return way;
        }

        // In a room or in the metal nearly every way out ends at a wall. A joint may
        // let a ray or two pass.
        static bool Within(Vector3 p)
        {
            int free=0;
            foreach(var way in Around)
                if(!Physics.Raycast(p,way,45,Mask) && ++free>3) return false;
            return true;
        }

        // The lowest open deck over the plan of the ship, by rays from above.
        static int wide, deep;
        static Vector2 corner;
        static float[] floor, reached;
        // Panes and rounded sides, which hold no water of their own.
        static bool[] flank;
        static void SurveyDecks()
        {
            var box=new Bounds();
            foreach(var wall in walls) box.Encapsulate(wall.GetComponent<Collider>().bounds);
            corner=new(box.min.x-1,box.min.z-1);
            (wide,deep)=(Mathf.CeilToInt((box.size.x+2)/Plan),Mathf.CeilToInt((box.size.z+2)/Plan));
            floor=new float[wide*deep];
            reached=new float[wide*deep];
            for(int z=0;z<deep;z++)
            for(int x=0;x<wide;x++)
            {
                var at=Column(x,z);
                floor[x+z*wide]=float.NegativeInfinity;
                reached[x+z*wide]=float.NegativeInfinity;
                float y=box.max.y+1, above=y;
                for(int k=0;k<60 && Physics.Raycast(new Vector3(at.x,y,at.y),Vector3.down,out var hit,y-box.min.y+1,Mask);k++)
                {
                    float top=hit.point.y;
                    if(above-top>.35f && !Within(new(at.x,top+.12f,at.y))) floor[x+z*wide]=top;
                    above=top;
                    y=top-.002f;
                }
            }
            flank=new bool[wide*deep];
            for(int z=1;z<deep-1;z++)
            for(int x=1;x<wide-1;x++)
                foreach(int step in new[]{-1,1,-wide,wide})
                    flank[x+z*wide]|=floor[x+z*wide+step]>-90 && floor[x+z*wide]-floor[x+z*wide+step]>.16f;
            int on=0;
            foreach(float f in floor) if(f>-90) on++;
            Debug.Log(FormattableString.Invariant($"LOOK dry survey {walls.Count} parts, {on*Plan*Plan:F0} m2 of deck in {wide} x {deep} columns"));
        }

        static Vector2 Column(int x,int z) => corner+new Vector2(x+.5f,z+.5f)*Plan;
        static readonly SeaState open=new();
        static Texture2D wake;
        // Leaves out the wake while a pose is only being looked for.
        static bool flat;

        // The drawn sea in ship metres over one column, with the swell the hull itself makes.
        static float Level(Vector2 at,float guess)
        {
            var pose=game.Rotation;
            float rise=(pose*Vector3.up).y;
            // On its side a column runs along the water, and on its back it runs down.
            rise=Mathf.Sign(rise)*Mathf.Max(.3f,Mathf.Abs(rise));
            float y=guess;
            for(int k=0;k<3;k++)
            {
                var p=pose*new Vector3(at.x,y,at.y);
                float swell=open.Surface(p,out float depth)-game.Local.Position.y-OpenOcean.Draft;
                if(wake && !flat) swell+=wake.GetPixelBilinear(p.x/48+.5f,p.z/48+.5f).r;
                y+=(swell-p.y)/rise;
            }
            return y;
        }

        // How far a point stands above the drawn sea.
        static float Above(Vector3 at)
        {
            var p=game.Rotation*at;
            float swell=open.Surface(p,out float _)-game.Local.Position.y-OpenOcean.Draft;
            if(wake) swell+=wake.GetPixelBilinear(p.x/48+.5f,p.z/48+.5f).r;
            return p.y-swell;
        }

        // Water may stand higher than the sea only where a deck beside it could have held it.
        static bool Held(Vector3 p)
        {
            const int Beside=4;
            int x=Mathf.FloorToInt((p.x-corner.x)/Plan), z=Mathf.FloorToInt((p.z-corner.y)/Plan);
            for(int b=-Beside;b<=Beside;b++)
            for(int a=-Beside;a<=Beside;a++)
            {
                if(x+a<0 || z+b<0 || x+a>=wide || z+b>=deep) continue;
                int c=x+a+(z+b)*wide;
                if(floor[c]>-90 && !flank[c] && floor[c]<p.y+.1f && p.y-floor[c]<1.6f) return true;
            }
            return false;
        }

        // The first place where a line of sight should meet the open sea, clear of the ship.
        static bool Meets(Vector3 eye,Vector3 end,out Vector3 at)
        {
            const float Step=.5f;
            at=default;
            var way=end-eye;
            float reach=Mathf.Min(way.magnitude,60);
            way.Normalize();
            for(float s=Step;s<reach+Step;s+=Step)
            {
                float far=Mathf.Min(s,reach), near=s-Step;
                if(Above(eye+way*far)>=0) continue;
                for(int k=0;k<8;k++)
                {
                    float middle=(near+far)*.5f;
                    if(Above(eye+way*middle)<0) far=middle; else near=middle;
                }
                at=eye+way*far;
                // Near the end of the line the ship itself or the bed may hide it.
                return reach-far>.4f && (at-centre).sqrMagnitude<26*26 && !Physics.CheckSphere(at,.2f,Mask) && !Within(at) &&
                    !Physics.Raycast(at+Vector3.up*.05f,Vector3.down,3,Mask);
            }
            return false;
        }

        static void ReadSea()
        {
            var air=game.weather.Airflow;
            open.Sample(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,air,air.SeaTime);
            if(Shader.GetGlobalTexture("_SeaWake") is not RenderTexture field) return;
            if(!wake) wake=new Texture2D(field.width,field.height,TextureFormat.RGBAHalf,false,true) { wrapMode=TextureWrapMode.Clamp };
            var active=RenderTexture.active;
            RenderTexture.active=field;
            wake.ReadPixels(new Rect(0,0,field.width,field.height),0,0);
            wake.Apply();
            RenderTexture.active=active;
        }

        // Where water could have run by now: over the rim wherever the sea stood higher,
        // and on from there no faster than a flood runs.
        static float clock;
        static int Spill(float dt)
        {
            ReadSea();
            clock+=dt;
            int over=0;
            for(int z=1;z<deep-1;z++)
            for(int x=1;x<wide-1;x++)
            {
                int c=x+z*wide;
                if(!(floor[c]>-90)) continue;
                bool rim=false;
                foreach(int n in new[]{c-1,c+1,c-wide,c+wide}) rim|=!(floor[n]>-90);
                if(!rim) continue;
                // The drawn sea is a coarser grid than this one, and may stand a little higher.
                if(Level(Column(x,z),floor[c])<floor[c]-Slack) continue;
                reached[c]=clock;
                over++;
            }
            // A side that rises out of the sea is wet as high as the sea stands. Nothing has
            // to run anywhere for that.
            for(bool more=over>0;more;)
            {
                more=false;
                for(int z=1;z<deep-1;z++)
                for(int x=1;x<wide-1;x++)
                {
                    int c=x+z*wide;
                    if(!(floor[c]>-90) || reached[c]==clock) continue;
                    foreach(int n in new[]{c-1,c+1,c-wide,c+wide})
                    {
                        if(reached[n]!=clock || !(floor[c]-floor[n]>.3f*Plan) || Level(Column(x,z),floor[c])<floor[c]-Slack) continue;
                        reached[c]=clock;
                        more=true;
                        break;
                    }
                }
            }
            for(int k=Mathf.CeilToInt(dt*Flow/Plan);k>0;k--)
            {
                var before=(float[])reached.Clone();
                for(int z=1;z<deep-1;z++)
                for(int x=1;x<wide-1;x++)
                {
                    int c=x+z*wide;
                    if(!(floor[c]>-90)) continue;
                    foreach(int n in new[]{c-1,c+1,c-wide,c+wide,c-wide-1,c-wide+1,c+wide-1,c+wide+1})
                        reached[c]=Mathf.Max(reached[c],before[n]);
                }
            }
            return over;
        }

        // The sea beside a sloping flank lies over metal too, but on no deck.
        static bool Aboard(Vector3 p)
        {
            int x=Mathf.FloorToInt((p.x-corner.x)/Plan), z=Mathf.FloorToInt((p.z-corner.y)/Plan);
            return x>=0 && z>=0 && x<wide && z<deep && Mathf.Abs(floor[x+z*wide]-p.y)<.12f && !flank[x+z*wide];
        }

        // The deck below, also from a ledge above it.
        static float Foot(Vector3 p)
        {
            int x=Mathf.FloorToInt((p.x-corner.x)/Plan), z=Mathf.FloorToInt((p.z-corner.y)/Plan);
            float low=p.y;
            for(int b=-4;b<=4;b++)
            for(int a=-4;a<=4;a++)
                if(x+a>=0 && z+b>=0 && x+a<wide && z+b<deep && floor[x+a+(z+b)*wide]>-90) low=Mathf.Min(low,floor[x+a+(z+b)*wide]);
            return low;
        }

        static bool Reachable(Vector3 p,int margin=1)
        {
            int x=Mathf.FloorToInt((p.x-corner.x)/Plan), z=Mathf.FloorToInt((p.z-corner.y)/Plan);
            for(int b=-margin;b<=margin;b++)
            for(int a=-margin;a<=margin;a++)
                if(x+a>=0 && z+b>=0 && x+a<wide && z+b<deep && clock-reached[x+a+(z+b)*wide]<Memory) return true;
            return false;
        }

        // How strongly the sea changes the picture where it is a film on the deck, and
        // where it is a hand deep and more.
        static readonly List<float> thin=new(), thick=new();
        static void Film(float depth,Color with,Color without)
        {
            float change=Mathf.Abs(with.r-without.r)+Mathf.Abs(with.g-without.g)+Mathf.Abs(with.b-without.b);
            if(depth is >0 and <.015f) thin.Add(change);
            else if(depth>.12f) thick.Add(change);
        }

        static float Middle(List<float> of)
        {
            of.Sort();
            return of.Count>0?of[of.Count/2]:0;
        }

        // Another player's ship is being looked at. Its decks lie elsewhere.
        static bool away;
        static Vector3 centre;
        static int looks, seen, hunted, wrong, dryPlates;
        static readonly List<string> faults=new();

        // Two pictures of one moment, with the sea and without it.
        static IEnumerator Judge(string label,Vector3 eye,Vector3 target,float fov,int share=2500)
        {
            var lens=game.eyes;
            lens.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            lens.fieldOfView=fov;
            var sea=game.weather.sea.GetComponent<MeshRenderer>();
            yield return frames(2);
            var with=Depth(out int width,out int height);
            var wet=Light();
            var back=(GL.GetGPUProjectionMatrix(lens.projectionMatrix,false)*lens.worldToCameraMatrix).inverse;
            sea.enabled=false;
            yield return frames(2);
            var without=Depth(out _,out _);
            var bare=Light();
            sea.enabled=true;
            int inside=0, dry=0, stray=0, holes=0, sought=0, sampled=0;
            Vector3 first=default;
            var random=new System.Random(looks);
            Vector3 Place(int x,int y,float z)
            {
                var q=back*new Vector4((x+.5f)/width*2-1,(y+.5f)/height*2-1,z,1);
                return new Vector3(q.x,q.y,q.z)/q.w;
            }
            // Away from the ship each pixel must lie on the known sea, or this measures nothing.
            var misses=new List<float>();
            for(int k=0;k<24*share && sampled<share;k++)
            {
                int x=random.Next(width), y=random.Next(height), at=x+y*width;
                if(!(with[at]>without[at])) continue;
                var p=Place(x,y,with[at]);
                if((p-Place(x,y,without[at])).sqrMagnitude<4e-6f || (p-centre).sqrMagnitude>40*40) continue;
                if((p-centre).sqrMagnitude>26*26) { misses.Add(Mathf.Abs(Above(p))); continue; }
                sampled++;
                // Judge a hand's breadth nearer to the eye, so that a wave which
                // only touches the plate does not count.
                var near=p+(eye-p).normalized*.05f;
                bool deep=Within(p) && Within(near);
                bool still=false;
                if(!deep && !away && Physics.Raycast(p+Vector3.up*.01f,Vector3.down,out var hit,1.5f,Mask) && Aboard(hit.point) && !Within(p))
                {
                    // A deck pressed well under fills however it likes.
                    still=p.y-hit.point.y>.03f && !Reachable(p) && Level(new(p.x,p.z),p.y)-Foot(p)<.3f;
                    // Along a sloping side the open sea ends in foam. The film belongs on a level plate.
                    if(Mathf.Abs(hit.normal.y)>.94f) Film(p.y-hit.point.y,wet[at],bare[at]);
                }
                bool loose=!deep && !still && !away && Above(p)>.15f && !Held(p);
                if(!deep && !still && !loose) continue;
                if(inside+dry+stray==0) first=p;
                if(deep) inside++; else if(still) dry++; else stray++;
            }
            // Through a pane the immersed glass takes over from the sea, so look for holes
            // from outside only.
            bool outside=!Within(eye) && Above(eye)>.3f;
            for(int k=0;k<4*share && outside && sought<share/6;k++)
            {
                int x=random.Next(width), y=random.Next(height), at=x+y*width;
                var end=Place(x,y,Mathf.Max(without[at],1e-5f));
                if((eye-centre).magnitude>60 || !Meets(eye,end,out var meets)) continue;
                sought++;
                if(with[at]>without[at]) continue;
                if(inside+dry+stray+holes==0) first=meets;
                holes++;
            }
            // The same question asked of the deck. Each plate in sight that no water has
            // reached, though the sea outside stands above it, must be seen bare. The front
            // of a sheet is drawn soft over a third of a metre, so stay that far from it.
            int plates=0, hidden=0;
            for(int c=0;c<floor.Length && !away;c++)
            {
                if(!(floor[c]>-90) || flank[c]) continue;
                var plate=new Vector3(Column(c%wide,c/wide).x,floor[c],Column(c%wide,c/wide).y);
                float over=Level(new(plate.x,plate.z),plate.y)-plate.y;
                if(over is <.08f or >.28f || Reachable(plate,3)) continue;
                // Where the sea stands deep in a trough right beside it there is no rim to cross.
                if(plate.y+over-Foot(plate)>.6f) continue;
                var spot=lens.WorldToViewportPoint(plate);
                if(spot.z<0 || spot.x is <0 or >=1 || spot.y is <0 or >=1) continue;
                // Rows run the same way as in Place.
                int x=(int)(spot.x*width), y=Row(plate), at=x+y*width;
                if((Place(x,y,without[at])-plate).sqrMagnitude>.12f*.12f) continue;
                plates++;
                var p=Place(x,y,with[at]);
                if(with[at]>without[at] && p.y-plate.y>.03f && !Reachable(p) && Foot(p)>-90 && Aboard(new(p.x,plate.y,p.z)))
                {
                    if(inside+dry+stray+holes+hidden==0) first=p;
                    hidden++;
                }
            }
            int Row(Vector3 at)
            {
                var q=back.inverse*new Vector4(at.x,at.y,at.z,1);
                return Mathf.Clamp((int)((q.y/q.w*.5f+.5f)*height),0,height-1);
            }
            dryPlates+=plates;
            looks++;
            misses.Sort();
            if(misses.Count>50 && misses[misses.Count/2]>.25f) Fault($"{label} puts the sea {misses[misses.Count/2]:F2} m from where it is");
            seen+=sampled;
            hunted+=sought;
            // A few pixels are a joint that the rays found and water would not, or the lip
            // of a rim that the sea just touches. The game knows a rim to one cell, so a
            // strip of a few plates beside it may get wet a little early.
            bool bad=inside>Mathf.Max(5,sampled/300) || dry>Mathf.Max(8,sampled/150) || hidden>Mathf.Max(9,plates/10) ||
                stray>Mathf.Max(3,sampled/500) || holes>Mathf.Max(3,sought/100);
            if(bad) wrong++;
            string line=string.Format(CultureInfo.InvariantCulture,"LOOK dry {0} {1}: {2} sea pixels by the ship, {3} inside it, {4} on a deck no water reached, over {5} of {6} dry plates, {7} astray, {8} of {9} missing{10}",
                bad?"FAULT":"ok",label,sampled,inside,dry,hidden,plates,stray,holes,sought,
                inside+dry+hidden+stray+holes>0?FormattableString.Invariant($" first at {first:F2}, sea {Level(new(first.x,first.z),first.y):F2}, deck {Foot(first):F2}"):"");
            Debug.Log(line);
            if(!bad) yield break;
            faults.Add(line);
            if(faults.Count>6) yield break;
            // The last picture drawn is the one without the sea.
            yield return frames(2);
            save("fault-"+label);
        }

        static IEnumerator Views(string label,Vector3? at=null)
        {
            game.enabled=false;
            Time.timeScale=0;
            yard.SetActive(true);
            Physics.SyncTransforms();
            float bow=game.weather.sea ? BowAt() : 13;
            yield return Judge(label+"-helm",new(-.56f,1.66f,bow-4.8f),new(0,.6f,bow),64);
            yield return Judge(label+"-bow",new(2.2f,3.4f,bow+3),new(0,.2f,bow-2.5f),60);
            if(game.Model && game.Model.Type.Stern) yield return Judge(label+"-hold",new(.6f,1.7f,-10.2f),new(0,.9f,-17),70);
            yield return Judge(label+"-port",new(-15,4,6),new(0,.4f,0),60);
            yield return Judge(label+"-stern",new(6,5,-24),new(0,.6f,-9),58);
            yield return Judge(label+"-above",new(.5f,17,1),new(0,0,0),70);
            yield return Judge(label+"-below",new(-7,-3.2f,9),new(0,.2f,3),66);
            // Low enough to look in under a visor.
            if(at is {} spot && !Within(spot+Vector3.up*.3f) && !Within(spot+new Vector3(spot.x<0?-1.6f:1.6f,1.5f,1.2f)))
                yield return Judge(label+"-near",spot+new Vector3(spot.x<0?-1.6f:1.6f,1.5f,1.2f),spot,70);
            yard.SetActive(false);
            Time.timeScale=1;
        }

        static float BowAt()
        {
            float bow=0;
            for(int z=0;z<deep;z++) if(floor[wide/2+z*wide]>-90) bow=corner.y+z*Plan;
            return bow;
        }

        static IEnumerator Check()
        {
            var size=game.eyes;
            tap=new Tap { into=RTHandles.Alloc(new RenderTexture(size.pixelWidth,size.pixelHeight,0,RenderTextureFormat.RFloat)),
                seen=RTHandles.Alloc(new RenderTexture(size.pixelWidth,size.pixelHeight,0,RenderTextureFormat.ARGBFloat)) };
            RenderPipelineManager.beginCameraRendering+=Enqueue;
            bool backfaces=Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces=true;
            Enclose(game.Model,game.CargoRamp);
            SurveyDecks();
            if(!Within(new Vector3(0,1.4f,3))) Fault("the cabin of the reference survey is open");
            yard.SetActive(false);
            // A picture must not differ from the next one by the jitter of the lens.
            var lens=game.eyes.GetUniversalAdditionalCameraData();
            lens.antialiasing=AntialiasingMode.None;
            // A room that leaks in the game's own survey would fill with sea.
            var own=typeof(OpenOcean).GetProperty("Decks",Any)?.GetValue(game.weather.sea);
            var hull=own?.GetType().GetProperty("Own",Any).GetValue(own);
            for(float z=-16;hull!=null && z<=BowAt()-3;z+=1)
            {
                var p=new Vector3(0,1.4f,z);
                float depth=(float)hull.GetType().GetMethod("Distance",Any).Invoke(hull,new object[]{p});
                yard.SetActive(true);
                Physics.SyncTransforms();
                bool room=Within(p) && Within(p+Vector3.right*.4f) && Within(p+Vector3.left*.4f);
                yard.SetActive(false);
                if(room && depth>-.1f) Fault($"the room at {p:F1} is open to the sea, {depth:F2} m from the hull");
            }
            if(game.Model && game.Model.Type.Stern) yield return Owned();
            yield return Dams();
            yield return Waves();
            yield return Poses();
            if(game.Model) yield return Neighbour();
            Physics.queriesHitBackfaces=backfaces;
            RenderPipelineManager.beginCameraRendering-=Enqueue;
            Object.Destroy(yard);
            Debug.Log($"LOOK dry result {game.Hull.Name}: {looks} views, {seen} sea pixels, {hunted} lines of sight, {wrong} views at fault");
            float film=Middle(thin), body=Middle(thick);
            Debug.Log(FormattableString.Invariant($"LOOK dry film: the last centimetre changes the deck by {film:F3} over {thin.Count} pixels, deep water by {body:F3} over {thick.Count}"));
            // In clear water over a dark deck neither end can be seen, and there is no line.
            if(thin.Count>=100 && film>.6f*body && film>.1f) Fault($"the sea ends on the deck in a cut line, {film:F3} against {body:F3} in deep water over {thin.Count} pixels");
            Debug.Log($"LOOK dry plates: {dryPlates} seen that no water had reached");
            if(decked && dryPlates<100) Fault($"only {dryPlates} dry plates were in sight");
            if(looks<60 || seen<50000) Fault($"only {looks} views and {seen} sea pixels were judged");
            if(hunted<3000) Fault($"only {hunted} lines of sight were judged");
            if(wrong>0) Fault($"{wrong} of {looks} views show the sea where no water can be. First: {faults[0]}");
        }

        static void Fault(string text) => Debug.LogError("DRY "+text);

        static void Forget()
        {
            Array.Fill(reached,float.NegativeInfinity);
            clock=0;
        }

        static void Hold(float height,Quaternion pose,float seconds)
        {
            var here=Shots[0];
            game.Local.ManualEntry(here.latitude,here.longitude,height,Vector3.zero);
            game.StopTurn(pose);
            game.weather.Airflow.Follow(here.clock+seconds,0,OceanWorld.Point(here.latitude,here.longitude));
        }

        // The two moments the owner sent in, from his own seat.
        static IEnumerator Owned()
        {
            for(int k=0;k<2;k++)
            {
                var shot=Shots[k];
                Forget();
                for(int i=180;i>=0;i--)
                {
                    Stand(shot,-(i+1)/30f);
                    Settle(1/30f);
                    yield return frames(1);
                    Spill(1/30f);
                }
                Time.timeScale=0;
                yard.SetActive(true);
                Physics.SyncTransforms();
                yield return Judge("shot-"+shot.name,shot.eye,shot.eye+shot.look*Vector3.forward,64,20000);
                yard.SetActive(false);
                Time.timeScale=1;
            }
        }

        // The ship comes down dry into a sea that stands over part of its rim. A few
        // frames later the water can only be near that part, though the sea outside
        // stands above the whole deck. A ship without such a deck has nothing to show here.
        static bool decked;
        static IEnumerator Dams()
        {
            const int Beats=4;
            const float Beat=1/30f;
            int found=0;
            for(int k=0;k<1500 && found<8;k++)
            {
                var random=new System.Random(k);
                float R(float a,float b) => a+(b-a)*(float)random.NextDouble();
                float height=R(-.7f,.5f), seconds=R(0,300);
                var pose=Quaternion.Euler(R(-5,5),0,R(-8,8));
                Hold(height,pose,seconds);
                ReadSea();
                Forget();
                flat=true;
                if(Spill(Beats*Beat)<4) { flat=false; continue; }
                int far=0;
                var middle=Vector3.zero;
                for(int z=1;z<deep-1;z++)
                for(int x=1;x<wide-1;x++)
                {
                    int c=x+z*wide;
                    if(!(floor[c]>-90)) continue;
                    var at=Column(x,z);
                    float gap=Level(at,floor[c])-floor[c];
                    if(gap is >.08f and <.28f && !Reachable(new Vector3(at.x,0,at.y),3) && !flank[c] && gap+floor[c]-Foot(new(at.x,floor[c],at.y))<.28f)
                    {
                        far++;
                        middle+=new Vector3(at.x,floor[c],at.y);
                    }
                }
                flat=false;
                if(far*Plan*Plan<1.5f) continue;
                found++;
                // Dry off high above, longer than any water stays aboard.
                for(int i=0;i<140;i++) { Hold(height+12,pose,seconds); Settle(.1f); yield return frames(1); }
                Forget();
                for(int i=0;i<Beats;i++) { Hold(height,pose,seconds+i*Beat); Settle(Beat); yield return frames(1); Spill(Beat); }
                yield return Views($"dam{found}",middle/far);
            }
            decked=found>0;
            Debug.Log($"LOOK dry {found} poses with the sea over part of the rim");
        }

        // Afloat in a gale, left to itself.
        static IEnumerator Waves()
        {
            foreach(var (name,weather,moments) in new[]{("swell",WeatherPreset.Live,8),("gale",WeatherPreset.Squall,12)})
            {
                Hold(0,Quaternion.identity,0);
                Settle(1/30f);
                game.weather.DebugPanel.Set(game,weather);
                Forget();
                for(int i=0;i<moments;i++)
                {
                    game.enabled=true;
                    for(int k=0;k<(i==0?150:37);k++) { yield return frames(1); Spill(1/30f); }
                    var euler=game.Rotation.eulerAngles;
                    Debug.Log(FormattableString.Invariant($"LOOK dry {name}{i} height {game.Local.Position.y:F2} pitch {Mathf.DeltaAngle(0,euler.x):F1} roll {Mathf.DeltaAngle(0,euler.z):F1} afloat {game.Afloat} sea clock {game.weather.Airflow.Seconds:F1}"));
                    yield return Views(name+i);
                }
            }
            game.enabled=false;
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
        }

        // Thrown about: pressed under, on its side, over, and lifting off with a full deck.
        static IEnumerator Poses()
        {
            foreach(var (name,height,pitch,roll,rise) in new[]{("sunk",-2.6f,0f,0f,0f),("nose",-1.2f,14f,0f,0f),("stern",-1.2f,-13f,4f,0f),
                ("rail",-.8f,0f,24f,0f),("side",-.4f,3f,82f,0f),("over",.6f,0f,172f,0f),("rising",-1.6f,0f,3f,2.2f)})
            {
                Forget();
                for(int i=0;i<75;i++)
                {
                    Hold(height+rise*i/30f,Quaternion.Euler(pitch,0,roll),i/30f);
                    Settle(1/30f);
                    yield return frames(1);
                    Spill(1/30f);
                }
                yield return Views(name);
            }
        }

        // CrewTracks does this for a real crew.
        static void Announce(Vector3 at,Quaternion turn,KestrelModel model)
        {
            var decks=typeof(OpenOcean).GetProperty("Decks",Any)?.GetValue(game.weather.sea);
            decks?.GetType().GetMethod("Peer",Any).Invoke(decks,new object[]{7,at,turn,model});
        }

        // A ship of the other kind beside this one, as another player's is drawn.
        static IEnumerator Neighbour()
        {
            var berth=new GameObject("Other ship").transform;
            var model=KestrelModel.Load(berth,game.Model.Type==ShipType.Sounder ? ShipType.Kestrel : ShipType.Sounder);
            berth.gameObject.SetActive(false);
            var ports=KestrelDrives.BuildPorts(model,model.transform);
            var ship=new CrewShip(game,model);
            Object.Destroy(yard);
            Enclose(model,ship.Stern);
            yard.SetActive(false);
            float longest=0;
            var offset=new Vector3(19,.2f,7);
            var turn=Quaternion.Euler(-4,37,6);
            for(int i=0;i<90;i++)
            {
                Hold(-.3f,Quaternion.identity,i/30f);
                offset.y=-.3f+.4f*Mathf.Sin(i*.05f);
                ship.Show(offset,turn,true,0,0,1/30f);
                Announce(offset,turn,model);
                ReadSea();
                float begun=Time.realtimeSinceStartup;
                Settle(1/30f);
                longest=Mathf.Max(longest,Time.realtimeSinceStartup-begun);
                yield return frames(1);
            }
            Debug.Log(FormattableString.Invariant($"LOOK dry a second type of ship cost one frame {longest*1000:F1} ms"));
            away=true;
            centre=offset;
            yard.transform.SetPositionAndRotation(offset,turn);
            game.enabled=false;
            Time.timeScale=0;
            yard.SetActive(true);
            Physics.SyncTransforms();
            Vector3 At(float x,float y,float z) => offset+turn*new Vector3(x,y,z);
            yield return Judge("peer-helm",At(-.56f,1.66f,10.8f),At(0,.4f,15),64);
            yield return Judge("peer-side",At(-14,4,9),At(0,.4f,2),60);
            yield return Judge("peer-bow",At(4,3.4f,20),At(0,.3f,12),60);
            save("peer");
            yard.SetActive(false);
            yard.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            away=false;
            centre=Vector3.zero;
            Time.timeScale=1;
            ship.Dispose();
            ports.Dispose();
            Object.Destroy(berth.gameObject);
        }
    }
}
#endif
