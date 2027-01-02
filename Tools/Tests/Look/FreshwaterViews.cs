using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public static partial class LookViews
    {
        sealed class ReachMesh
        {
            readonly List<Vector3> points=new();
            readonly List<Vector4> data=new();
            readonly List<int> faces=new();

            internal void Grid(int columns,int rows,Func<float,float,(Vector3,Vector4)> sample)
            {
                for(int j=0;j<=rows;j++)
                for(int i=0;i<=columns;i++)
                {
                    var (p,d)=sample((float)i/columns,(float)j/rows);
                    int k=points.Count;
                    points.Add(p);
                    data.Add(d);
                    if(i==0 || j==0) continue;
                    int prev=k-columns-1;
                    faces.Add(prev-1); faces.Add(k-1); faces.Add(prev);
                    faces.Add(prev); faces.Add(k-1); faces.Add(k);
                }
            }

            internal Mesh Build(string label)
            {
                var mesh=new Mesh { name=label };
                mesh.SetVertices(points);
                mesh.SetUVs(0,data);
                mesh.SetTriangles(faces,0);
                Debug.Log($"LOOK freshwater {label} {points.Count} vertices {faces.Count/3} triangles");
                return mesh;
            }

            internal void Publish(Transform parent,string label,int queue)
            {
                var go=new GameObject(label);
                go.transform.SetParent(parent,false);
                var mesh=Build(label);
                mesh.bounds=new Bounds(mesh.bounds.center,mesh.bounds.size+Vector3.one*9);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var mat=new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Heliopause/Editor/Freshwater.shader"));
                mat.renderQueue=queue;
                go.AddComponent<MeshRenderer>().sharedMaterial=mat;
            }
        }

        static void Reach(Transform root,Unity.Mathematics.double3 origin,int seed,
            CragShapes shapes,Material basalt)
        {
            var bank=new GameObject("Sill").transform;
            bank.SetParent(root,false);
            var rock=new ReachMesh();
            var water=new ReachMesh();
            var fall=new ReachMesh();
            var spray=new ReachMesh();
            var rng=new System.Random(seed);
            float Unit()=>(float)rng.NextDouble();

            // Extend the stream over the first terrain triangle. The fractured
            // face retreats behind this edge, leaving the jet clear as it falls.
            float Lip(float x)=>Freshwater.Lip(x);
            const float halfSpill=2.5f;
            // Roll the submerged edge under the crest. Behind the broken
            // pillars the intact sill spans the gaps all the way to the bed.
            rock.Grid(160,48,(u,v)=>{
                float x=24*u-12;
                float bankRise=SmoothStep(0,1,(Abs(x)-2.15f)/1.1f);
                float cap=6.46f+.09f*Sin(3*x)+.04f*Cos(7*x)+bankRise*(1.2f+.26f*Sin(2*x));
                float rim=Lip(x)+.24f*Sin(2.8f*x);
                float d=2*v-1;
                float drop=Max(0,-d), run=Max(0,d);
                float y=cap-9*drop*drop-1.6f*run*run;
                float z=rim-1.28f*drop+5*run;
                return (new Vector3(x,y,z),Vector4.zero);
            });

            // Two resistant beds project downstream. Each catches the prior
            // jet partway back from its rim, leaving room for the water to fan out.
            const float pitch=2.05f;
            const float flight=Freshwater.ThrowDistance-2*pitch;
            float Height(int step)=>7-step*(7f/3);
            float Width(int step)=>halfSpill+step*1.15f;
            float Rim(int step,float x)=>Lip(x)-pitch*step;
            for(int step=1;step<=2;step++)
            {
                rock.Grid(128,32,(u,v)=>{
                    float x=16*u-8;
                    float edge=SmoothStep(0,1,(Abs(x)-Width(step)+.3f)/1.25f);
                    float split=.12f*Sin(4*x+step)+.06f*Cos(11*x);
                    float face=Max(0,1-2*v);
                    float back=Max(0,2*v-1);
                    float y=Height(step)-.32f+split+edge*(.62f+.31f*Sin(3*x))-4*face;
                    float z=Rim(step,x)+split+.14f*Sin(5*x+v*9)-.16f*face+2.65f*back;
                    return (new Vector3(x,y,z),Vector4.zero);
                });
            }

            // Use the same metre-scale triplanar stone and worn edges as CragField.
            var style=new MaterialPropertyBlock();
            void Stone(Mesh mesh,Vector3 at,Quaternion turn,Vector3 scale,int form,float foot,float wet)
            {
                var go=new GameObject(mesh.name);
                go.transform.SetParent(bank,false);
                go.transform.SetLocalPositionAndRotation(at,turn);
                go.transform.localScale=scale;
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                go.AddComponent<MeshCollider>().sharedMesh=mesh;
                var draw=go.AddComponent<MeshRenderer>();
                draw.sharedMaterial=basalt;
                style.SetVector("_CragLook",new Vector4(1,Unit(),wet,form));
                style.SetVector("_CragFoot",new Vector4(0,0,(float)origin.y+foot,scale.x));
                draw.SetPropertyBlock(style);
            }
            var shelf=rock.Build("Wet ledge");
            shelf.RecalculateNormals();
            var colors=new Color32[shelf.vertexCount];
            Array.Fill(colors,new Color32(195,32,0,255));
            shelf.colors32=colors;
            Stone(shelf,Vector3.zero,Quaternion.identity,Vector3.one,CragShapes.FirstBoulder,6.7f,1);

            // Fit a whole jointed outcrop on each bank. Smaller fallen blocks
            // close the gap under the lip without cutting a plane into the stone.
            void Shoulder(int side,int form,float inner,float z,float bottom,float top,float width)
            {
                var mesh=shapes[form,0];
                var turn=Quaternion.Euler(0,Unit()*360,0);
                var bounds=new Bounds(Vector3.zero,Vector3.zero);
                foreach(var p in mesh.vertices) bounds.Encapsulate(turn*p);
                float horizontal=width/bounds.size.x;
                float vertical=(top-bottom)/bounds.size.y;
                var at=new Vector3(side*(inner+width*.5f)-bounds.center.x*horizontal,
                    bottom-bounds.min.y*vertical,z-bounds.center.z*horizontal);
                Stone(mesh,at,turn,new Vector3(horizontal,vertical,horizontal),form,Max(0,bottom),.85f);
            }
            void Boulder(float x,float z,float w,float lift)
            {
                int form=CragShapes.FirstBoulder+rng.Next(CragShapes.Boulders);
                var o=origin;
                float bed=OceanWorld.TryFloor(o.x+x,o.z+z,out float floor)
                    ? floor-(float)o.y : Freshwater.Bed(x,z);
                var turn=Quaternion.Euler(Unit()*25,Unit()*360,Unit()*25);
                Stone(shapes[form,0],new Vector3(x,bed+lift,z),turn,Vector3.one*w,form,
                    Max(bed,Freshwater.Level(z)),.95f);
            }
            for(int side=-1;side<=1;side+=2)
            {
                Shoulder(side,side<0?0:1,3.65f,0,-3,side<0?10.6f:9.5f,11);
                Shoulder(side,side<0?3:4,8,-2,-3,8.6f,10);
                Shoulder(side,CragShapes.FirstBlock+rng.Next(CragShapes.Blocks),4.9f,-4,-2,4.9f,5);
                Shoulder(side,CragShapes.FirstBlock+rng.Next(CragShapes.Blocks),2.53f,.35f,3.5f,8.3f,4.7f);
                Boulder(side*3.55f,2,1.65f,.3f);
                for(int i=0;i<38;i++)
                {
                    float z=-4-Unit()*20;
                    Boulder(side*((z>-8?5.6f:4)+Unit()*10),z,.26f+1.9f*Unit(),0);
                }
                for(int i=0;i<26;i++)
                {
                    float z=2+Unit()*26;
                    Boulder(Freshwater.Centre(z)+side*(1.25f+Unit()*3),z,.25f+Unit()*.83f,.16f);
                }
            }

            // The floor uses four-metre triangles. Read that same surface for
            // extinction, so a shallow bank shows through right to the shore.
            void Sheet(bool upper)
            {
                water.Grid(upper?96:100,upper?120:108,(u,v)=>{
                    float run=upper?34*v:34*(v-1);
                    float across=2*u-1;
                    float spread=SmoothStep(0,1,run/5);
                    float x=upper?Freshwater.Centre(Max(0,run-1.45f*(1-spread)))*spread+across*Lerp(halfSpill,5,spread):across*17;
                    float z=upper?run+Lip(x)*(1-spread):run;
                    float y=upper ? Freshwater.Level(Max(0,z)) : Freshwater.Level(Min(-.001f,z));
                    var o=origin;
                    if(!OceanWorld.TryFloor(o.x+x,o.z+z,out float ground))
                        ground=(float)o.y+Freshwater.Bed(x,z);
                    if(upper) ground=Lerp((float)o.y+6.46f,ground,SmoothStep(0,1,run/3));
                    return (new Vector3(x,y,z),new Vector4(upper?1:0,(float)o.y+y-ground,across,upper?-run/Freshwater.ThrowDistance:0));
                });
            }
            Sheet(false);
            Sheet(true);
            water.Publish(root,"Stream and pool",3000);
            for(int step=0;step<3;step++)
            {
                float top=Height(step), bottom=Height(step+1);
                float width=Width(step), landing=width+.35f;
                fall.Grid(96,28,(u,v)=>{
                    float across=2*u-1;
                    float x=across*Lerp(width,landing,v);
                    float z=Rim(step,x)-flight*v+.07f*Sin(41*u)*v*(1-v);
                    float y=Lerp(top,bottom,v*v);
                    return (new Vector3(x,y,z),new Vector4(1,.54f,across,v));
                });
                if(step<2)
                {
                    fall.Grid(96,12,(u,v)=>{
                        float across=2*u-1;
                        float x=across*Lerp(landing,Width(step+1),v);
                        float z=Rim(step,x)-Lerp(flight,pitch,v);
                        float y=bottom+.09f*Sin(PI*v)*(1+.4f*Sin(33*u));
                        return (new Vector3(x,y,z),new Vector4(2,.32f,across,(v-1)*.32f));
                    });
                }
                int count=step==2?320:160;
                for(int i=0;i<count;i++)
                {
                    float x=(2*Unit()-1)*landing;
                    var p=new Vector3(x,bottom+.04f,Rim(step,x)-flight-.25f*Unit());
                    float phase=Unit();
                    spray.Grid(1,1,(u,v)=>(p,new Vector4(i<count/12?4:3,phase,2*u-1,2*v-1)));
                }
            }
            fall.Publish(root,"Staircase falls",3001);
            spray.Publish(root,"Mist and spray",3002);
        }

        [LookView("staircase-falls")]
        static IEnumerator StaircaseFalls(Vector3 spot,Vector3 light) => FreshwaterSquare(false,poolOnly:true);

        [LookView("freshwater")]
        static IEnumerator FreshwaterView(Vector3 spot,Vector3 light) => FreshwaterSquare(false);

        [LookView("freshwater-cost")]
        static IEnumerator FreshwaterCost(Vector3 spot,Vector3 light) => FreshwaterSquare(true);

        // Add the four groups in order, then reverse the order of the trials.
        // This holds the land, lighting and camera still through each comparison.
        static IEnumerator ReachCost(Transform root)
        {
            var draws=new GameObject[root.childCount];
            for(int k=0;k<draws.Length;k++) draws[k]=root.GetChild(k).gameObject;
            var timing=new FrameTiming[1];
            var times=new List<double>[draws.Length+1];
            for(int i=0;i<times.Length;i++) times[i]=new List<double>();
            yield return Frames(90);
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            for(int round=0;round<8;round++)
            for(int i=0;i<times.Length;i++)
            {
                int count=round%2==0?i:draws.Length-i;
                for(int k=0;k<draws.Length;k++) draws[k].SetActive(k<count);
                for(int frame=0;frame<32;frame++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(frame>=10 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                        times[count].Add(timing[0].gpuFrameTime);
                }
            }
            double previous=0;
            for(int i=0;i<times.Length;i++)
            {
                var samples=times[i];
                if(samples.Count==0) throw new InvalidOperationException("No GPU time received");
                samples.Sort();
                double ms=samples[samples.Count/2];
                string label=i==0?"Bare":draws[i-1].name;
                Debug.Log($"LOOK freshwater Low {Screen.width}x{Screen.height} {label} GPU median {ms:F3} ms added {ms-previous:F3} ms n={samples.Count}");
                previous=ms;
            }
        }

        [LookView("freshwater-live")]
        static IEnumerator FreshwaterLive(Vector3 spot,Vector3 light) => FreshwaterSquare(false,live:true);

        // Send the real suit over the body channel. The other pilot uses a
        // different origin and heading, and samples water from that deck.
        static void ReachObserver(string label)
        {
            var deck=game.CaptureShip();
            var body=deck;
            body.Stand(deck,false);
            var packet=CrewWire.Writer(256);
            CrewFrame.Body(packet.Write(),ref body);
            var reader=new CrewWire();
            CrewFrame received=default;
            CrewFrame.Body(reader.Read(packet.Written.ToArray()),ref received);
            if(!reader.Ok || !received.Grounded) throw new InvalidOperationException("No crew position at "+label);
            var other=deck;
            var o=Freshwater.Origin;
            other.Latitude=(o.x+25)/OceanWorld.Radius;
            other.Longitude=(o.z-8)/OceanWorld.Radius;
            other.Altitude=o.y+3;
            other.Rotation=Quaternion.Euler(0,73,0);
            received.Settle(other);
            var p=other.Rotation*received.Feet;
            var water=new SeaState();
            var air=game.weather.Airflow;
            water.Sample(other.Latitude*OceanWorld.Radius,other.Longitude*OceanWorld.Radius,air,air.SeaTime);
            float surface=water.Surface(p,out float column)-OpenOcean.Draft;
            float seen=Max(0,Min(column,surface-(float)other.Altitude-p.y));
            float here=game.Waters.Depth(game.transform.position);
            Debug.Log($"LOOK freshwater {label} feet {here:F3} guest {seen:F3} {Feet()}");
            if(Abs(here-seen)>.01f) throw new InvalidOperationException("Crew depth differs at "+label);
        }

        static IEnumerator ReachLanding(Transform root)
        {
            var o=Freshwater.Origin;
            Call(game,"SetStation",Expedition.Station.Helm);
            groundEast=o.x;
            groundNorth=o.z-26;
            Drop(1.5f,.5f,Quaternion.identity,false);
            game.enabled=true;
            for(int i=0;i<300;i++)
            {
                root.SetPositionAndRotation(Place(o.x,o.z,(float)o.y),Quaternion.Inverse(game.Rotation));
                yield return Frames(1);
                if(game.Local.Seated) break;
            }
            float wet=0;
            for(int i=0;i<4;i++)
                if(Legs.Sole(i,out var shoe)) wet=Max(wet,game.Waters.Depth(shoe));
            Debug.Log($"LOOK freshwater Swift seated {game.Local.Seated} load {game.Local.StrutLoad:F2} deepest shoe {wet:F2} speed {game.Local.ContactSpeed:F2}");
            Call(game,"SetStation",Expedition.Station.Walking);
            game.Wear(Outfit.Field);
            Helmet(false);
            Vector3 P(float x,float y,float z)=>root.TransformPoint(x,y,z);
            var surge=new Surge();
            float Flow(float x,float z)=>game.Waters.Flow(P(x,Freshwater.Level(z),z),ref surge,1f/30).magnitude;
            float pool=Flow(0,-12),outlet=Flow(0,-24),bank=Flow(15,-24);
            float fetch=OceanWorld.Coast(o.x,o.z-12).y;
            Debug.Log($"LOOK freshwater current pool {pool:F2} outlet {outlet:F2} bank {bank:F2} pool fetch {fetch:F3}");
            if(pool>0 || outlet<.49f || bank>0 || fetch>0) throw new InvalidOperationException("Freshwater flow or swell");
            Board(P(0,-.55f,-21),0,0);
            yield return Frames(35);
            ReachObserver("wading");
            bool wading=game.Feet.Water>.05f && !game.Feet.Swimming;
            Board(P(0,-2.55f,-12),0,-4);
            using var friend=new CrewSuit(game,1);
            var at=P(.76f,-2.32f,-9);
            var facing=root.rotation*Quaternion.Euler(0,205,0);
            for(int i=0;i<12;i++)
            {
                friend.Show(at,facing,0,Vector3.zero,false,false,1f/30,outside:true);
                yield return Frames(1);
            }
            ReachObserver("swimming");
            bool swimming=game.Feet.Swimming && game.Waters.Eye>0 && Shader.GetGlobalVector("_DiveOptics").w>0;
            if(!game.Local.Seated || wet<=0 || !wading || !swimming)
                throw new InvalidOperationException($"Freshwater landing, wading or swimming failed, dive {Shader.GetGlobalVector("_DiveOptics")}");
            yield return new WaitForEndOfFrame();
            Save("freshwater-dive");
        }

        [LookView("freshwater-sound")]
        static IEnumerator FreshwaterSound(Vector3 spot,Vector3 light) => FreshwaterSquare(false,soundOnly:true);

        // Only the preview owns these sources. Destroying the reach stops all three.
        static AudioSource ReachVoice(Transform root,string label,string take,Vector3 point,float near,float gain)
        {
            var clip=AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Heliopause/Audio/Resources/Freshwater/{take}.ogg");
            if(!clip) throw new InvalidOperationException($"Missing {take}");
            var voice=new GameObject(label).AddComponent<AudioSource>();
            voice.transform.SetParent(root,false);
            voice.transform.localPosition=point;
            voice.clip=clip;
            voice.loop=true;
            voice.spatialBlend=1;
            voice.dopplerLevel=0;
            voice.rolloffMode=AudioRolloffMode.Logarithmic;
            voice.minDistance=near;
            voice.volume=gain;
            return voice;
        }

        [LookView("fall-air")]
        static IEnumerator FallAir(Vector3 spot,Vector3 light) => FreshwaterSquare(false,fallAir:true);

        static IEnumerator FallAirCost()
        {
            // In the warm afternoon only the jet supplies mist. Hold every
            // draw, including the moving spray, while switching that channel.
            var air=Shader.GetGlobalVector("_DampAir");
            var dry=air;
            dry.y=0;
            Debug.Log($"LOOK fall air wood {air.x} water {air.y} morning {game.weather.Damp.Mist}");
            if(air.x<=0 || air.y!=1 || game.weather.Damp.Mist!=0)
                throw new InvalidOperationException("Expected afternoon waterfall mist alone");
            var timing=new FrameTiming[1];
            bool measure=Environment.GetEnvironmentVariable("HELIOPAUSE_SHARED")=="0";
            var samples=new[]{new List<double>(),new List<double>()};
            for(int round=0;round<(measure?8:1);round++)
            for(int i=0;i<2;i++)
            {
                int on=(i+round)%2;
                Shader.SetGlobalVector("_DampAir",on==1?air:dry);
                if(!measure)
                {
                    yield return Frames(12);
                    Save(on==1?"fall-air":"fall-air-before");
                    continue;
                }
                for(int frame=-10;frame<22;frame++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(frame>=0 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                        samples[on].Add(timing[0].gpuFrameTime);
                }
            }
            Shader.SetGlobalVector("_DampAir",air);
            if(!measure) yield break;
            foreach(var list in samples) list.Sort();
            double Median(int i)=>samples[i][samples[i].Count/2];
            Debug.Log($"LOOK fall air Low {Screen.width}x{Screen.height} GPU median {Median(1):F3} ms without {Median(0):F3} ms n={samples[1].Count}");
        }

        static IEnumerator FreshwaterSquare(bool timing,bool soundOnly=false,bool fallAir=false,bool live=false,bool poolOnly=false)
        {
            if(ReliefMap.Revision!=3) throw new InvalidOperationException("Freshwater preview requires land 3");
            using var shapes=new CragShapes();
            var basalt=new Material(Resources.Load<Shader>("Crag"));
            basalt.CopyMatchingPropertiesFromMaterial(game.weather.Rock);
            basalt.enableInstancing=true;
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.Revision++;
            game.Settings=low;
            PictureOptions.Forced=true;
            yield return Frames(4);
            PictureOptions.Forced=false;
            Helmet(false);
            game.enabled=false;
            typeof(Expedition).GetMethod("MoveSite",Instance).Invoke(game,new object[]{7u});
            var site=LandingSite.Current;
            double east=Math.Round(site.East/4)*4,north=Math.Round(site.North/4)*4+60;
            float level=Max(6,OceanWorld.Height(east,north));
            Freshwater.Origin=new Unity.Mathematics.double3(east,level,north);
            var root=new GameObject("Test reach");
            int capture=Time.captureFramerate;
            float volume=AudioListener.volume;
            bool recording=false;
            try
            {
                // MoveSite may reuse already published tiles from the starting bay.
                game.weather.RebuildTerrain(ReliefMap.Revision);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                var plants=game.weather.GetComponent<FloraField>();
                for(int k=0;k<150;k++)
                {
                    game.weather.Simulate(game,1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                plants.Refresh(true);
                root.transform.SetPositionAndRotation(Place(east,north,level),Quaternion.Inverse(game.Rotation));
                if(OceanWorld.TryFloor(east,north-12,out float floor))
                    Debug.Log($"LOOK freshwater published pool bed {floor-level:F2}");
                shapes.Ready(true);
                Reach(root.transform,Freshwater.Origin,731,shapes,basalt);
                Vector3 P(float x,float y,float z)=>root.transform.TransformPoint(x,y,z);
                var up=root.transform.up;
                Debug.Log($"LOOK freshwater Low {east},{level},{north} pool bed {OceanWorld.Height(east,north-12)-level:F2}");
                if(live) { yield return ReachLanding(root.transform); yield break; }
                var eye=P(-5,1.65f,-21);
                var aim=P(0,3,-3);
                if(poolOnly)
                {
                    yield return Still("staircase-falls",eye,aim,up,43);
                    yield break;
                }
                if(fallAir)
                {
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye,up));
                    game.eyes.fieldOfView=51;
                    yield return Frames(90);
                    while(ShaderUtil.anythingCompiling) yield return Frames(1);
                    yield return FallAirCost();
                    yield break;
                }
                if(timing)
                {
                    var from=eye;
                    game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(aim-from,up));
                    game.eyes.fieldOfView=51;
                    yield return ReachCost(root.transform);
                    foreach(Transform group in root.transform) group.gameObject.SetActive(true);
                }
                else if(!soundOnly)
                {
                    yield return Still("freshwater-rapids",P(-4,11.55f,16),P(1,7.6f,5),up,54);
                    yield return Still("freshwater-lip",P(6,10.1f,5),P(-1,5,-4),up,58);
                    yield return Still("freshwater-pool",eye,aim,up,51);
                }
                Time.captureFramerate=24;
                game.eyes.fieldOfView=51;
                using var film=new MediaEncoder(Path.Combine(Folder,"freshwater.mp4"),
                    new VideoTrackAttributes { width=1280,height=720,frameRate=new MediaRational(24),includeAlpha=false },
                    new AudioTrackAttributes { sampleRate=new MediaRational(AudioSettings.outputSampleRate),channelCount=2 });
                recording=AudioRenderer.Start();
                if(!recording) throw new InvalidOperationException("Missing audio renderer");
                AudioListener.volume=game.Settings.volume;
                var plunge=ReachVoice(root.transform,"Pool impact","Plunge",new Vector3(0,0,-5.2f),8,.9f);
                var lip=ReachVoice(root.transform,"Crest","Rapids",new Vector3(0,7,0),3,.48f);
                var brook=ReachVoice(root.transform,"Rapids","Rapids",Vector3.zero,5,.88f);
                // A quieter wash over the lip, offset from the burble between stones.
                lip.time=lip.clip.length*.47f;
                lip.pitch=.87f;
                plunge.Play();
                lip.Play();
                brook.Play();
                var image=new Texture2D(1280,720,TextureFormat.RGBA32,false);
                for(int k=0;k<(soundOnly?192:96);k++)
                {
                    var from=Vector3.Lerp(eye,P(-4,1.65f,-16),SmoothStep(0,1,k/95f));
                    if(k>=96)
                    {
                        from=P(-4,11.55f,Lerp(16,12,SmoothStep(0,1,(k-96)/95f)));
                        aim=P(1,7.6f,5);
                    }
                    game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(aim-from,up));
                    // One moving source follows the reach alongside the listener.
                    float z=Clamp(root.transform.InverseTransformPoint(from).z,6,24);
                    brook.transform.localPosition=new Vector3(Freshwater.Centre(z),Freshwater.Level(z),z);
                    yield return Frames(1);
                    int n=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var samples=new NativeArray<float>(2*n,Allocator.Temp);
                    if(n==0 || !AudioRenderer.Render(samples) || !film.AddSamples(samples))
                        throw new InvalidOperationException("Missing freshwater sound");
                    var prior=RenderTexture.active;
                    var copy=RenderTexture.GetTemporary(1280,720,0,RenderTextureFormat.ARGB32);
                    if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(GameViewTarget(),copy,new Vector2(1,-1),Vector2.up);
                    else Graphics.Blit(GameViewTarget(),copy);
                    RenderTexture.active=copy;
                    image.ReadPixels(new Rect(0,0,1280,720),0,0);
                    RenderTexture.active=prior;
                    RenderTexture.ReleaseTemporary(copy);
                    if(!film.AddFrame(image)) throw new InvalidOperationException("Missing waterfall frame");
                }
                UnityEngine.Object.Destroy(image);
            }
            finally
            {
                if(recording) AudioRenderer.Stop();
                AudioListener.volume=volume;
                Freshwater.Origin=default;
                game.weather.RebuildTerrain(ReliefMap.Revision);
                Time.captureFramerate=capture;
                UnityEngine.Object.Destroy(root);
                UnityEngine.Object.Destroy(basalt);
                game.enabled=true;
            }
        }
    }
}
