using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // The washroom mirror: what one picture costs, what opening the door costs
    // and how it looks. "mirror" runs all of it, "machinery" looks aft.
    public static partial class LookViews
    {
        static readonly Vector3 Vanity=new(-3.457f,1.538f,-3.552f);

        static void StandFacing(Vector3 feet,Vector3 target)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=feet;
            motor.enabled=true;
            Physics.SyncTransforms();
            var look=Quaternion.LookRotation(target-(feet+Vector3.up*1.62f)).eulerAngles;
            Face(look.y,Mathf.DeltaAngle(0,look.x));
        }

        static void Washroom(bool open) => typeof(Joinery).GetMethod("SetWet",Instance).Invoke(game.joinery,new object[]{open});

        static float Middle(List<float> all)
        {
            if(all.Count==0) return 0;
            all.Sort();
            return all[all.Count/2];
        }

        sealed class FrameClock
        {
            public readonly List<float> Wall=new(), Main=new(), Render=new(), Gpu=new();
            readonly FrameTiming[] timing=new FrameTiming[1];
            long last=Stopwatch.GetTimestamp();

            public void Tick()
            {
                long now=Stopwatch.GetTimestamp();
                Wall.Add((now-last)*1000f/Stopwatch.Frequency);
                last=now;
                FrameTimingManager.CaptureFrameTimings();
                if(FrameTimingManager.GetLatestTimings(1,timing)==0) return;
                Main.Add((float)timing[0].cpuMainThreadFrameTime);
                Render.Add((float)timing[0].cpuRenderThreadFrameTime);
                if(timing[0].gpuFrameTime>0) Gpu.Add((float)timing[0].gpuFrameTime);
            }
        }

        // Open the door from the lobby and look in, frame by frame.
        static IEnumerator Doorway(string label)
        {
            StandFacing(new(-.35f,.05f,-3.4f),Vanity);
            yield return Frames(30);
            var clock=new FrameClock();
            for(int i=0;i<20;i++) { yield return Frames(1); clock.Tick(); }
            Washroom(true);
            for(int i=0;i<90;i++) { yield return Frames(1); clock.Tick(); }
            var before=clock.Wall.GetRange(1,19);
            var after=clock.Wall.GetRange(20,90);
            float rest=Middle(before), worst=after.Max();
            Debug.Log(FormattableString.Invariant($"LOOK mirror {label}: rest {rest:F1} ms, worst frame after the door {worst:F1} ms at {after.IndexOf(worst)}, main {clock.Main.Max():F1} render {clock.Render.Max():F1} gpu {clock.Gpu.DefaultIfEmpty().Max():F1}"));
            Debug.Log("LOOK mirror "+label+" frames "+string.Join(" ",clock.Wall.Skip(1).Select(x=>x.ToString("F0"))));
            Washroom(false);
            yield return Frames(60);
        }

        static IEnumerator Mirror()
        {
            var mirror=UnityEngine.Object.FindAnyObjectByType<WetMirror>();
            if(!mirror) throw new InvalidOperationException("No vanity mirror");
            QualitySettings.maxQueuedFrames=1;
            yield return Doorway("first door");
            yield return Doorway("second door");
            Washroom(true);
            yield return Frames(60);
            var due=typeof(WetMirror).GetField("nextFrame",Instance);
            foreach(var (place,feet) in new[]{("basin",new Vector3(-2.35f,.05f,-3.55f)),("door",new Vector3(-1.35f,.05f,-3.4f)),("lobby",new Vector3(-.35f,.05f,-3.4f)),
                ("near",new Vector3(-2.72f,.05f,-3.4f))})
            {
                StandFacing(feet,Vanity);
                yield return Frames(30);
                Save("mirror-"+place);
                // Alternate short blocks, because other work shares the machine.
                FrameClock off=new(), on=new();
                var counts=new Dictionary<string,(ProfilerRecorder recorder,double off,double on)>();
                const string span="UniversalRenderPipeline.RenderSingleCameraInternal: Vanity reflection";
                using var here=new ProfilerRecorder(span,1,ProfilerRecorderOptions.StartImmediately|ProfilerRecorderOptions.SumAllSamplesInFrame|ProfilerRecorderOptions.CollectOnlyOnCurrentThread|ProfilerRecorderOptions.WrapAroundWhenCapacityReached);
                using var all=new ProfilerRecorder(span,1,ProfilerRecorderOptions.StartImmediately|ProfilerRecorderOptions.SumAllSamplesInFrame|ProfilerRecorderOptions.WrapAroundWhenCapacityReached);
                using var card=new ProfilerRecorder(span,1,ProfilerRecorderOptions.StartImmediately|ProfilerRecorderOptions.SumAllSamplesInFrame|ProfilerRecorderOptions.GpuRecorder|ProfilerRecorderOptions.WrapAroundWhenCapacityReached);
                List<float> mains=new(), threads=new(), cards=new();
                foreach(var name in new[]{"Draw Calls Count","SetPass Calls Count","Triangles Count","Shadow Casters Count"})
                    counts[name]=(ProfilerRecorder.StartNew(ProfilerCategory.Render,name),0,0);
                for(int block=0;block<16;block++)
                {
                    bool draw=block%2==1;
                    due.SetValue(mirror,draw ? 0d : double.PositiveInfinity);
                    yield return Frames(6);
                    (draw?on:off).Tick();
                    due.SetValue(mirror,draw ? 0d : double.PositiveInfinity);
                    for(int i=0;i<20;i++)
                    {
                        if(draw)
                        {
                            due.SetValue(mirror,0d);
                        }
                        yield return Frames(1);
                        (draw?on:off).Tick();
                        if(draw) { mains.Add(here.LastValue/1e6f); threads.Add((all.LastValue-here.LastValue)/1e6f); cards.Add(card.LastValue/1e6f); }
                        foreach(var name in counts.Keys.ToArray())
                        {
                            var c=counts[name];
                            if(draw) c.on+=c.recorder.LastValue/160.0; else c.off+=c.recorder.LastValue/160.0;
                            counts[name]=c;
                        }
                    }
                }
                due.SetValue(mirror,0d);
                string Pair(List<float> a,List<float> b) => FormattableString.Invariant($"{Middle(a):F2}>{Middle(b):F2}");
                Debug.Log(FormattableString.Invariant($"LOOK mirror cost {place}: wall {Pair(off.Wall,on.Wall)} main {Pair(off.Main,on.Main)} render {Pair(off.Render,on.Render)} gpu {Pair(off.Gpu,on.Gpu)} | camera main {Middle(mains):F2} thread {Middle(threads):F2} gpu {Middle(cards):F2} | ")+
                    string.Join(", ",counts.Select(c=>FormattableString.Invariant($"{c.Key} {c.Value.off:F0}>{c.Value.on:F0}"))));
                foreach(var c in counts.Values) c.recorder.Dispose();
            }
            yield return Paces(mirror);
            yield return Company(mirror);
            yield return Lamps();
            yield return Hatch();
            StandFacing(new(-2.35f,.05f,-3.55f),Vanity);
            yield return Frames(10);
            Inside((Camera)typeof(WetMirror).GetField("lens",Instance).GetValue(mirror));
        }

        // Pictures drawn at rest, and while the door behind the viewer travels.
        static IEnumerator Paces(WetMirror mirror)
        {
            var drawn=typeof(WetMirror).GetProperty("Drawn",Instance);
            StandFacing(new(-2.35f,.05f,-3.55f),Vanity);
            yield return Frames(30);
            foreach(var (name,open) in new[]{("rest",true),("closing door",false),("opening door",true)})
            {
                Washroom(open);
                yield return Frames(1);
                int from=(int)drawn.GetValue(mirror), frames=0;
                var clock=Stopwatch.StartNew();
                do { yield return Frames(1); if(++frames==10 && name!="rest") Save("mirror-"+name.Replace(' ','-')); }
                while(name=="rest" ? frames<90 : game.joinery.WetAperture is >0 and <1);
                int pictures=(int)drawn.GetValue(mirror)-from;
                Debug.Log(FormattableString.Invariant($"LOOK mirror pace {name}: {pictures} pictures in {frames} frames, {frames/clock.Elapsed.TotalSeconds:F0} frames/s"));
            }
        }

        // A second suit in the doorway, which shows in the glass in every frame.
        static IEnumerator Company(WetMirror mirror)
        {
            var drawn=typeof(WetMirror).GetProperty("Drawn",Instance);
            StandFacing(new(-2.35f,.05f,-3.55f),Vanity);
            yield return Frames(30);
            var at=game.suit.position+new Vector3(1.75f,0,.35f);
            var guest=UnityEngine.Object.Instantiate(game.suit.gameObject,at,game.suit.rotation);
            foreach(var part in guest.GetComponentsInChildren<MeshRenderer>()) part.shadowCastingMode=ShadowCastingMode.On;
            yield return Frames(60);
            int from=(int)drawn.GetValue(mirror);
            yield return Frames(60);
            Debug.Log($"LOOK mirror pace company: {(int)drawn.GetValue(mirror)-from} pictures in 60 frames");
            Save("mirror-company");
            UnityEngine.Object.Destroy(guest);
            yield return Frames(5);
        }

        // The glass and the same lamps with the head turned, circuit by circuit.
        static IEnumerator Lamps()
        {
            foreach(string circuit in new[]{"Washroom","Cabin"})
            {
                game.systems.Toggle(circuit);
                StandFacing(new(-2.35f,.05f,-3.55f),Vanity);
                yield return Frames(90);
                Save("mirror-no-"+circuit.ToLowerInvariant());
                StandFacing(new(-2.35f,.05f,-3.55f),new(0,2.1f,-3.4f));
                yield return Frames(60);
                Save("mirror-no-"+circuit.ToLowerInvariant()+"-turned");
                game.systems.Toggle(circuit);
            }
            yield return Frames(60);
        }

        // Daylight in the hatch behind the viewer, then the hatch itself.
        static IEnumerator Hatch()
        {
            var open=typeof(Expedition).GetField("open",Instance);
            open.SetValue(game,true);
            yield return Frames(150);
            StandFacing(new(-2.35f,.05f,-3.55f),Vanity);
            yield return Frames(45);
            Save("mirror-hatch");
            StandFacing(new(-2.72f,.05f,-3.4f),Vanity);
            yield return Frames(45);
            Save("mirror-hatch-near");
            StandFacing(new(-2.35f,.05f,-3.55f),new(3.5f,1.3f,-4f));
            yield return Frames(60);
            Save("mirror-hatch-turned");
            open.SetValue(game,false);
            yield return Frames(150);
        }

        // The open hatch over deep water. It leaves the site, so it runs alone.
        static IEnumerator MirrorSea()
        {
            Washroom(true);
            typeof(Expedition).GetField("open",Instance).SetValue(game,true);
            yield return Frames(150);
            var random=new System.Random(5);
            double east=0, north=0;
            for(int i=0;i<30000 && (i==0 || OceanWorld.ChartHeight(east,north) is >-12 or <-40);i++)
                (east,north)=((random.NextDouble()-.5)*400000,(random.NextDouble()-.5)*400000);
            var mirror=UnityEngine.Object.FindAnyObjectByType<WetMirror>();
            var picture=(RenderTexture)((UniversalRenderPipeline.SingleCameraRequest)typeof(WetMirror).GetField("request",Instance).GetValue(mirror)).destination;
            var sea=game.weather.sea.gameObject;
            var means=new Color[2];
            foreach(var (label,feet,target,wet) in new[]{("mirror-sea",new Vector3(-2.72f,.05f,-3.4f),Vanity,true),("mirror-dry",new(-2.72f,.05f,-3.4f),Vanity,false),
                ("mirror-sea-turned",new(-2.35f,.05f,-3.55f),new(3.5f,1.3f,-4f),true)})
            {
                game.enabled=true;
                StandFacing(feet,target);
                yield return Frames(3);
                game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,9,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.enabled=false;
                if(!game.weather.DebugPanel.Set(game,WeatherPreset.Clear)) throw new InvalidOperationException("Clear weather unavailable");
                for(int i=0;i<200;i++) { game.weather.Simulate(game,1f/30); sea.SetActive(wet); yield return Frames(1); }
                Debug.Log($"LOOK {label} land {(game.eyes.cullingMask>>Sightlines.Landscape&1)!=0} sea {(game.eyes.cullingMask>>Sightlines.Sea&1)!=0} in the eyes");
                Save(label);
                if(label=="mirror-sea-turned") continue;
                var copy=new Texture2D(picture.width,picture.height,TextureFormat.RGBAFloat,false,true);
                RenderTexture.active=picture;
                copy.ReadPixels(new Rect(0,0,picture.width,picture.height),0,0);
                RenderTexture.active=null;
                var pixels=copy.GetPixels();
                foreach(var c in pixels) means[wet?0:1]+=c/pixels.Length;
                for(int i=0;i<pixels.Length;i++) pixels[i]=pixels[i].gamma;
                copy.SetPixels(pixels);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(Folder,label+"-hatch.png"),copy.EncodeToPNG());
                UnityEngine.Object.Destroy(copy);
            }
            sea.SetActive(true);
            Debug.Log($"LOOK mirror-sea the hatch reads {means[0]:F3} over the sea and {means[1]:F3} without it");
            if(Mathf.Abs(means[0].grayscale-means[1].grayscale)<.01f) Debug.LogError("The mirror lost the sea behind the hatch");
        }

        // What the reflection camera has to consider, heaviest first.
        static void Inside(Camera lens)
        {
            var planes=GeometryUtility.CalculateFrustumPlanes(lens);
            var seen=new List<(long triangles,string name)>();
            foreach(var part in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
            {
                if(!part.enabled || !part.gameObject.activeInHierarchy || (lens.cullingMask>>part.gameObject.layer&1)==0 || !GeometryUtility.TestPlanesAABB(planes,part.bounds)) continue;
                var mesh=part.GetComponent<MeshFilter>()?.sharedMesh;
                if(!mesh) continue;
                long n=0;
                for(int i=0;i<mesh.subMeshCount;i++) n+=mesh.GetIndexCount(i)/3;
                seen.Add((n,FormattableString.Invariant($"{n} {part.name} [{part.sharedMaterial?.name}] {part.bounds.min:F1} {part.bounds.max:F1}")));
            }
            seen.Sort((a,b)=>b.triangles.CompareTo(a.triangles));
            var line=new StringBuilder($"LOOK mirror frustum near {lens.nearClipPlane:F2} far {lens.farClipPlane:F2} holds {seen.Count} renderers {seen.Sum(s=>s.triangles)} triangles");
            Debug.Log(line.ToString());
            foreach(var s in seen.Take(30)) Debug.Log("LOOK mirror  "+s.name);
        }

        // The owner's view: by the washroom door, through to the machinery. The
        // log says how bright the machines are in the picture from each place,
        // and what changes that.
        static IEnumerator Machinery()
        {
            float plane=EngineeringDoorPlane;
            var bay=game.Bay.Door;
            if(!bay.Open) bay.Toggle();
            yield return Frames(90);
            var target=new Vector3(.25f,1.0f,-8.6f);
            foreach(var (place,eye) in new[]{("salon",new Vector3(-.1f,1.62f,-.9f)),("washroom",new(-.35f,1.62f,-3.4f)),
                ("sill",new(-.05f,1.62f,plane+.1f)),("inside",new(0,1.60f,-6.0f))})
            {
                yield return Shot("machinery-"+place,eye,target,64);
                if(Wanted("machinery")) yield return Gloss(place,eye,target);
            }
        }

        static bool Machine(string part) => part.Contains("induction compressor") || part.Contains("Engineering drive bank") ||
            part.Contains("shield and bus") || part.Contains("Aft pressure casing");

        static IEnumerator Gloss(string place,Vector3 eye,Vector3 target)
        {
            game.enabled=false;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            game.eyes.fieldOfView=64;
            var profile=GameObject.Find("Exposure").GetComponent<Volume>().profile;
            profile.TryGet(out ColorAdjustments grade);
            profile.TryGet(out Bloom bloom);
            profile.TryGet(out ScreenSpaceReflectionVolumeSettings traced);
            var lens=game.eyes.GetComponent<CameraResponse>();
            var machines=Array.FindAll(UnityEngine.Object.FindObjectsByType<MeshRenderer>(),r=>Machine(r.name));
            var probes=UnityEngine.Object.FindObjectsByType<ReflectionProbe>();
            yield return Frames(60);
            float metered=grade.postExposure.value;
            lens.enabled=false;
            grade.postExposure.value=.3f;
            yield return Frames(8);
            var all=Array.Empty<Color32>();
            yield return Read(p=>all=p);
            foreach(var m in machines) m.forceRenderingOff=true;
            yield return Frames(8);
            var bare=Array.Empty<Color32>();
            yield return Read(p=>bare=p);
            foreach(var m in machines) m.forceRenderingOff=false;
            var mask=new List<int>();
            for(int i=0;i<all.Length;i++)
                if(Mathf.Abs(all[i].r-bare[i].r)+Mathf.Abs(all[i].g-bare[i].g)+Mathf.Abs(all[i].b-bare[i].b)>24) mask.Add(i);
            string Report(Color32[] p)
            {
                float sum=0;
                int hot=0;
                foreach(int i in mask)
                {
                    float y=(.2126f*p[i].r+.7152f*p[i].g+.0722f*p[i].b)/255;
                    sum+=y;
                    if(y>.75f) hot++;
                }
                return FormattableString.Invariant($"{sum/mask.Count:F3} mean {100f*hot/mask.Count:F1}% bright");
            }
            var intensity=Array.ConvertAll(probes,p=>p.intensity);
            float glow=bloom ? bloom.intensity.value : 0;
            var lamps=Array.FindAll(UnityEngine.Object.FindObjectsByType<Light>(),l=>l.isActiveAndEnabled && l.type!=LightType.Directional);
            var line=new StringBuilder($"LOOK gloss {place}: metered ev {metered:F2}, {mask.Count} pixels, all {Report(all)}");
            float plane=EngineeringDoorPlane;
            var cuts=new List<(string,Action<bool>)>{
                ("metered exposure",on=>grade.postExposure.value=on?.3f:metered),
                ("no bloom",on=>{ if(bloom) bloom.intensity.value=on?glow:0; }),
                ("no traced reflections",on=>traced.mode.value=on?ScreenSpaceReflectionVolumeSettings.ReflectionMode.OpaquesOnly:ScreenSpaceReflectionVolumeSettings.ReflectionMode.Disabled),
                ("no probes",on=>{ for(int i=0;i<probes.Length;i++) probes[i].intensity=on?intensity[i]:0; }),
                ("no lamps in the cabin",on=>{ foreach(var l in lamps) if(l.transform.position.z>plane) l.enabled=on; }),
                ("no lamps in the bay",on=>{ foreach(var l in lamps) if(l.transform.position.z<=plane) l.enabled=on; }),
                ("no sun",on=>game.weather.daylight.enabled=on)
            };
            foreach(var (name,set) in cuts)
            {
                set(false);
                yield return Frames(8);
                // A flat cyan stands in for any shader that is still compiling.
                while(ShaderUtil.anythingCompiling) yield return Frames(8);
                yield return Read(p=>line.Append($" | {name} {Report(p)}"));
                set(true);
            }
            Debug.Log(line.ToString());
            lens.enabled=true;
            game.enabled=true;
        }

        static IEnumerator Read(Action<Color32[]> done)
        {
            yield return Frames(1);
            var type=Type.GetType("UnityEditor.PlayModeView,UnityEditor");
            var rt=(RenderTexture)type.GetField("m_TargetTexture",Instance).GetValue(view);
            var small=RenderTexture.GetTemporary(rt.width/2,rt.height/2,0,RenderTextureFormat.ARGB32);
            Graphics.Blit(rt,small);
            var prior=RenderTexture.active;
            RenderTexture.active=small;
            var image=new Texture2D(small.width,small.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,small.width,small.height),0,0);
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(small);
            done(image.GetPixels32());
            UnityEngine.Object.Destroy(image);
        }

        static float EngineeringDoorPlane => (float)typeof(EngineeringDoor).GetMethod("PlaneFor",Static).Invoke(null,new object[]{true});
    }
}
