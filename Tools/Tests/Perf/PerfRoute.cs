using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    sealed partial class GroundTool
    {
        internal bool PerfAimed => aimed;
    }

    // The hover comparisons outlast a pulse. Hold the poor-visibility grid steady
    // without starting an ore or wildlife scan during the measurements.
    sealed partial class GroundGrid
    {
        internal bool? PerfGrid;

        partial void HoldGridForTiming()
        {
            if(PerfGrid is bool on) share=on ? 1 : 0;
        }
    }

    // Walks and flies a fixed route in a built player and records every frame.
    // run.py copies it beside the runtime for a measured build only.
    // HELIOPAUSE_PERF names the output folder, HELIOPAUSE_PERF_LEGS limits it.
    [DefaultExecutionOrder(-32000)]
    sealed partial class PerfRoute : MonoBehaviour
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const int Limit=60000;

        // Exclusive spans that can hide inside one long frame.
        static readonly string[] Markers=
        {
            "GC Allocated In Frame","GC.Collect","GarbageCollector.CollectIncremental",
            "Shader.CreateGPUProgram","GpuProgramMetal.GetCachedPipeline","CreateComputePipelineImpl",
            "ReflectionProbes.RenderProbe","ReflectionProbes.Convolution","Gfx.WaitForPresentOnGfxThread",
            "SoundManager.LoadFMODSound","SoundHandle.Instance.FinalizeLoading","Loading.ReadObject",
            "Heliopause.Terrain","Heliopause.Plants","Heliopause.GroundJudge","Heliopause.Groundwork","Heliopause.EarthMover",
            "Physics.Simulate","Physics.BakeMesh","Mesh.UploadMeshData","Gfx.UploadTexture","Draw Calls Count","GUI.Repaint","UniversalRenderPipeline.RenderSingleCameraInternal: First person"
        };

        struct Row
        {
            public double at;
            public float delta,work,height;
            public short leg;
            public int collections;
            public ulong resident;
        }

        static string Folder=>Environment.GetEnvironmentVariable("HELIOPAUSE_PERF");
        static string Setting(string name,string fallback) =>
            Environment.GetEnvironmentVariable("HELIOPAUSE_PERF_"+name) is {Length:>0} value ? value : fallback;
        static bool Wants(string leg) => Array.IndexOf(Setting("LEGS","cabin,foot,climb").Split(','),leg)>=0;

        // PreparePlayer reads preferences before the scene. Seed the perf
        // player's own preferences first, including for later scene reloads.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void PreparePicture()
        {
            if(Application.isEditor || string.IsNullOrEmpty(Folder)) return;
            var settings=FlightSettings.Fresh();
            settings.Choose(Setting("PRESET","High"));
            settings.Save();
        }

        static bool RecordedSettlement => Setting("SAVE","")=="" &&
            Environment.GetEnvironmentVariable("HELIOPAUSE_SITE_SEED")=="2698193129";

        // The isolated player reads this before Expedition selects a berth.
        internal static int Terrain(int current)
        {
            if(Wants("settle")) return RecordedSettlement ? 1 : current;
            if(!Wants("afloat") && !Wants("sky") && !Wants("cost")) return current;
            if(Wants("skid") || Wants("present") || Wants("keep"))
                throw new InvalidOperationException("Run the original sky and sea shots separately from current terrain legs.");
            return 0;
        }

        readonly Row[] rows=new Row[Limit];
        readonly long[][] spans=new long[Markers.Length][];
        readonly ProfilerRecorder[] recorders=new ProfilerRecorder[Markers.Length];
        readonly List<string> legs=new(){"start"};
        readonly FrameTiming[] latest=new FrameTiming[8];
        readonly (int leg,ulong stamp,double main,double render,double gpu,double frame,double wait)[] samples=new (int,ulong,double,double,double,double,double)[Limit];
        // Unity delays results four frames. Also exclude the frame that changes
        // the leg mid-frame. Count only updates with fresh results, so gaps
        // extend the guard and a backlog cannot exhaust it in one update.
        const int BoundaryFrames=4+1;
        int pending=BoundaryFrames;
        int count, timings, cap, traced, ended=14;
        bool failed;
        ulong stamped;
        Expedition game;
        Keyboard keys;

        static GraphicsStateCollection states;

        // The survey leg records each variant and render state for Pipelines.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Record()
        {
            if(string.IsNullOrEmpty(Folder) || !Wants("survey")) return;
            states=new GraphicsStateCollection();
            Debug.Log("PERF recording "+states.BeginTrace());
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if(string.IsNullOrEmpty(Folder)) return;
            var probe=new GameObject("Performance route").AddComponent<PerfRoute>();
            DontDestroyOnLoad(probe.gameObject);
        }

        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern ulong PerfResidentBytes();
        bool release;

        void Awake()
        {
            Application.runInBackground=true;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            release=Wants("release");
            cap=int.Parse(Setting("CAP","60"));
            for(int i=0;i<Markers.Length;i++) spans[i]=new long[Limit];
            var known=new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(known);
            var names=new StringBuilder();
            var found=new Dictionary<string,ProfilerRecorderHandle>();
            foreach(var handle in known)
            {
                var about=ProfilerRecorderHandle.GetDescription(handle);
                names.Append(about.Category.Name).Append('\t').Append(about.UnitType).Append('\t').AppendLine(about.Name);
                found.TryAdd(about.Name,handle);
            }
            File.WriteAllText(Path.Combine(Folder,"markers.txt"),names.ToString());
            Track();
            Clock();
            StartCoroutine(Run());
        }

        // The main thread waits for the display before it starts a frame. Time
        // the rest with a clock of our own, which a release player has too.
        long began, worked;
        void Clock()
        {
            var loop=PlayerLoop.GetCurrentPlayerLoop();
            void Insert(Type phase,bool last,PlayerLoopSystem.UpdateFunction call)
            {
                int at=Array.FindIndex(loop.subSystemList,s=>s.type==phase);
                var systems=new List<PlayerLoopSystem>(loop.subSystemList[at].subSystemList);
                systems.Insert(last?systems.Count:0,new PlayerLoopSystem{type=typeof(PerfRoute),updateDelegate=call});
                loop.subSystemList[at].subSystemList=systems.ToArray();
            }
            Insert(typeof(Initialization),false,()=>began=Stopwatch.GetTimestamp());
            Insert(typeof(PostLateUpdate),true,()=>worked=Stopwatch.GetTimestamp()-began);
            PlayerLoop.SetPlayerLoop(loop);
        }

        // Scripts register their own markers on first use, so look again later.
        void Track()
        {
            for(int i=0;i<Markers.Length;i++)
                if(!recorders[i].Valid)
                {
                    recorders[i].Dispose();
                    const ProfilerRecorderOptions options=ProfilerRecorderOptions.StartImmediately|ProfilerRecorderOptions.WrapAroundWhenCapacityReached|
                        ProfilerRecorderOptions.SumAllSamplesInFrame;
                    // UI Toolkit also registers a counter with this name.
                    recorders[i]=Markers[i]=="Draw Calls Count"?new ProfilerRecorder(ProfilerCategory.Render,Markers[i],1,options):
                        new ProfilerRecorder(Markers[i],1,options);
                }
        }

        Mouse digging;

        void Update()
        {
            // Hands polls Mouse.current. Another mouse can take focus during a held stroke.
            if(digging!=null && Mouse.current!=digging) digging.MakeCurrent();
            AudioListener.volume=0;
            if(!release && Application.targetFrameRate!=cap) Application.targetFrameRate=cap;
            if(!release && Setting("SYNC","")=="0") QualitySettings.vSyncCount=0;
            if(count==Limit) return;
            Trace();
            for(int i=0;i<Markers.Length;i++) spans[i][count]=recorders[i].Valid ? recorders[i].LastValue : 0;
            rows[count++]=new Row { at=Time.realtimeSinceStartupAsDouble, delta=Time.unscaledDeltaTime*1000, work=worked*1000f/Stopwatch.Frequency,
                resident=release ? PerfResidentBytes() : 0,
                leg=(short)(legs.Count-1), height=game?game.Altitude:0, collections=GC.CollectionCount(0) };
            FrameTimingManager.CaptureFrameTimings();
            uint n=FrameTimingManager.GetLatestTimings((uint)latest.Length,latest);
            ulong previous=stamped;
            int owner=pending>0 ? -1 : legs.Count-1;
            for(int i=(int)n-1;i>=0;i--)
            {
                var t=latest[i];
                if(t.frameStartTimestamp<=stamped || timings==Limit) continue;
                stamped=t.frameStartTimestamp;
                samples[timings++]=(owner,stamped,t.cpuMainThreadFrameTime,t.cpuRenderThreadFrameTime,t.gpuFrameTime,t.cpuFrameTime,t.cpuMainThreadPresentWaitTime);
            }
            if(pending>0 && stamped!=previous) pending--;
        }

        IEnumerator Guard(IEnumerator run)
        {
            while(true)
            {
                object next;
                try
                {
                    if(!run.MoveNext()) break;
                    next=run.Current;
                }
                catch(Exception e)
                {
                    Debug.LogException(e);
                    failed=true;
                    Finish();
                    yield break;
                }
                yield return next is IEnumerator inner ? Guard(inner) : next;
            }
        }

        IEnumerator Run()
        {
            yield return Guard(Route());
            if(failed) yield break;
            Debug.Log("PERF PASS");
            Finish();
        }

        void Finish()
        {
            Profiler.enabled=false;
            Profiler.enableBinaryLog=false;
            if(states)
            {
                states.EndTrace();
                var other=Setting("STATES","");
                if(other.Length>0) states.Append(new GraphicsStateCollection(other));
                Debug.Log($"PERF {states.variantCount} variants, {states.totalGraphicsStateCount} states, saved {states.SaveToFile(Path.Combine(Folder,"Pipelines.graphicsstate"))}");
            }
            var text=new StringBuilder("at\tleg\tms\twork\taltitude\tcollections");
            if(release) text.Append("\trssBytes");
            foreach(var name in Markers) text.Append('\t').Append(name);
            text.AppendLine();
            for(int i=0;i<count;i++)
            {
                ref var r=ref rows[i];
                text.Append(FormattableString.Invariant($"{r.at:F7}\t{legs[r.leg]}\t{r.delta:F3}\t{r.work:F3}\t{r.height:F0}\t{r.collections}"));
                if(release) text.Append('\t').Append(r.resident);
                foreach(var span in spans) text.Append('\t').Append(span[i].ToString(CultureInfo.InvariantCulture));
                text.AppendLine();
            }
            File.WriteAllText(Path.Combine(Folder,"frames.tsv"),text.ToString());
            text.Clear().AppendLine("leg\tmain\trender\tgpu\tframeStartTimestamp\tframe\tpresentWait");
            for(int i=0;i<timings;i++)
            {
                var t=samples[i];
                text.AppendLine(FormattableString.Invariant($"{(t.leg<0?"unknown":legs[t.leg])}\t{t.main:F3}\t{t.render:F3}\t{t.gpu:F3}\t{t.stamp}\t{t.frame:F3}\t{t.wait:F3}"));
            }
            File.WriteAllText(Path.Combine(Folder,"gpu.tsv"),text.ToString());
            foreach(var recorder in recorders) recorder.Dispose();
            Application.Quit();
        }

        // HELIOPAUSE_PERF_TRACE=1 also keeps full captures for Explain. The
        // editor loads 2000 frames at a time, so each file stays below that.
        void Trace()
        {
            if(Setting("DEEP","0")=="1") { if(count==traced+60) Profiler.enabled=false; return; }
            if(Setting("TRACE","0")!="1" || count<traced+1800 && traced>0) return;
            Capture();
        }

        void Capture()
        {
            traced=Math.Max(1,count);
            Profiler.enabled=false;
            Profiler.maxUsedMemory=1<<30;
            Profiler.logFile=Path.Combine(Folder,$"trace-{traced:D5}.raw");
            Profiler.enableBinaryLog=true;
            Profiler.enabled=true;
        }

        void Leg(string name)
        {
            Track();
            legs.Add(name);
            pending=BoundaryFrames;
            // Naming every call is slow, so a deep capture holds the first second of a leg.
            if(Setting("DEEP","0")=="1") Capture();
            Debug.Log(FormattableString.Invariant($"PERF leg {name} at {Time.realtimeSinceStartup:F1}s altitude {game.Altitude:F0} preset {game.Settings.preset}"));
        }

        void Press(params Key[] down)
        {
            InputSystem.QueueStateEvent(keys,new KeyboardState(down));
        }

        void Face(float yaw,float pitch)
        {
            typeof(Expedition).GetField("yaw",Hidden).SetValue(game,yaw);
            typeof(Expedition).GetField("pitch",Hidden).SetValue(game,pitch);
        }

        void Stand(Vector3 feet,float yaw)
        {
            var body=game.GetComponent<CharacterController>();
            body.enabled=false;
            game.transform.position=feet;
            body.enabled=true;
            Face(yaw,4);
            game.Feet.Reset();
            Physics.SyncTransforms();
        }

        void Sit(Expedition.Station station) => typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(game,new object[]{station});

        static Vector3 Ground(Vector3 p)
        {
            float best=float.PositiveInfinity;
            var point=p;
            foreach(var hit in Physics.RaycastAll(p+Vector3.up*30,Vector3.down,80,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(hit.collider is MeshCollider && hit.distance<best) { best=hit.distance; point=hit.point; }
            return point;
        }

        IEnumerator For(float seconds,Action<float> each=null)
        {
            for(float t=0;t<seconds;t+=Time.unscaledDeltaTime)
            {
                // Losing focus pauses the game. Nobody plays during a run.
                if(game.Paused && !game.AtTitle) game.SetPaused(false);
                each?.Invoke(t);
                yield return null;
            }
        }

        // Wait HOLD seconds before starting through the same path as a click.
        // Set HELIOPAUSE_SHIP before launch for a specific test ship. CONTINUE=1
        // returns to the saved flight. SHOT=1 keeps a picture at each stop.
        IEnumerator Launch()
        {
            float hold=float.Parse(Setting("HOLD","20"),CultureInfo.InvariantCulture);
            if(Setting("SHOTS","0")=="1") StartCoroutine(Film());
            Leg("menu");
            yield return Rest(hold);
            Leg("settled");
            if(hold>=10) yield return Rest(5);
            Shot("menu");
            if(Setting("SHOT","0")=="1" && TitleView.Current)
            {
                // What the menu shows where the picture cannot be drawn.
                yield return null;
                var lens=TitleView.Current.GetComponent<Camera>();
                lens.enabled=false;
                yield return Rest(.5f);
                Shot("still");
                yield return Rest(.5f);
                lens.enabled=true;
            }
            Leg("loading");
            game.RequestNew();
            yield return Aboard("aboard");
            Shot("aboard");
            if(Setting("CONTINUE","0")!="1") yield break;
            // Back to the title, as after a flight, and on with what was saved.
            UnityEngine.SceneManagement.SceneManager.LoadScene(0);
            Leg("return");
            for(game=null;!game || !game.AtTitle;game=FindAnyObjectByType<Expedition>()) yield return null;
            yield return Rest(12);
            Shot("return");
            Leg("continue");
            if(!Journey.Available) throw new InvalidOperationException("No readable flight to continue after returning to title");
            game.RequestContinue();
            if(!game.Boarding) throw new InvalidOperationException("Continue did not start boarding");
            yield return Aboard("aboard again");
        }

        // Capture the skinned tracks, pad outline and arc in the first list.
        // The survey needs only the draws, so leave the saved yard alone.
        IEnumerator RecordBuilder()
        {
            var eye=game.eyes.transform;
            using var robot=RobotModel.Build(eye);
            using var plan=new RobotYard.Light("Survey pad",eye);
            plan.Line(new(-1,3),new(1,3),.07f,.1f,Color.white,_=>-1);
            plan.Present();
            var pose=new RobotState { Position=new(-.7f,-1,3.5f),Heading=90,Laden=true };
            robot.Show(pose,1f/60);
            yield return new WaitForEndOfFrame();
            pose.Laden=false;
            pose.Job=RobotJob.Weld;
            pose.Target=new(.5f,-1,3.5f);
            pose.End=new(.75f,-1,3.5f);
            pose.Share=.5f;
            robot.Show(pose,1f/60);
            yield return new WaitForEndOfFrame();
        }

        // Until the screen lifts, then twenty seconds beside the ship: once around
        // and a short walk outside.
        IEnumerator Aboard(string leg)
        {
            for(float t=0;t<300 && (!game || game.Boarding);t+=Time.unscaledDeltaTime)
            {
                yield return null;
                if(!game) game=FindAnyObjectByType<Expedition>();
            }
            if(!game || game.Boarding) throw new InvalidOperationException($"Timed out waiting for {leg}");
            bool aboard=!game.AtTitle && game.JourneyError==null;
            Debug.Log($"PERF {leg} {aboard} ship {game.Hull}");
            if(!aboard)
                throw new InvalidOperationException($"Failed to get {leg}: {game.JourneyError ?? "still at title"}");
            keys.MakeCurrent();
            Leg(leg);
            yield return For(8,t=>Face(Mathf.Min(360,t*50),5));
            Leg(leg+" outside");
            Stand(Ground(new Vector3(15,0,-4))+Vector3.up*.05f,90);
            // Low flight can reveal a shoal before the full survey warms.
            // Draw before the walk so the render thread records the above-water
            // pass before we save the startup list.
            if(states && game.Hull==ShipType.Swift)
            {
                // Leave the walk for the render thread to finish recording
                // the builder before Walk.graphicsstate is saved.
                if(leg=="aboard again") yield return RecordBuilder();
                using var shoal=new MarineModels();
                shoal.Draw(new MarineContact { Species=MarineSpecies.Glassfin, Forward=Vector3.forward, Up=Vector3.up, Scale=1 });
                shoal.Flush(game,new SeaState());
                yield return new WaitForEndOfFrame();
            }
            yield return For(12,t=>{ Face(90+40*t,3); Press(Key.W); });
            Press();
            Debug.Log($"PERF late beside the player: {Latecomers.Tiles} tiles, {Latecomers.Plants} plant patches, {Latecomers.Meshes} plant meshes, {Texture.streamingTexturePendingLoadCount} textures");
        }

        // SHOTS=1 keeps a picture of the way in for every tenth of a second. The
        // pictures cost time of their own, so never read frame times beside them.
        IEnumerator Film()
        {
            while(!game || !game.Boarding) yield return null;
            var way=game.Way;
            float next=0;
            for(int n=0;way.Now<next+30 && n<400;)
            {
                yield return new WaitForEndOfFrame();
                if(way.Now<next) continue;
                next=way.Now+.1f;
                ScreenCapture.CaptureScreenshot(Path.Combine(Folder,$"way-{n++:000}-{way.Now:00.00}s.png"));
                if(game && !game.Boarding && (ended-=1)<0) yield break;
            }
        }

        static void Shot(string name)
        {
            if(Setting("SHOT","0")=="1") ScreenCapture.CaptureScreenshot(Path.Combine(Folder,name+".png"));
        }

        IEnumerator Rest(float seconds)
        {
            for(float t=0;t<seconds;t+=Time.unscaledDeltaTime) yield return null;
        }

        // The ship lies in the swell of the project owner's shot 12, rolling the same way
        // in every run, and is looked at from the helm, the water and the air.
        IEnumerator Afloat()
        {
            game.enabled=false;
            const double latitude=.03275443585050203, longitude=.029323724859500962;
            float bed=OceanWorld.ChartHeight(latitude*OceanWorld.Radius,longitude*OceanWorld.Radius);
            if(!(bed<-.68f-OpenOcean.Draft)) throw new InvalidOperationException($"Shot 12 bed {bed} on Vesper {ReliefMap.Revision}");
            void Lie(float t)
            {
                game.Local.ManualEntry(latitude,longitude,-.38+.3*Math.Sin(t*.9),Vector3.zero);
                game.StopTurn(Quaternion.Euler(3*Mathf.Sin(t*.7f),0,7*Mathf.Sin(t)));
                game.weather.Airflow.Follow(82902.6+t,0,OceanWorld.Point(latitude,longitude));
                foreach(var part in new[]{"Surface","Waterplane"})
                {
                    var call=typeof(ProximityFlight).GetMethod(part,Hidden);
                    call.Invoke(game.Local,call.GetParameters().Length==1 ? new object[]{game} : new object[]{game,Vector3.zero});
                }
                game.weather.Simulate(game,Time.deltaTime);
            }
            yield return For(8,Lie);
            foreach(var (name,eye,target,fov) in new[]{("helm",new Vector3(-.56f,1.66f,10.76f),new Vector3(0,.2f,16),64f),
                ("bow",new(4,3.2f,20),new(0,.3f,12),60),("side",new(-15,4,6),new(0,.4f,0),60),("low",new(-9,1.6f,9),new(0,.4f,2),66)})
            {
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                game.eyes.fieldOfView=fov;
                yield return For(1.5f,Lie);
                Leg("afloat "+name);
                yield return For(7,Lie);
            }
            game.enabled=true;
        }

        // A real sweep at the nearest shallow vein. The other two ships put
        // the worn and rebuilt pane streams through the same camera pass.
        IEnumerator RecordScan()
        {
            Leg("scan");
            Sit(Expedition.Station.Helm);
            var hud=game.GetComponent<Instruments>();
            var nav=game.avionics;
            var sweep=nav.Minerals;
            var old=(hud.enabled,game.Settings.hud,game.Settings.markers);
            bool swift=game.Hull==ShipType.Swift;
            PressurePane rebuilt=null;
            void Picture(string name)
            {
                var shot=ScreenCapture.CaptureScreenshotAsTexture();
                try { File.WriteAllBytes(Path.Combine(Folder,name+".png"),shot.EncodeToPNG()); }
                finally { UnityEngine.Object.Destroy(shot); }
            }
            byte[] ReadMask(RenderTexture mask,out int covered)
            {
                var read=AsyncGPUReadback.Request(mask,0);
                read.WaitForCompletion();
                if(read.hasError) throw new InvalidOperationException("Cannot read scan mask");
                var pixels=read.GetData<byte>().ToArray();
                covered=0;
                foreach(byte p in pixels) if(p>127) covered++;
                if(pixels.Length!=mask.width*mask.height || covered==0 || covered==pixels.Length)
                    throw new InvalidOperationException($"Invalid scan mask coverage {covered}/{pixels.Length}, exterior {game.Exterior}");
                return pixels;
            }
            try
            {
                hud.enabled=game.Settings.hud=game.Settings.markers=true;
                if(swift && !game.EngineOn) game.HelmAction("Engine");
                for(float t=0;t<90;t+=Time.unscaledDeltaTime)
                {
                    if(game.Paused) game.SetPaused(false);
                    if(OreSweep.AtHelm(game) && game.weather.TerrainReady && nav.MapMount &&
                        (!swift || game.DriveReady && !game.Starting)) break;
                    yield return null;
                }
                if(!OreSweep.AtHelm(game) || !game.weather.TerrainReady || !nav.MapMount)
                    throw new InvalidOperationException("Survey needs the helm, loaded terrain and powered instruments");
                var look=Quaternion.identity;
                if(swift)
                {
                    // Swift lists liquids on the scope but only paints solid ore on the glass.
                    var veins=new List<Lode>();
                    PulseVeins.Search(OceanWorld.World,game.Latitude*OceanWorld.Radius,
                        game.SurfaceAngle*OceanWorld.Radius,game.Hull.OreRange,veins);
                    if(veins.Count==0 || !game.DriveReady || game.Starting)
                        throw new InvalidOperationException("Survey needs a shallow vein and a ready drive");
                    var vein=veins[0];
                    const float ahead=300;
                    double east=vein.x, north=vein.z-ahead;
                    float ground=OceanWorld.Height(vein.x,vein.z);
                    float height=Mathf.Max(OceanWorld.Ground(east,north),ground)+120;
                    game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,height,Vector3.zero);
                    if(!game.Holding) game.HelmAction("Hover");
                    float down=Mathf.Atan2(height-ground,ahead)*Mathf.Rad2Deg;
                    look=Quaternion.Euler(down+2,0,0);
                    yield return For(3,_=>game.StopTurn(look));
                }
                else if(game.Hull==ShipType.Kestrel)
                {
                    // Real damaged-glass mesh, with its float3 UVs, without
                    // punching the hull or persisting a damage record.
                    rebuilt=(PressurePane)typeof(HullDamage).GetField("forward",Hidden).GetValue(game.damage);
                    if(rebuilt==null) throw new InvalidOperationException("No Kestrel forward glazing");
                    typeof(PressurePane).GetMethod("Rebuild",Hidden).Invoke(rebuilt,null);
                }
                if(!nav.OreMode) nav.SwitchScan();
                if(!nav.OreMode || game.Exterior || game.InOrbit)
                    throw new InvalidOperationException("Survey could not open the helm ore scanner");
                yield return new WaitForEndOfFrame();
                if(swift) Picture("scan-clear");
                nav.Pulse();
                double deadline=Time.realtimeSinceStartupAsDouble+180;
                while(!sweep.Active || sweep.Age<1.23f)
                {
                    if(!sweep.Running || sweep.Failed || Time.realtimeSinceStartupAsDouble>=deadline)
                        throw new InvalidOperationException("Ore sweep did not reach the window");
                    if(game.Paused) game.SetPaused(false);
                    if(swift) game.StopTurn(look);
                    yield return null;
                }
                yield return new WaitForEndOfFrame();
                var pane=hud.SurveyPane(out int fill);
                if(!pane || pane.graphicsFormat!=UnityEngine.Experimental.Rendering.GraphicsFormat.R8_UNorm ||
                    !sweep.Active || !sweep.Running || game.Exterior || (swift && (fill<3 || sweep.Count==0)))
                    throw new InvalidOperationException($"Missing {game.Hull.Name} scan. Pane {pane?.graphicsFormat}, active {sweep.Active}, running {sweep.Running}, outside {game.Exterior}, fill {fill}, hits {sweep.Count}, age {sweep.Age}");
                if(swift) Picture("scan");
                var pixels=ReadMask(pane,out int visible);
                if(visible<pixels.Length/100 || visible>pixels.Length*.99f)
                    throw new InvalidOperationException("Scan mask must contain both window and frame pixels");
                File.WriteAllBytes(Path.Combine(Folder,"windows.r8"),pixels);
                Debug.Log($"PERF scan {game.Hull.Name} R8 {pane.width}x{pane.height} visible {visible} fill {fill} hits {sweep.Count}");
                // Each hull has vertex layouts of its own in the outside mask.
                yield return Tap(Key.V);
                yield return new WaitForEndOfFrame();
                var hull=hud.SurveyPane(out int outsideFill);
                if(!game.Exterior || !sweep.Active || !hull || hull.graphicsFormat!=UnityEngine.Experimental.Rendering.GraphicsFormat.R8_UNorm)
                    throw new InvalidOperationException($"Missing exterior scan mask. Hull {hull?.graphicsFormat}, active {sweep.Active}, outside {game.Exterior}, fill {outsideFill}");
                ReadMask(hull,out int blocked);
                Debug.Log($"PERF scan exterior {game.Hull.Name} hull R8 {hull.width}x{hull.height} blocked {blocked} fill {outsideFill}");
            }
            finally
            {
                rebuilt?.Repair();
                sweep.Clear();
                nav.ResetScan();
                (hud.enabled,game.Settings.hud,game.Settings.markers)=old;
            }
        }

        // The regular start leg selects a free flight. Here use Enter on a
        // fresh title and keep timing until the black cover releases input.
        IEnumerator NewJourney()
        {
            if(Journey.HasFlight) throw new InvalidOperationException("New journey needs an empty save folder");
            double Now()=>Time.realtimeSinceStartupAsDouble;
            double deadline=Now()+300;
            while(TitleView.Current && TitleView.Current.MenuAlpha<1 && Now()<deadline) yield return null;
            if(Now()>=deadline) throw new TimeoutException("Title did not appear");
            Leg("menu");
            double menu=Now();
            Debug.Log($"PERF menu unix ms {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()} sync {QualitySettings.vSyncCount} cap {Application.targetFrameRate}");
            while(Now()-menu<5) yield return null;
            Leg("loading");
            keys.MakeCurrent();
            double enter=Now();
            Press(Key.Enter);
            yield return null;
            Press();
            // OnGUI can accept Enter after this frame's coroutine update.
            if(game && !game.Boarding) yield return new WaitForEndOfFrame();
            if(!game || game.Way?.Flight!=Expedition.Departure.Settle)
                throw new InvalidOperationException("Enter did not start New journey");
            while(!game || game.Boarding || TitleView.Covers)
            {
                if(Now()-enter>300) throw new TimeoutException(game ? game.Waiting : "Changing scene");
                if(!game) game=FindAnyObjectByType<Expedition>();
                if(game)
                {
                    string phase=TitleView.Current && TitleView.Current.Cutting ? "blackout" :
                        game.Way is { Aboard:true } ? "settling" :
                        game.eyes && game.eyes.enabled ? "covered" : "loading";
                    if(legs[^1]!=phase) Leg(phase);
                }
                yield return null;
            }
            if(game.AtTitle) throw new InvalidOperationException("Returned to title");
            double open=Now();
            Leg("aboard");
            Debug.Log(FormattableString.Invariant($"PERF menu {menu:F3} enter {enter:F3} open {open:F3} wait {open-enter:F3} ship {game.Hull} seat {game.Seat} paused {game.Paused}"));
            var start=game.transform.position;
            keys.MakeCurrent();
            Press(Key.W);
            yield return null;
            while(Now()-open<2 && Vector3.Distance(game.transform.position,start)<.05f) yield return null;
            Press();
            float travel=Vector3.Distance(game.transform.position,start);
            Debug.Log(FormattableString.Invariant($"PERF travel {travel:F3} m at {Now()-enter:F3} s after Enter"));
            if(travel<.05f) throw new TimeoutException("Could not take a step after New journey");
            yield return For(8,t=>Face(Mathf.Min(360,t*50),5));
        }

        // Skip the cruise in daylight. Arrive high above the dark hemisphere
        // before streaming the landing site, leaving the world clock alone.
        IEnumerator Nightfall()
        {
            var home=LandingSite.Current;
            float Sun(LandingSite site,double time) =>
                Avionics.Daylight(0,site.Latitude,site.Longitude,time).elevation;
            double now=BinarySystem.Time;
            Debug.Log($"PERF home {home.East} {home.North} sun {Sun(home,now):F2} in one hour {Sun(home,now+3600):F2}");
            Leg("survey");
            var random=new System.Random(987735);
            LandingSite target=default;
            for(int i=0;i<20000;i++)
            {
                int x=random.Next(-50000,50001)*OceanWorld.Spacing;
                int z=random.Next(-1500000,1500001)*OceanWorld.Spacing;
                if(Avionics.Daylight(0,x/OceanWorld.Radius,z/OceanWorld.Radius,now).elevation > -20) continue;
                if(LandingSite.Fits(x,z,out target)) break;
                target=default;
            }
            if(!target.Valid) throw new InvalidOperationException("No night berth");
            Debug.Log($"PERF berth {target.East} {target.North} sun {Sun(target,now):F2}");
            Leg("lift");
            Sit(Expedition.Station.Helm);
            if(!game.EngineOn) game.HelmAction("Engine");
            yield return For(DriveResponse.StartSeconds+1);
            yield return For(1.5f,_=>Press(Key.Space));
            Press();
            if(!game.Hovering) throw new InvalidOperationException("Failed to lift");

            void Approach(float height)
            {
                game.Local.ManualEntry(target.Latitude,target.Longitude,target.Deck+height,Vector3.zero);
                game.StopTurn(target.Pose);
            }
            Leg("night transfer");
            for(int i=0;i<180;i++) { Approach(2000); yield return null; }
            if(Setting("RECORD","0")=="1")
            {
                states=new GraphicsStateCollection();
                if(!states.BeginTrace()) throw new InvalidOperationException("Cannot trace descent");
            }
            void Snapshot(string name)
            {
                if(states && !states.SaveToFile(Path.Combine(Folder,name+".graphicsstate")))
                    throw new InvalidOperationException("Cannot save "+name);
            }
            Leg("night descent");
            int stage=0;
            // Keep drawing every part of the descent even after a long frame.
            for(float t=0;t<30;t+=Mathf.Min(.05f,Time.unscaledDeltaTime))
            {
                float remaining=1-t/30;
                float height=8+1992*remaining*remaining;
                if(stage==0 && height<500) { Snapshot("high"); stage++; }
                if(stage==1 && height<100) { Snapshot("low"); stage++; }
                Approach(height);
                yield return null;
            }
            Snapshot("approach");
            Leg("night landing");
            Press(Key.C);
            for(float t=0;game.Hovering && t<20;t+=Time.unscaledDeltaTime) yield return null;
            Press();
            if(game.Hovering) throw new InvalidOperationException("Night landing failed");
            yield return For(3);
            Snapshot("landed");
            Leg("night exit");
            Sit(Expedition.Station.Walking);
            yield return For(1);
            Stand(Ground(new Vector3(18,0,4))+Vector3.up*.05f,0);
            for(float t=0;t<8;t+=Mathf.Min(.05f,Time.unscaledDeltaTime))
            {
                Face(t*45,6);
                yield return null;
            }
            Debug.Log($"PERF touchdown sun {Avionics.Daylight(0,game.Latitude,game.SurfaceAngle,BinarySystem.Time).elevation:F2} epoch {BinarySystem.Time:F1} sync {QualitySettings.vSyncCount} cap {Application.targetFrameRate}");
        }

        IEnumerator Route()
        {
            keys=InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            // The editor and a small display both change the size asked for.
            game=FindAnyObjectByType<Expedition>();
            var size=Setting("SIZE","2974x1466").Split('x');
            int width=int.Parse(size[0]), height=int.Parse(size[1]);
            if(Screen.width!=width || Screen.height!=height)
            {
                Screen.SetResolution(width,height,FullScreenMode.Windowed);
                yield return null;
            }
            while(!game || !game.eyes || !game.AtTitle)
            {
                yield return null;
                game=FindAnyObjectByType<Expedition>();
            }
            int cameraWidth=game.eyes.pixelWidth, cameraHeight=game.eyes.pixelHeight;
            string dimensions=$"requested {width}x{height} screen {Screen.width}x{Screen.height} camera {cameraWidth}x{cameraHeight}";
            Debug.Log($"PERF {SystemInfo.graphicsDeviceName} {dimensions} focused {Application.isFocused} ship {game.Hull.Name}");
            if(cameraWidth!=width || cameraHeight!=height)
            {
                // Shader collection can run on a smaller display, but its timings are unusable.
                if(!states) throw new InvalidOperationException($"PERF FAIL camera mismatch: {dimensions}");
                Debug.Log("PERF camera mismatch, shader recording only");
            }
            GraphicsSettings.logWhenShaderIsCompiled=Setting("RECORD","0")=="1";
            string preset=Setting("PRESET","High");
            if(FlightSettings.Named(preset)==null || game.Settings.preset!=preset)
                throw new InvalidOperationException($"Expected preset {preset}, got {game.Settings.preset}");
            Leg("title");
            if(Wants("journey") || Wants("nightfall"))
            {
                yield return NewJourney();
                if(Wants("nightfall")) yield return Nightfall();
                yield break;
            }
            // As long as a player takes to read the menu once it is drawn.
            for(int i=0;i<4;i++) yield return null;
            Debug.Log(FormattableString.Invariant($"PERF title drawn at {Time.realtimeSinceStartup:F1}s"));
            yield return For(5);
            if(Wants("four"))
            {
                yield return FourPlayers();
                yield break;
            }
            if(Wants("homes") || Wants("machines"))
            {
                yield return StressHome();
                yield break;
            }
            if(Wants("doorway"))
            {
                yield return Doorway();
                yield break;
            }
            if(Wants("hover"))
            {
                yield return Hover();
                yield break;
            }
            if(Wants("settle") || release || Wants("hour"))
            {
                yield return Settle();
                Leg("drain");
                for(int i=0;i<BoundaryFrames;i++) yield return null;
                yield break;
            }
            if(Wants("digging"))
            {
                yield return Digging();
                yield break;
            }
            if(Wants("start"))
            {
                yield return Launch();
                if(Wants("survey") && game.Hull==ShipType.Swift)
                {
                    // Keep tracing the extra draws for the full survey.
                    if(!states.SaveToFile(Path.Combine(Folder,"Walk.graphicsstate")))
                        throw new IOException("Could not save the Swift walk");
                    Leg("foam");
                    yield return For(.5f,_=>Face(90,-12));
                    yield return game.Foam.RecordColours(Folder);
                    yield return RecordScan();
                }
                yield break;
            }
            // The title builds the shaders in the background. The other legs are
            // about a flight that begins when it has finished.
            for(float t=0;t<180 && !game.MayRehearse;t+=Time.unscaledDeltaTime) yield return null;
            Leg("begin");
            game.BeginSession();
            keys.MakeCurrent();
            yield return For(3);
            // A world without the weather asked for must not pass for a clear day.
            if(Setting("WEATHER","") is {Length:>0} sky && !game.weather.DebugPanel.Set(game,Enum.Parse<WeatherPreset>(sky)))
                throw new InvalidOperationException(sky+" weather unavailable");
            if(Wants("survey") && (game.Hull==ShipType.Dray || game.Hull==ShipType.Kestrel))
                yield return RecordScan();
            Sit(Expedition.Station.Walking);
            if(Wants("satellites"))
            {
                yield return Satellites();
                yield break;
            }
            if(Wants("present"))
            {
                yield return Present();
                yield break;
            }
            foreach(var (name,feet,yaw) in new[]{("salon",new Vector3(0,.05f,3),0f),("helm",new(0,.05f,8.2f),180),
                (game.Hull==ShipType.Swift?"swift-port":"washroom",new(-2.2f,.05f,-4.1f),90),("engineering",new(0,.06f,-7.4f),180)})
            {
                if(!Wants("cabin")) break;
                Leg(name);
                Stand(feet,yaw);
                // One slow look around, with a few steps.
                yield return For(7,t=>{ Face(yaw+t/6*360,4+14*Mathf.Sin(t)); Press(t%2<.5f ? new[]{Key.W} : Array.Empty<Key>()); });
            }
            Press();
            if(Wants("cabin"))
            {
                // The mirror has render states of its own, and so has the
                // country that shows in it through an open hatch.
                // Both timing tables resolve the label after the sweep proves a draw.
                bool swift=game.Hull==ShipType.Swift;
                var vanity=swift ? null : FindAnyObjectByType<WetMirror>();
                int before=vanity ? vanity.Drawn : 0;
                Leg(swift ? "swift-aft" : "aft");
                game.joinery.SetWet(true);
                Stand(new Vector3(-.35f,.05f,-3.4f),270);
                yield return For(3);
                Stand(new Vector3(-2.35f,.05f,-3.55f),270);
                yield return For(2,t=>Face(270+12*Mathf.Sin(t*3),3));
                Debug.Log($"PERF {legs[^1]} ship {game.Hull.Name} camera {game.eyes.transform.position:F3} yaw {game.eyes.transform.eulerAngles.y:F1}");
                game.CrewHatch(true);
                yield return For(12,t=>Face(270+12*Mathf.Sin(t*3),3));
                game.CrewHatch(false);
                game.joinery.SetWet(false);
                yield return For(3);
                int draws=vanity ? vanity.Drawn-before : 0;
                if(draws>0) legs[^1]="mirror";
                Debug.Log($"PERF leg result {legs[^1]} ship {game.Hull.Name} WetMirror draws {draws}");
            }
            if(Wants("cost")) yield return Costs();
            if(Wants("snow")) yield return Snow();
            if(Wants("space")) yield return Space();
            if(Wants("afloat")) yield return Afloat();
            if(Wants("shot"))
            {
                Leg("shot");
                Press(Key.U);
                yield return For(.2f);
                Press();
                yield return For(3);
            }
            if(Wants("foot"))
            {
                var light=-RenderSettings.sun.transform.forward;
                float side=light.x>0 ? 1 : -1, bearing=side*90;
                Leg("outside");
                Stand(Ground(new Vector3(side*15,0,-4))+Vector3.up*.05f,bearing);
                yield return For(3,t=>Face(bearing+t/3*360,2));
                foreach(var name in new[]{"walk","return"})
                {
                    Leg(name);
                    var from=game.transform.position;
                    yield return For(24,t=>
                    {
                        float heading=name=="walk" ? bearing+25*Mathf.Sin(t*.5f) : bearing+180+25*Mathf.Sin(t*.5f);
                        Face(heading,3);
                        Press(Key.LeftShift,Key.W);
                    });
                    Debug.Log(FormattableString.Invariant($"PERF walked {(game.transform.position-from).magnitude:F0} m, {game.GetComponent<Footprints>()?.Count} prints"));
                }
                Press();
                if(Wants("keep"))
                {
                    // Look back along the return tracks. A turn over 40 degrees
                    // invalidates history, so let the new view draw before marking it.
                    Face(bearing,65);
                    yield return null;
                    yield return null;
                    yield return CheckRefresh("prints");
                }
            }
            if(Wants("trike")) yield return Ride();
            if(Wants("ships")) yield return Ships();
            if(Wants("parked")) yield return Parked();
            if(Wants("dig"))
            {
                // Beside whole ground first, then a pit with a rim, as a pilot digs it.
                float side=-RenderSettings.sun.transform.forward.x>0 ? 1 : -1;
                Leg("before digging");
                Stand(Ground(new Vector3(side*22,0,6))+Vector3.up*.05f,0);
                yield return For(8,t=>Face(28*Mathf.Sin(t*.6f),50+12*Mathf.Sin(t*.25f)));
                Leg("dig");
                yield return Tap(Key.Digit7);
                if(game.Pack.Function!=Inventory.Tool.Mover)
                    throw new InvalidOperationException($"Dig expected Mover in slot 7, got {game.Pack.Function}");
                float before=game.Cutter.Hopper;
                var mouse=InputSystem.AddDevice<Mouse>();
                try
                {
                    mouse.MakeCurrent();
                    InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Left));
                    yield return For(40,t=>Face(28*Mathf.Sin(t*.6f),50+12*Mathf.Sin(t*.25f)));
                    InputSystem.QueueStateEvent(mouse,new MouseState());
                    yield return null;
                }
                finally { InputSystem.RemoveDevice(mouse); }
                yield return Tap(Key.Digit7);
                if(game.Pack.Held!=Inventory.Tool.None || !(game.Cutter.Hopper>before))
                    throw new InvalidOperationException($"Dig failed: hopper {before} to {game.Cutter.Hopper}, held {game.Pack.Held}");
                Debug.Log($"PERF dig hopper {before} to {game.Cutter.Hopper}, held {game.Pack.Held}");
                Leg("beside a pit");
                Shot("pit");
                if(Wants("keep")) yield return CheckRefresh("pit");
                yield return For(8,t=>Face(28*Mathf.Sin(t*.6f),30+12*Mathf.Sin(t*.25f)));
            }
            if(Wants("dunes"))
            {
                Desert();
                yield return For(2);
                var light=-RenderSettings.sun.transform.forward;
                float bearing=Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg+70;
                Leg("dunes");
                Stand(Ground(new Vector3(18,0,-4))+Vector3.up*.05f,bearing);
                yield return For(5,t=>Face(bearing+t/5*360,2));
                Leg("sand walk");
                yield return For(20,t=>{ Face(bearing+25*Mathf.Sin(t*.5f),3); Press(Key.LeftShift,Key.W); });
                Press();
            }
            if(Wants("climb"))
            {
                Leg("ignition");
                Stand(new Vector3(0,.05f,3),0);
                yield return For(.5f);
                Sit(Expedition.Station.Helm);
                game.HelmAction("Engine");
                yield return For(DriveResponse.StartSeconds+.5f);
                Leg("lift");
                yield return For(4,_=>Press(Key.Space));
                Leg("climb");
                float limit=float.Parse(Setting("CLIMB","75"),CultureInfo.InvariantCulture);
                // Raise the nose to about 50 degrees, then hold it.
                for(float t=0;t<limit && game.Altitude<30000;t+=Time.unscaledDeltaTime)
                {
                    if(game.Paused) game.SetPaused(false);
                    if(game.Attitude.y>-50) Press(Key.Space,Key.UpArrow); else Press(Key.Space);
                    yield return null;
                }
                Leg("high");
                yield return For(4,_=>Press(Key.Space));
                Press();
            }
            if(Wants("scan")) yield return Scans();
            if(Wants("sky")) yield return Sky();
            if(Setting("LEGS","").Contains("flight")) yield return Flight();
            if(Wants("survey")) yield return Survey();
            // Asked for by name, as the ship is a wreck afterwards.
            if(Wants("crash")) yield return Crash();
            if(Wants("skid")) yield return Skid();
            if(Wants("yard")) yield return Yard();
            if(Wants("woods")) yield return Woods();
            if(Wants("keep")) yield return CheckGround();
            yield return null;
        }

        // The first pulses after a start, by key, from the cabin and from outside.
        // The states met here are saved, to compare with those in Pipelines. The first of a kind waits for its captions, which
        // come after ten seconds.
        IEnumerator Scans()
        {
            Stand(new Vector3(0,.05f,3),0);
            yield return For(.5f);
            Sit(Expedition.Station.Helm);
            if(!game.EngineOn) game.HelmAction("Engine");
            yield return For(DriveResponse.StartSeconds+.5f);
            Leg("scan lift");
            yield return For(3,_=>Press(Key.Space));
            Press();
            yield return For(3);
            if(!states)
            {
                states=new GraphicsStateCollection();
                Debug.Log("PERF recording "+states.BeginTrace());
            }
            Leg("scan before");
            yield return For(4);
            foreach(var (view,kind,times) in new[]{("cabin","life",1),("cabin","ore",5),("outside","ore",2),("outside","life",1)})
            {
                if(game.Exterior!=(view=="outside"))
                {
                    Leg("scan turn "+view);
                    yield return Tap(Key.V);
                    yield return For(4);
                }
                if(game.avionics.OreMode!=(kind=="ore"))
                {
                    Leg("scan switch "+view);
                    yield return Tap(Key.N);
                    yield return For(2);
                }
                for(int i=1;i<=times;i++)
                {
                    Leg($"{view} {kind} {i}");
                    yield return Tap(Key.Tab);
                    if(i==times && Setting("SHOT","0")=="1")
                    {
                        yield return For(1.5f);
                        ScreenCapture.CaptureScreenshot(Path.Combine(Folder,$"scan-{view}-{kind}.png"));
                    }
                    yield return For(i==1 && kind=="ore" ? 13 : 4.5f);
                    var sweep=game.avionics.Minerals;
                    Debug.Log(FormattableString.Invariant($"PERF {view} {kind} {i} active {sweep.Active} found {sweep.Count} height {game.Local.Clearance:F0} m"));
                    if(kind=="ore" && !sweep.Active) throw new InvalidOperationException("The pulse did not start");
                }
            }
        }

        // Shots 0001 and 0002 of the owner: from a hover to 618 m/s in half a
        // minute, where the clouds fell to pieces at 47 frames a second.
        const double SkyEast=2679.93, SkyNorth=40040.55; // Metres from the first landing
        const float SkyClock=66657.578125f, SkyHeight=620.0482177734375f;
        static readonly Quaternion SkyPose=new(-.18363218009471893f,.03215043991804123f,.009325172752141953f,.9824249148368835f);

        // That moment, or so many seconds before and after it, at 585 m/s along
        // the ground and climbing at 198.
        void Soar(float t,Vector3 velocity)
        {
            float course=SkyPose.eulerAngles.y*Mathf.Deg2Rad, way=585*t;
            game.Local.ManualEntry((SkyEast+way*Mathf.Sin(course))/OceanWorld.Radius,(SkyNorth+way*Mathf.Cos(course))/OceanWorld.Radius,
                SkyHeight+198*t,velocity);
            game.StopTurn(SkyPose);
        }

        IEnumerator Sky()
        {
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            Sit(Expedition.Station.Helm);
            if(!game.EngineOn) game.HelmAction("Engine");
            yield return For(DriveResponse.StartSeconds+.5f);
            BinarySystem.Reset(32.91310842894018);
            game.Local.ManualEntry(2457.17/OceanWorld.Radius,36642.84/OceanWorld.Radius,35.76f,Vector3.zero);
            game.StopTurn(new Quaternion(-.04570876434445381f,.03646978735923767f,.005154745653271675f,.9982755780220032f));
            game.weather.Airflow.Seek(66625.9140625f,35.76f,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            Leg("sky hover");
            yield return For(3);
            Leg("sky run");
            yield return For(28,_=>Press(game.Attitude.y>-21 && game.PilotSpeed>250 ? new[]{Key.LeftShift,Key.W,Key.UpArrow} : new[]{Key.LeftShift,Key.W}));
            Debug.Log(FormattableString.Invariant($"PERF sky {game.PilotSpeed:F0} m/s, {game.VerticalSpeed:F0} up, at {game.Altitude:F0} m, limit {game.LimitText}"));
            var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            foreach(float scale in new[]{1f,.88f,.775f,.7f})
            {
                RenderScale.Apply(asset,scale);
                BinarySystem.Reset(63.4);
                float course=SkyPose.eulerAngles.y*Mathf.Deg2Rad;
                Soar(-1.2f,new Vector3(585*Mathf.Sin(course),198,585*Mathf.Cos(course)));
                game.weather.Airflow.Seek(SkyClock-1.2f,SkyHeight,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
                Leg(FormattableString.Invariant($"sky {100*scale:F1}"));
                yield return For(1.2f,_=>Press(Key.LeftShift,Key.W));
                Press(Key.LeftShift,Key.W,Key.U);
                yield return For(1.2f,_=>Press(Key.LeftShift,Key.W));
                Press();
            }
            RenderScale.Apply(asset,1);
        }

        // The orders of the timed yard come from the route. Nobody has to stand in reach.
        sealed class Open : IHomeWorld
        {
            readonly HomeField home;
            internal Open(HomeField home) => this.home=home;
            public bool Ground(int world,double east,double north,out float height) => home.Ground(world,east,north,out height);
            public HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind) => home.Blocked(site,key,kind);
            public bool Reaches(int peer,HomeSite site,Vector3 local) => true;
            public bool ShipNear(int peer,int world,double east,double north) => true;
            public bool MayBuild(int peer,int owner) => true;
            public HomeRefusal Standing(HomeSite site,in HomeFitting spot) => home.Standing(site,spot);
            // Keep scripted pad placement independent of nearby scenery.
            public HomeRefusal Paves(HomeSite site,in HomeFitting spot,PadWork pad) => HomeRefusal.None;
            public bool Celled(int slot) => home.Celled(slot);
            public HomeRefusal AtPort(int peer,int ship,HomeSite site) => home.AtPort(peer,ship,site);
            public bool Trodden(HomeSite site,in HomeFitting spot) => false;
            public bool Present(int peer,HomeSite site) => true;
        }

        // A display lower than the window asked for shows fewer lines. Draw as many pixels all the same.
        static void Whole()
        {
            var asked=Setting("SIZE","2974x1466").Split('x');
            RenderScale.Apply((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline,
                Mathf.Sqrt(float.Parse(asked[0],CultureInfo.InvariantCulture)*float.Parse(asked[1],CultureInfo.InvariantCulture)/(Screen.width*(float)Screen.height)));
        }

        // Free ground for a small shelter 24 m from the ship. The caller commits it.
        HomeSite ShelterRoom(Open free,out HomeEdit shelter)
        {
            var ledger=game.Home.Ledger;
            shelter=default;
            for(int i=0;i<100;i++)
            {
                float a=i*2.399963f;
                var anchor=new HomeAnchor { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius+24*Math.Sin(a), North=game.SurfaceAngle*OceanWorld.Radius+24*Math.Cos(a) };
                if(!HomeLedger.Relief(new HomeSite { Anchor=anchor },HomeShape.Origin,game.Home,out float low,out float high) ||
                    low<.4f || high-low>1.2f) continue;
                anchor.Level=high+.18f;
                shelter=new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor,
                    Anchor=anchor, Amount=2|3<<2 };
                var candidate=new HomeSite { Anchor=anchor };
                if(ledger.TestBundle(candidate,shelter,free)==HomeRefusal.None) return candidate;
            }
            throw new InvalidOperationException("No room for shelter");
        }

        // A new journey as Robert plays it: Low, 0.7, a shelter beside Swift, in and out
        // of the side door ten times. HELIOPAUSE_PERF_DAMAGE=1 bends the ship first.
        // "outside" and "inside" hold the rate that stays between two crossings.
        IEnumerator Doorway()
        {
            game.Settings.Choose(Setting("PRESET","Low"));
            game.Settings.size=.7f;
            game.Settings.Save();
            Leg("loading");
            game.RequestJourney();
            for(float t=0;t<300 && (!game || game.Boarding);t+=Time.unscaledDeltaTime)
            {
                yield return null;
                if(!game) game=FindAnyObjectByType<Expedition>();
            }
            if(!game || game.Boarding || game.AtTitle) throw new InvalidOperationException("New journey did not open");
            keys.MakeCurrent();
            Leg("aboard");
            Debug.Log($"PERF doorway size {game.Settings.size} scale {((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).renderScale} sync {QualitySettings.vSyncCount} cap {Application.targetFrameRate}");
            yield return For(3,_=>Face(90,4));
            if(Setting("DAMAGE","0")=="1")
            {
                game.damage.Contact(new Vector3(-1.9f,.6f,1),Vector3.right,16,0);
                game.damage.Contact(new Vector3(-1.9f,1.2f,-3),Vector3.right,24,0);
                game.damage.Contact(new Vector3(0,-.4f,2),Vector3.up,20,0);
                yield return For(4,_=>Face(90,4));
                Debug.Log($"PERF doorway damage, integrity {game.damage.Integrity}");
            }
            var toggle=typeof(Expedition).GetMethod("ToggleHatch",Hidden);
            for(int i=0;i<5 && !game.SideHatchOpen;i++)
            {
                toggle.Invoke(game,new object[]{false});
                yield return For(2,_=>Face(90,4));
            }
            if(!game.SideHatchOpen) throw new InvalidOperationException("Side door stayed shut");
            if(Setting("STEP","0")=="1")
            {
                yield return Doorstep();
                yield break;
            }
            bool stepped=false;
            IEnumerator Cross(bool outward,string leg)
            {
                Leg(leg);
                float after=0;
                for(float t=0;after<1;t+=Time.unscaledDeltaTime)
                {
                    if(t>12) throw new InvalidOperationException($"{leg} stuck at {game.transform.position}");
                    if(game.Paused) game.SetPaused(false);
                    if(game.Outside==outward) after+=Time.unscaledDeltaTime;
                    // A deep capture lasts 60 frames, so it begins on the sill of the first way out.
                    if(outward && !stepped && game.transform.position.x>1.2f)
                    {
                        stepped=true;
                        if(Setting("DEEP","0")=="1") Capture();
                    }
                    // Aim at the middle of the opening so that every crossing takes one line.
                    float aside=.1f-game.transform.position.z;
                    Face(outward ? 90-aside*20 : 270+aside*20,4);
                    Press(Key.W);
                    yield return null;
                }
                Press();
            }
            if(Setting("RECORD","0")=="1")
            {
                states=new GraphicsStateCollection();
                if(!states.BeginTrace()) throw new InvalidOperationException("Cannot trace the doorway");
            }
            for(int i=1;i<=int.Parse(Setting("LAPS","10"));i++)
            {
                yield return Cross(true,"out "+i);
                if(Setting("DEEP","0")=="1") yield break;
                Leg("outside");
                yield return For(2,_=>Face(270,4));
                if(i==1)
                {
                    Leg("shelter");
                    var free=new Open(game.Home);
                    game.Home.Ledger.Provision(0,20000);
                    ShelterRoom(free,out var shelter);
                    var no=game.Home.Ledger.Commit(shelter,free,out _);
                    if(no!=HomeRefusal.None) throw new InvalidOperationException("Shelter placement failed "+no);
                    yield return For(4,_=>Face(270,4));
                }
                yield return Cross(false,"in "+i);
                Leg("inside");
                yield return For(2,_=>Face(90,4));
            }
        }

        // Stands in the open side door and prices what is in view. HELIOPAUSE_PERF_STEP=1.
        IEnumerator Doorstep()
        {
            float worst=0, spot=0;
            for(float x=.6f;x<5;x+=.3f)
            {
                Stand(new Vector3(x,x<1.7f ? .05f : -.9f,.1f),90);
                yield return For(.5f,_=>Face(90,4));
                Leg(FormattableString.Invariant($"at {x:F1}"));
                int from=timings;
                yield return For(1,_=>Face(90,4));
                double sum=0;
                for(int i=from;i<timings;i++) sum+=samples[i].gpu;
                float mean=(float)(sum/Math.Max(1,timings-from));
                Debug.Log(FormattableString.Invariant($"PERF doorstep {x:F1} feet {game.transform.position} eye {game.eyes.transform.position} outside {game.Outside} gpu {mean:F2}"));
                if(mean>worst) (worst,spot)=(mean,x);
            }
            Stand(new Vector3(spot,spot<1.7f ? .05f : -.9f,.1f),90);
            yield return For(1,_=>Face(90,4));
            // SHOT=1: the same view with the kept ground and with all of it painted anew.
            foreach(bool keep in new[]{true,false})
            {
                game.Settings.keepGround=keep;
                yield return For(1,_=>Face(90,4));
                Shot(keep ? "doorstep-kept" : "doorstep-painted");
                yield return For(.2f,_=>Face(90,4));
            }
            game.Settings.keepGround=true;
            yield return Price("doorstep",_=>Face(90,4));
        }

        // Takes one part after another out of the view that stands and brings it back.
        IEnumerator Price(string place,Action<float> hold=null)
        {
            var groups=new Dictionary<string,List<Renderer>>();
            foreach(var part in FindObjectsByType<Renderer>())
                if(part.enabled && !part.forceRenderingOff && part.isVisible && part.sharedMaterial)
                {
                    string shader=part.sharedMaterial.shader.name;
                    if(!groups.TryGetValue(shader,out var list)) groups[shader]=list=new();
                    list.Add(part);
                }
            var trials=new List<(string name,Action<bool> set)>();
            foreach(var (shader,list) in groups)
                trials.Add(($"{list.Count} of {shader}",on=>{ foreach(var part in list) if(part) part.forceRenderingOff=!on; }));
            // Plants, animals and rocks have no renderer of their own, only a layer.
            int mask=game.eyes.cullingMask;
            for(int i=0;i<32;i++)
                if((mask>>i&1)!=0 && LayerMask.LayerToName(i) is {Length:>0} layer)
                {
                    int bit=1<<i;
                    trials.Add(("Layer "+layer,on=>game.eyes.cullingMask=on ? mask : mask&~bit));
                }
            foreach(var feature in Features((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline)) trials.Add((feature.name,feature.SetActive));
            trials.Add(("Ground keep",on=>game.Settings.keepGround=on));
            trials.Add(("Post processing",on=>game.eyes.GetUniversalAdditionalCameraData().renderPostProcessing=on));
            trials.Add(("Vegetation",on=>game.weather.GetComponent<FloraField>().enabled=on));
            bool clear=false;
            void Overcast(ScriptableRenderContext context,Camera camera) { if(clear) Shader.SetGlobalVector("_CloudSpan",Vector4.zero); }
            RenderPipelineManager.beginCameraRendering+=Overcast;
            trials.Add(("Clouds",on=>clear=!on));
            if(game.avionics && game.avionics.Ground.PerfGrid==true && game.avionics.GroundSeen)
                trials.Add(("Ground grid",on=>game.avionics.Ground.PerfGrid=on));
            for(int pass=0;pass<2;pass++)
                foreach(var (name,set) in trials)
                {
                    Leg(place+" | all");
                    yield return For(.3f,hold);
                    set(false);
                    Leg(place+" | settle");
                    yield return For(.15f,hold);
                    Leg(place+" | "+name);
                    yield return For(.3f,hold);
                    set(true);
                    Leg(place+" | settle");
                    yield return For(.15f,hold);
                }
            RenderPipelineManager.beginCameraRendering-=Overcast;
        }

        [Serializable]
        struct Moment
        {
            public double Latitude, Longitude, Altitude;
            public Quaternion Attitude;
        }

        // Hovers where a shot was taken, at the helm and seen from outside, on Robert's
        // settings. The journey beside a shot is the last autosave and can lie kilometres
        // away, so HELIOPAUSE_PERF_STATE names the .json of the shot for the place.
        // The ground is kept, painted anew, painted and kept again.
        IEnumerator Hover()
        {
            game.Settings.Choose(Setting("PRESET","Low"));
            game.Settings.size=.7f;
            game.Settings.Save();
            Leg("loading");
            if(!Journey.Available) throw new InvalidOperationException("No readable journey in the perf save root");
            game.RequestContinue();
            for(float t=0;t<300 && (!game || game.Boarding || game.AtTitle);t+=Time.unscaledDeltaTime)
            {
                yield return null;
                if(!game) game=FindAnyObjectByType<Expedition>();
            }
            if(!game || game.Boarding || game.AtTitle) throw new InvalidOperationException("The saved flight did not open");
            keys.MakeCurrent();
            cap=-1;
            QualitySettings.vSyncCount=0;
            if(Setting("STATE","") is {Length:>0} shot)
            {
                var at=JsonUtility.FromJson<Moment>(File.ReadAllText(shot));
                game.Local.ManualEntry(at.Latitude,at.Longitude,at.Altitude,Vector3.zero);
                game.StopTurn(at.Attitude);
            }
            // Bakes and shaders of the arrival go on for a while.
            Leg("arrival");
            yield return For(12);
            var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var outside=typeof(Expedition).GetProperty("Exterior");
            foreach(bool exterior in new[]{false,true})
            {
                string place=exterior ? "outside" : "helm";
                outside.SetValue(game,exterior);
                yield return For(2);
                game.avionics.Ground.PerfGrid=!exterior;
                yield return For(5);
                Debug.Log(FormattableString.Invariant($"PERF hover {place} seat {game.Seat} hovering {game.Hovering} engine {game.EngineOn} altitude {game.Altitude:F2} clearance {game.Local.Clearance:F2} speed {game.Local.Velocity.magnitude:F2} grid {game.avionics.GroundSeen} eye {game.eyes.transform.position} scale {asset.renderScale} sync {QualitySettings.vSyncCount} cap {Application.targetFrameRate}"));
                foreach(float scale in new[]{.7f,.8f})
                {
                    RenderScale.Apply(asset,scale);
                    foreach(bool keep in new[]{true,false,false,true})
                    {
                        game.Settings.keepGround=keep;
                        Leg("settle");
                        yield return For(1);
                        Leg(FormattableString.Invariant($"{place} {scale} {(keep ? "kept" : "painted")}"));
                        yield return For(4);
                        if(scale<.75f) Shot(place+(keep ? "-kept" : "-painted"));
                    }
                }
                RenderScale.Apply(asset,.7f);
                yield return For(1);
                if(Setting("PRICE","1")=="1") yield return Price(place);
                // Does the display clock take the time of the graphics card away, and does load?
                QualitySettings.vSyncCount=1;
                foreach(float scale in new[]{.7f,2f})
                {
                    RenderScale.Apply(asset,scale);
                    Leg("settle");
                    yield return For(1);
                    Leg(FormattableString.Invariant($"{place} sync {scale}"));
                    int from=timings;
                    yield return For(3);
                    int none=0;
                    for(int i=from;i<timings;i++) if(samples[i].gpu==0) none++;
                    Debug.Log($"PERF hover {place} sync {scale}: {none} of {timings-from} frames without a GPU time");
                }
                QualitySettings.vSyncCount=0;
                RenderScale.Apply(asset,.7f);
            }
            game.avionics.Ground.PerfGrid=null;
        }

        // Short release route. Walk the last stretch with real input, then
        // put the nozzle at the same offset regardless of walking speed.
        Vector3 ironMark;
        IEnumerator WalkToIron()
        {
            while(TitleView.Covers) yield return null;
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Expected Swift");
            var start=LandingSite.Current;
            Debug.Log(FormattableString.Invariant($"PERF release {start.East} {start.North} sync {QualitySettings.vSyncCount} cap {Application.targetFrameRate} Hz {Screen.currentResolution.refreshRateRatio.value} preset {game.Settings.preset}"));
            Leg("exit");
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var hatch=game.Hull.Side;
            float heading=Mathf.Atan2(hatch.Out.x,hatch.Out.z)*Mathf.Rad2Deg;
            Stand(hatch.Landing,heading);
            game.CrewHatch(true);
            yield return For(1.5f);
            yield return For(2,_=>Press(Key.W));
            Press();
            if(!game.Outside) throw new InvalidOperationException("Still inside Swift");
            Leg("iron setup");
            var hud=game.GetComponent<Instruments>();
            for(float t=0;t<3 && !hud.StarterRock(out ironMark);t+=Time.unscaledDeltaTime)
                yield return null;
            if(!hud.StarterRock(out ironMark)) throw new InvalidOperationException("No quest iron mark");
            var at=ironMark;
            // Use the same foot of the steps as StarterRock, independent of exit timing.
            var approach=Vector3.ProjectOnPlane(at-(hatch.Sill+hatch.Out*4.1f),Vector3.up);
            var way=approach.normalized;
            float yaw=Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg;
            Debug.Log($"PERF iron mark {at:F2}");
            // Keep the approach on the visible side of the rock.
            float distance=Mathf.Min(12,approach.magnitude);
            Stand(Ground(at-way*distance)+Vector3.up*.05f,yaw);
            yield return For(1);
            Leg("walk");
            Press(Key.W);
            for(float t=0;t<5 && Vector3.Dot(at-game.transform.position,way)>3;t+=Time.unscaledDeltaTime)
            {
                Face(yaw,15);
                yield return null;
            }
            Press();
            Leg("dig setup");
            Stand(Ground(at-way*3)+Vector3.up*.05f,yaw);
            yield return For(1);
        }

        LandingSite Graphite(LandingSite home)
        {
            var veins=new List<Lode>();
            PulseVeins.Search(0,home.East,home.North,ShipType.Swift.OreRange,veins);
            foreach(var vein in veins)
            {
                if(vein.ore!=Matter.Graphite || !PulseVeins.Outcrop(0,vein,out double x,out double z)) continue;
                for(int i=0;i<96;i++)
                {
                    int e=4*(int)Math.Round(x/4+(6+i/16)*Math.Cos(i*2.4));
                    int n=4*(int)Math.Round(z/4+(6+i/16)*Math.Sin(i*2.4));
                    if(LandingSite.Survey(0,e,n,OceanWorld.Height(e,n),out var site,out _)) return site;
                }
            }
            throw new InvalidOperationException("No landing near graphite");
        }

        IEnumerator FurnaceFlight(HomeSite site,Open free)
        {
            Leg("furnace setup");
            var ledger=game.Home.Ledger;
            var spot=new HomeFitting { Kind=HomeKind.Furnace,Mount=HomeMount.Floor };
            var centre=HomeShape.Centre(HomeShape.Origin);
            var no=HomeRefusal.Loose;
            for(int side=0;side<4;side++)
            {
                float yaw=90*side;
                var back=Quaternion.Euler(0,yaw,0)*Vector3.back;
                var p=centre+back*(HomeShape.Cell/2-HomeShape.Bulk(spot.Kind).z-.02f);
                spot.Set(HomeBuild.Within(site,spot.Kind,p,yaw,p+Vector3.up*.2f),yaw);
                no=ledger.TestFit(site,spot,0,free);
                if(no==HomeRefusal.None) break;
            }
            if(no==HomeRefusal.None)
                no=ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision,
                    Kind=spot.Kind, Anchor=site.Anchor, Spot=spot },free,out site);
            if(no!=HomeRefusal.None) throw new InvalidOperationException("Furnace placement "+no);
            if(game.Home.Of(site) is HomeField.View view) view.Stale=true;
            game.Home.Locate(site,out var origin,out var facing);
            Stand(origin+facing*centre+Vector3.up*.15f,Quaternion.LookRotation(facing*(spot.Position-centre)).eulerAngles.y);
            yield return For(1);
            Leg("furnace");
            foreach(var item in site.Fittings.Values)
                if(item.Kind==HomeKind.Furnace) game.Pack.Unlock(game,site,item.Id);
            // For unpauses the game, which hides the furnace window.
            if(Wants("hour")) yield return HourPairs("furnace");
            else yield return Rest(3);
            if(!game.Pack.Open || game.Pack.Oven==null) throw new InvalidOperationException("Furnace closed");
            game.Pack.Close(game);

            if(Wants("hour"))
            {
                game.CrewHatch(false);
                Sit(Expedition.Station.Helm);
                if(!game.EngineOn) game.HelmAction("Engine");
                yield return For(DriveResponse.StartSeconds+1);
                yield return HourPairs("lift",i=>{ if(i==0) Press(Key.Space); if(i==120) Press(); });
                if(!game.Hovering) throw new InvalidOperationException("Failed to lift");
                yield break;
            }
            Leg("flight setup");
            var home=LandingSite.Current;
            var target=Graphite(home);
            var delta=new Vector2((float)(target.East-home.East),
                (float)Math.IEEERemainder(target.North-home.North,2*Math.PI*OceanWorld.Radius));
            Debug.Log($"PERF graphite berth {target.East} {target.North}, flight {delta.magnitude:F0} m");
            game.CrewHatch(false);
            Sit(Expedition.Station.Helm);
            if(!game.EngineOn) game.HelmAction("Engine");
            yield return For(DriveResponse.StartSeconds+.5f);
            var course=Quaternion.LookRotation(new Vector3(delta.x,0,delta.y));
            Leg("graphite");
            yield return For(10,t=>{
                float u=Mathf.Clamp01(t/8);
                double e=home.East+delta.x*u, n=home.North+delta.y*u;
                float height=Mathf.Max(0,OceanWorld.Height(e,n))+Mathf.Lerp(65,8,Mathf.Clamp01((t-8)/2));
                game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,height,
                    u<1 ? new Vector3(delta.x,0,delta.y)/8 : Vector3.zero);
                game.StopTurn(Quaternion.Slerp(course,target.Pose,Mathf.Clamp01((t-8)/2)));
            });
            Leg("landing");
            Press(Key.C);
            for(float t=0;game.Hovering && t<20;t+=Time.unscaledDeltaTime) yield return null;
            Press();
            if(game.Hovering) throw new InvalidOperationException("Graphite landing failed");
            yield return For(3);
            Leg("return setup");
            game.Local.Park(home);
            game.StopTurn(home.Pose);
            BinarySystem.Reset(BinarySystem.Time+SolarSystem.Period*.5);
            yield return For(3);
            Sit(Expedition.Station.Walking);
            game.Home.Locate(site,out origin,out facing);
            Leg("night");
            Stand(Ground(origin+facing*new Vector3(0,0,-7))+Vector3.up*.05f,facing.eulerAngles.y);
            // Keep at least 100 views for p99 even if first use stalls.
            // Only the camera clock is limited. Update records the full gaps.
            for(float t=0;t<5;t+=Mathf.Min(Time.unscaledDeltaTime,.05f))
            {
                if(game.Paused) game.SetPaused(false);
                Face(facing.eulerAngles.y+35*Mathf.Sin(t),6);
                yield return null;
            }
        }

        // Both players reach each stop before the first block. The idle player
        // sleeps on its main thread, so it cannot submit more frames. Measure
        // real Update intervals, never the fixed simulation clock or the wait.
        IEnumerator HourPairs(string place,Action<int> action=null)
        {
            string root=Setting("GATE","");
            int side=int.Parse(Setting("SIDE",""));
            string Token(int step)=>Path.Combine(root,place+"-"+step);
            void Await(int step)
            {
                var watch=Stopwatch.StartNew();
                while(!File.Exists(Token(step)))
                {
                    if(watch.Elapsed.TotalSeconds>240) throw new TimeoutException(Token(step));
                    System.Threading.Thread.Sleep(2);
                }
            }
            Time.captureDeltaTime=1f/60;
            File.WriteAllText(Token(-1-side),"");
            Await(-2+side);
            int frame=0;
            for(int round=0;round<8;round++)
            for(int part=0;part<4;part++)
            {
                int first=round%2;
                if((part==0 || part==3 ? first : 1-first)!=side) continue;
                int step=round*4+part;
                if(step>0) Await(step-1);
                Leg($"hour-{place}-{round}-{part}");
                Debug.Log($"PERF scale {((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).renderScale} sync {QualitySettings.vSyncCount} cap {Application.targetFrameRate}");
                for(int i=0;i<40;i++)
                {
                    if(place!="furnace" && game.Paused) game.SetPaused(false);
                    action?.Invoke(frame++);
                    yield return null;
                }
                File.WriteAllText(Token(step),"");
            }
            Await(31);
            Leg("transfer");
            for(int i=0;i<BoundaryFrames;i++) yield return null;
            Time.captureDeltaTime=0;
        }

        // Replay first use before the background shader survey has time to finish.
        // State snapshots write to disk, so enable them only on a separate diagnostic run.
        IEnumerator Settle()
        {
            Leg("loading");
            // Creative chooses a fresh random site when given the first journey seed.
            bool hour=Wants("hour");
            if(release || hour) game.RequestJourney();
            else if(Setting("SAVE","").Length==0) game.RequestNew();
            else if(Journey.Available) game.RequestContinue();
            else throw new InvalidOperationException("No readable journey in the perf save root");
            yield return null;
            while(!game || game.Boarding)
            {
                yield return null;
                if(!game) game=FindAnyObjectByType<Expedition>();
            }
            if(game.AtTitle || game.InOrbit) throw new InvalidOperationException("Expected a surface flight");
            keys.MakeCurrent();
            void Snapshot(string name)
            {
                if(states && !states.SaveToFile(Path.Combine(Folder,name+".graphicsstate")))
                    throw new InvalidOperationException("Cannot save "+name);
            }
            if(hour)
            {
                while(TitleView.Covers) yield return null;
                if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Expected Swift");
                game.Settings.size=.7f;
                game.Settings.Revision++;
                var siteStart=LandingSite.Current;
                Debug.Log($"PERF hour {siteStart.East} {siteStart.North} Hz {Screen.currentResolution.refreshRateRatio.value}");
                yield return HourPairs("wake");
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                yield return HourPairs("cabin",i=>Face(i*360f/640,5));
                var hatch=game.Hull.Side;
                Stand(hatch.Landing,Mathf.Atan2(hatch.Out.x,hatch.Out.z)*Mathf.Rad2Deg);
                game.CrewHatch(true);
                yield return For(2);
                yield return HourPairs("landing");
                Stand(Ground(new Vector3(18,0,4))+Vector3.up*.05f,0);
                yield return For(2,_=>Face(0,55));
            }
            else if(release) yield return WalkToIron();
            else
            {
                if(RecordedSettlement)
                {
                    var berth=LandingSite.Current;
                    if(ReliefMap.Revision!=1 || !LandingSite.Survey(0,(int)berth.East,(int)berth.North,OceanWorld.Height(berth.East,berth.North),out var fit,out _) ||
                        Vector3.Angle(fit.Normal,berth.Normal)>.05f)
                        throw new InvalidOperationException($"Missing settlement slope at {berth.East},{berth.North} on Vesper {ReliefMap.Revision}");
                    Debug.Log($"PERF settle at {berth.East},{berth.North} slope {Vector3.Angle(fit.Normal,Vector3.up):F3} degrees");
                }
                Leg("lift");
                Sit(Expedition.Station.Helm);
                if(!game.EngineOn) game.HelmAction("Engine");
                yield return For(DriveResponse.StartSeconds+1);
                yield return For(1.5f,_=>Press(Key.Space));
                Press();
                if(!game.Hovering) throw new InvalidOperationException("Failed to lift");
                if(Setting("RECORD","0")=="1")
                {
                    states=new GraphicsStateCollection();
                    if(!states.BeginTrace()) throw new InvalidOperationException("Cannot trace settlement");
                }
                Leg("landing");
                for(float t=0;game.Hovering && t<20;t+=Time.unscaledDeltaTime)
                {
                    Press(Key.C);
                    yield return null;
                }
                Press();
                if(game.Hovering) throw new InvalidOperationException("Failed to land");
                yield return For(2);
                Debug.Log($"PERF landing camera {game.eyes.pixelWidth}x{game.eyes.pixelHeight} scale {((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).renderScale} sync {QualitySettings.vSyncCount} cap {Application.targetFrameRate}");
                Snapshot("landing");
                Leg("exit");
                Sit(Expedition.Station.Walking);
                yield return For(1);
                Snapshot("exit");
                Leg("dig setup");
                Stand(Ground(new Vector3(18,0,4))+Vector3.up*.05f,0);
                yield return For(2,_=>Face(0,55));
            }
            // The tool ring selects a multi-tool mode or a separate tool on older belts.
            IEnumerator Hold(Inventory.Tool tool,Vector2 direction)
            {
                if(game.Pack.Function==tool) yield break;
                var mouse=Mouse.current;
                Press(Key.Backquote);
                if(release || hour) yield return null;
                InputSystem.QueueStateEvent(mouse,new MouseState { delta=direction*90 });
                yield return null;
                InputSystem.QueueStateEvent(mouse,new MouseState());
                Press();
                yield return null;
                if(game.Pack.Function!=tool)
                    throw new InvalidOperationException($"Could not equip {tool}, held {game.Pack.Held} with function {game.Pack.Function}");
            }
            IEnumerator Dig(bool ore)
            {
                Matter collected=Matter.Air;
                void Landed(Inventory.Tool item) => collected=Stuff.Ore(item);
                var mouse=InputSystem.AddDevice<Mouse>();
                game.Goods.Flight.Landed+=Landed;
                try
                {
                    mouse.MakeCurrent();
                    yield return null;
                    digging=mouse;
                    yield return Hold(Inventory.Tool.Mover,Vector2.up);
                    // The ring consumes its release frame. Give the open tool a tick
                    // to check both the sight line and the path from the nozzle.
                    float pitch=ore?78:55, yaw=0;
                    float start=Time.realtimeSinceStartup;
                    while(true)
                    {
                        if(game.Paused) game.SetPaused(false);
                        if(release)
                        {
                            var ray=ironMark-game.eyes.transform.position;
                            yaw=Mathf.Atan2(ray.x,ray.z)*Mathf.Rad2Deg;
                            pitch=-Mathf.Atan2(ray.y,new Vector2(ray.x,ray.z).magnitude)*Mathf.Rad2Deg;
                        }
                        Face(yaw,pitch);
                        yield return null;
                        if(game.Cutter.Free && game.Cutter.PerfAimed) break;
                        float elapsed=Time.realtimeSinceStartup-start;
                        if(elapsed>5)
                            throw new InvalidOperationException($"Dig setup timed out: free {game.Cutter.Free}, aimed {game.Cutter.PerfAimed}, feet {game.transform.position}, yaw {yaw}");
                        // Soil can be reached on another side of the same spot.
                        // Keep the original bearing for a specific ore vein.
                        if(!ore && yaw<270 && elapsed>1+yaw/90)
                        {
                            yaw+=90;
                            Face(yaw,pitch);
                            yield return null;
                        }
                    }
                    Debug.Log($"PERF dig yaw {yaw}, pitch {pitch}");
                    float before=game.Cutter.Hopper;
                    int held=0, frames=0;
                    Leg(ore?"ore":"dig");
                    InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Left));
                    if(hour)
                    {
                        yield return HourPairs("pit",i=>{
                            Face(yaw,pitch);
                            if(game.Hands.Held(Act.Dig)) held++;
                            frames++;
                        });
                    }
                    else for(float t=0;t<(ore?8:4);t+=Time.unscaledDeltaTime)
                    {
                        Face(yaw,pitch);
                        yield return null;
                        if(game.Paused) game.SetPaused(false);
                        if(game.Hands.Held(Act.Dig)) held++;
                        frames++;
                    }
                    InputSystem.QueueStateEvent(mouse,new MouseState());
                    Face(0,pitch);
                    yield return For(1);
                    Debug.Log($"PERF collected {collected}, hopper {before} to {game.Cutter.Hopper}, dig held {held}/{frames} frames");
                    // Mining a visible rock can deliver iron without taking any soil.
                    if(release)
                    {
                        if(game.Pack.Store.Holds(Stuff.Item(Matter.Iron))<=0)
                            throw new InvalidOperationException("No starter iron collected");
                        yield break;
                    }
                    if(ore && collected==Matter.Air) throw new InvalidOperationException("No ore collected");
                    if(game.Cutter.Hopper<=before) throw new InvalidOperationException("No soil collected");
                }
                finally
                {
                    digging=null;
                    game.Goods.Flight.Landed-=Landed;
                    InputSystem.RemoveDevice(mouse);
                }
            }
            yield return Dig(release);
            Snapshot("ground");
            if(!hour)
            {
                Leg("builder");
                if(release)
                {
                    Press(Key.Digit2);
                    yield return null;
                    Press();
                }
                else yield return Hold(Inventory.Tool.Builder,Vector2.down);
                yield return For(2);
                Snapshot("builder");
                Leg("wheel");
                Press(Key.Q);
                yield return For(2);
                if(!game.Build.Choosing) throw new InvalidOperationException("Wheel did not open");
                Press();
                yield return For(1);
                Snapshot("wheel");
            }
            Leg("shelter setup");
            var ledger=game.Home.Ledger;
            var free=new Open(game.Home);
            ledger.Provision(0,20000);
            var site=ShelterRoom(free,out var shelter);
            game.Home.Locate(site,out var centre,out var facing);
            float yaw=facing.eulerAngles.y;
            Stand(Ground(centre+facing*new Vector3(0,0,-7))+Vector3.up*.05f,yaw);
            yield return For(2,_=>Face(yaw,12));
            Snapshot("beforeShelter");
            Leg("shelter");
            var placed=ledger.Commit(shelter,free,out site);
            if(placed!=HomeRefusal.None) throw new InvalidOperationException("Shelter placement failed "+placed);
            if(hour) yield return HourPairs("base",i=>Face(yaw,12));
            else yield return For(4,_=>Face(yaw,12));
            Snapshot("shelter");
            if(release || hour)
            {
                yield return FurnaceFlight(site,free);
                yield break;
            }
            foreach(var kind in new[]{HomeKind.Charger,HomeKind.Pad})
            {
                Leg(kind+" plan");
                typeof(HomeBuild).GetMethod("Pick",Hidden).Invoke(game.Build,new object[]{kind});
                yield return For(3,_=>Face(yaw+70,18));
                Snapshot(kind+"Plan");
                Leg(kind+" setup");
                HomeFitting fitting=default;
                var no=HomeRefusal.Loose;
                var anchor=site.Anchor;
                for(int i=0;i<32;i++)
                {
                    float x=kind==HomeKind.Charger?5:12, z=-4+i%8;
                    x+=i/8;
                    if(!game.Home.Ground(anchor.World,anchor.East+x,anchor.North+z,out float y)) continue;
                    fitting=new HomeFitting { Kind=kind, Mount=HomeMount.Ground,
                        State=kind==HomeKind.Charger?HomeFitting.OneBay:(byte)0 };
                    fitting.Set(new Vector3(x,y-anchor.Level,z),0);
                    no=ledger.TestFit(site,fitting,0,free);
                    if(no==HomeRefusal.None) break;
                }
                if(no!=HomeRefusal.None) throw new InvalidOperationException(kind+" setup failed "+no);
                yield return null;
                Leg(kind.ToString());
                no=ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision,
                    Kind=kind, Anchor=anchor, Spot=fitting },free,out _);
                if(no!=HomeRefusal.None) throw new InvalidOperationException(kind+" placement failed "+no);
                if(game.Home.Of(site) is HomeField.View view) view.Stale=true;
                yield return For(kind==HomeKind.Pad?10:4,_=>Face(yaw+70,12));
                Snapshot(kind.ToString());
            }
            if(Wants("short")) yield break;
            Leg("weld");
            if(site.Pads.Count!=1) throw new InvalidOperationException("Expected one pad");
            foreach(var pad in site.Pads.Values)
            {
                for(float t=0;t<120 && pad.Seams==0;t+=Time.unscaledDeltaTime) yield return null;
                Debug.Log($"PERF pad {pad.Count} plates, seams {pad.Seams}");
                if(pad.Seams==0) throw new InvalidOperationException("No completed weld");
            }

            // The seed's clearing has no shallow vein. Keep its first actions
            // comparable, then move to a second landing for ore collection.
            Leg("ore setup");
            int world=OceanWorld.World;
            var veins=new List<Lode>();
            PulseVeins.Search(world,game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,4500,veins);
            foreach(var vein in veins)
            {
                if(!Smelt.Uses(vein.ore) || !PulseVeins.Outcrop(world,vein,out double x,out double z)) continue;
                var ground=Strata.Layers(world,x,z);
                if(ground.x<2 || ground.y>1.4f || !vein.Holds(new Unity.Mathematics.float3(
                    (float)(x-vein.x),ground.x-1.5f-vein.y,(float)(z-vein.z)),1.5f)) continue;
                for(int i=0;i<48;i++)
                {
                    int e=4*(int)Math.Round(x/4+8*Math.Cos(i*2.4)), n=4*(int)Math.Round(z/4+8*Math.Sin(i*2.4));
                    if(!LandingSite.Survey(world,e,n,OceanWorld.Height(e,n),out var berth,out _)) continue;
                    Debug.Log($"PERF {vein.ore} at {x:F2} {z:F2}, landing {e} {n}");
                    Sit(Expedition.Station.Helm);
                    game.Local.Park(berth);
                    game.StopTurn(berth.Pose);
                    yield return For(5);
                    Sit(Expedition.Station.Walking);
                    var offset=FreightRoute.Offset(game,x,z);
                    var at=Quaternion.Inverse(game.Rotation)*new Vector3(offset.x,ground.x-game.Local.Position.y,offset.y);
                    Stand(Ground(at-Vector3.forward*.65f)+Vector3.up*.05f,0);
                    yield return For(2,_=>Face(0,78));
                    Snapshot("beforeOre");
                    yield return Dig(true);
                    yield break;
                }
            }
            throw new InvalidOperationException($"No landing near shallow ore among {veins.Count} veins");
        }

        // Synthetic finished rooms, through the same ledger path as a restored
        // home. Skip building stock and placement so only the standing home varies.
        static void Rooms(HomeSite site,int blocks)
        {
            void Add(ushort key,HomeKind kind) => site.Parts.Add(key,new HomePart(key,kind));
            const int level=HomeShape.Ground;
            int first=HomeShape.First-2*blocks;
            for(int row=0;row<blocks;row++)
            for(int col=0;col<blocks;col++)
            {
                // Each 4 by 4 room contributes 32 horizontal and 18 upright
                // panels. Shared edges leave room for longer partitions.
                for(int j=0;j<4;j++)
                for(int i=0;i<4;i++)
                {
                    int x=first+4*col+i,z=first+4*row+j;
                    ushort floor=HomeShape.Key(x,z,level,HomeShape.Floor);
                    Add(floor,HomeKind.Deck);
                    Add(HomeShape.Key(x,z,level+1,HomeShape.Floor),HomeKind.Roof);
                    if(i==0) Add(HomeShape.Edge(floor,3,level),j==1?HomeKind.Door:HomeKind.Wall);
                    if(j==0) Add(HomeShape.Edge(floor,2,level),i==1?HomeKind.Window:HomeKind.Wall);
                    if(i==3 && col==blocks-1) Add(HomeShape.Edge(floor,1,level),HomeKind.Window);
                    if(j==3 && row==blocks-1) Add(HomeShape.Edge(floor,0,level),HomeKind.Wall);
                    if(i==1 && j<2) Add(HomeShape.Edge(floor,1,level),HomeKind.Wall);
                    if(col<blocks-1 && i==0) Add(HomeShape.Edge(floor,1,level),j==2?HomeKind.Door:HomeKind.Wall);
                    if(row<blocks-1 && j==1) Add(HomeShape.Edge(floor,0,level),i==2?HomeKind.Door:HomeKind.Wall);
                }
            }
        }

        // Same deck and 21 charged batteries even for the empty control.
        // 1260 kW covers 60 furnaces at 20 kW apiece with room to spare.
        static void Workshop(HomeSite site,int count)
        {
            for(int i=0;i<81;i++)
            {
                ushort key=HomeShape.Key(HomeShape.First-4+i/9,HomeShape.First-4+i%9,HomeShape.Ground,HomeShape.Floor);
                site.Parts.Add(key,new HomePart(key,HomeKind.Deck));
                if(i>=count && i<60) continue;
                ushort id=(ushort)(i+1);
                var kind=i<60?HomeKind.Furnace:HomeKind.Battery;
                var spot=new HomeFitting { Id=id, Kind=kind, Mount=HomeMount.Floor };
                spot.Set(HomeShape.Centre(key),-90);
                site.Fittings.Add(id,spot);
                if(kind!=HomeKind.Furnace) continue;
                var store=HomeShape.Store(kind);
                site.Lockers.Add(id,store);
                if(store.Put(Stuff.Item(Matter.Copper),24,0)!=24)
                    throw new InvalidOperationException("Cannot stock furnace "+id);
            }
        }

        IEnumerator Smelting(HomeSite site,int count,float yaw)
        {
            int recipe=Smelt.Row(Matter.Copper);
            var previous=new float[count];
            float next=0;
            int samples=0,frames=0;
            void Observe(float t)
            {
                Face(yaw+35*Mathf.Sin(t*Mathf.PI/5),0);
                frames++;
                bool sample=t>=next;
                for(ushort id=1;id<=count;id++)
                {
                    var state=site.Furnaces[id].State;
                    if(!state.Running || state.Starved || state.Heat<=0 || state.Recipe!=recipe)
                        throw new InvalidOperationException($"Inactive furnace {id} at {t}s");
                    if(!sample) continue;
                    // Each new batch takes one copper and resets Done.
                    float work=23-site.Lockers[id].Holds(Stuff.Item(Matter.Copper))+state.Done;
                    if(samples>0 && work<=previous[id-1])
                        throw new InvalidOperationException($"Stalled furnace {id} at {t}s");
                    previous[id-1]=work;
                }
                if(sample) { samples++; next=t+2; }
            }
            Leg("machines "+count);
            yield return For(30,Observe);
            Debug.Log($"PERF machines {count} powered_frames {frames} progress_samples {samples} first_batches {(count>0?previous[0]:0):F2}");
        }

        IEnumerator StressHome()
        {
            int blocks=int.Parse(Setting("BLOCKS","1"));
            int machines=Wants("machines")?int.Parse(Setting("MACHINES","5")):-1;
            int parts=machines>=0?81:50*blocks*blocks;
            bool resume=Setting("SAVE","").Length>0;
            Leg(resume?"continue":"new");
            var clock=Stopwatch.StartNew();
            if(resume) game.RequestContinue(); else game.RequestNew();
            yield return null;
            while(!game || game.Boarding || TitleView.Covers)
            {
                if(clock.Elapsed.TotalSeconds>300) throw new TimeoutException("Home boarding");
                if(!game) game=FindAnyObjectByType<Expedition>();
                yield return null;
            }
            if(game.AtTitle || game.InOrbit || game.JourneyError!=null)
                throw new InvalidOperationException("Home needs a surface flight "+game.JourneyError);
            double refresh=Screen.currentResolution.refreshRateRatio.value;
            bool synced=machines<0 && Setting("SYNC","")=="1";
            int beats=PictureOptions.Beats(60,refresh);
            if(synced)
            {
                if(beats==0) throw new InvalidOperationException("Display cannot sync to 60");
                QualitySettings.vSyncCount=beats;
            }
            Debug.Log($"PERF home refresh {refresh} Hz");
            Debug.Log(FormattableString.Invariant($"PERF home {parts} resume {resume} boarding_ms {clock.Elapsed.TotalMilliseconds:F1} sync {QualitySettings.vSyncCount} cap {cap}"));
            Leg("prepare");
            keys.MakeCurrent();
            Sit(Expedition.Station.Walking);
            yield return For(4);
            var ledger=game.Home.Ledger;
            var anchor=new HomeAnchor { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius+42,
                North=game.SurfaceAngle*OceanWorld.Radius };
            if(!game.Home.Ground(anchor.World,anchor.East,anchor.North,out anchor.Level))
                throw new InvalidOperationException("Missing home ground");
            anchor.Level+=1;
            var plan=ledger.Create(anchor,game.FreightPeer);
            if(machines>=0) Workshop(plan,machines);
            else Rooms(plan,blocks);
            if(plan.Parts.Count!=parts) throw new InvalidOperationException("Wrong home size");
            if(!resume && parts>0) ledger.Adopt(plan,game.Home);
            if(ledger.Sites.Count!=(parts==0?0:1) || ledger.Unread.Count!=0)
                throw new InvalidOperationException("Missing or unexpected home");
            var site=parts==0?plan:ledger.Sites[0];
            if(machines>=0 && !resume)
                for(ushort id=61;id<=81;id++) site.Power.Set(id,true,HomePower.Battery);
            void Check()
            {
                if(machines>=0)
                {
                    if(site.Fittings.Count!=machines+21) throw new InvalidOperationException("Wrong workshop size");
                    foreach(var f in plan.Fittings.Values)
                        if(site.Fittings[f.Id].Kind!=f.Kind) throw new InvalidOperationException("Wrong fitting "+f.Id);
                }
                if(site.Parts.Count!=parts) throw new InvalidOperationException("Home size changed");
                foreach(var p in plan.Parts.Values)
                    if(!site.Parts.TryGetValue(p.Key,out var actual) || actual.Kind!=p.Kind)
                        throw new InvalidOperationException("Wrong panel "+p.Key);
                Debug.Log($"PERF home {parts} supported {site.Bearing.Count} anchor {site.Anchor.East:F1} {site.Anchor.North:F1}");
            }
            Check();
            game.Home.Locate(site,out var centre,out var facing);
            var feet=Ground(centre-facing*Vector3.right*32)+Vector3.up*.05f;
            var toward=centre-feet;
            float yaw=Mathf.Atan2(toward.x,toward.z)*Mathf.Rad2Deg;
            Stand(feet,yaw);
            yield return For(10,_=>Face(yaw,0));
            if(machines>=0)
            {
                yield return Smelting(site,machines,yaw);
                Leg("check");
            }
            else
            {
                // Keep reflection faces on the same clock as frames.tsv. Write only
                // after the sweep, since a file write can itself miss a refresh.
                var faces=new List<(double at,int mask,int width)>(512);
                void FaceDraw(ScriptableRenderContext context,Camera camera)
                {
                    if(camera.cameraType==CameraType.Reflection)
                        faces.Add((Time.realtimeSinceStartupAsDouble,camera.cullingMask,camera.pixelWidth));
                }
                int sync=QualitySettings.vSyncCount;
                if(synced && sync!=beats) throw new InvalidOperationException("Lost display sync");
                Leg("home "+parts);
                RenderPipelineManager.beginCameraRendering+=FaceDraw;
                try
                {
                    yield return For(30,t=>Face(yaw+35*Mathf.Sin(t*Mathf.PI/5),0));
                }
                finally { RenderPipelineManager.beginCameraRendering-=FaceDraw; }
                Leg("check");
                if(QualitySettings.vSyncCount!=sync) throw new InvalidOperationException("Home sync changed");
                using(var trace=new StreamWriter(Path.Combine(Folder,"reflections.tsv")))
                {
                    trace.WriteLine("at\tmask\twidth");
                    foreach(var face in faces)
                        trace.WriteLine(FormattableString.Invariant($"{face.at:F6}\t{face.mask}\t{face.width}"));
                }
            }
            Check();
            if(resume) yield break;
            var file=new FileInfo(Path.Combine(Folder,"save","Journey.sav"));
            var before=file.LastWriteTimeUtc;
            clock.Restart();
            Journey.Save(game);
            clock.Stop();
            file.Refresh();
            if(!file.Exists || file.LastWriteTimeUtc==before)
                throw new IOException("Home checkpoint was not written");
            Debug.Log(FormattableString.Invariant($"PERF home {parts} save_ms {clock.Elapsed.TotalMilliseconds:F2} bytes {file.Length}"));
            // Keep the exact measured checkpoint, even if quitting saves again.
            file.CopyTo(Path.Combine(Folder,"home.sav"));
        }

        // A pair of builders lays pads beside the ship while the pilot walks by, and
        // once more with nobody at work in view. HELIOPAUSE_SHIP names the ship.
        IEnumerator Yard()
        {
            BinarySystem.Reset(0);
            var ledger=game.Home.Ledger;
            var free=new Open(game.Home);
            ledger.Provision(0,20000);
            HomeSite site=null;
            HomeRefusal Fit(HomeSite at,HomeAnchor anchor,HomeKind kind,Vector3 spot,out HomeSite found)
            {
                var f=new HomeFitting { Kind=kind, Mount=HomeMount.Ground };
                f.Set(spot,0);
                return ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=at?.Id??0, Revision=at?.Revision??0, Kind=kind, Anchor=anchor, Spot=f },free,out found);
            }
            string why="";
            for(int i=0;i<400 && site==null;i++)
            {
                float r=20+i%20, a=i*2.399963f;
                var way=game.Rotation*new Vector3(Mathf.Sin(a)*r,0,Mathf.Cos(a)*r);
                var anchor=new HomeAnchor { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius+way.x, North=game.SurfaceAngle*OceanWorld.Radius+way.z };
                if(!game.Home.Ground(anchor.World,anchor.East,anchor.North,out anchor.Level) || anchor.Level<1) continue;
                float Up(float x,float z) => game.Home.Ground(anchor.World,anchor.East+x,anchor.North+z,out float y) ? y-anchor.Level : 0;
                var no=Fit(null,anchor,HomeKind.Charger,new Vector3(0,Up(0,0),0),out var made);
                if(no!=HomeRefusal.None) { why=no.ToString(); continue; }
                int pads=0;
                foreach(var p in new[]{new Vector2(0,7),new(7,7),new(-7,7),new(7,0),new(-7,0)})
                {
                    no=Fit(made,made.Anchor,HomeKind.Pad,new Vector3(p.x,Up(p.x,p.y),p.y),out _);
                    if(no==HomeRefusal.None) pads++; else why=no.ToString();
                }
                if(pads>0) { site=made; Debug.Log(FormattableString.Invariant($"PERF yard candidate {i}, {pads} pads, {way.x:F0} east {way.z:F0} north of the ship")); }
                else ledger.Drop(made);
            }
            if(site==null) throw new InvalidOperationException("No room for a yard, last "+why);
            foreach(var bay in new List<HomeFitting>(site.Fittings.Values))
                if(bay.Kind==HomeKind.Charger)
                {
                    var pair=bay;
                    pair.State=0;
                    site.Fittings[pair.Id]=pair;
                    site.Crews[pair.Id]=new RobotCrew(pair.Id);
                }
            if(game.Home.Of(site) is HomeField.View view) view.Stale=true;
            string Tell()
            {
                int laid=0, busy=0;
                foreach(var pad in site.Pads.Values) laid+=pad.Count;
                foreach(var crew in site.Crews.Values) foreach(var unit in crew.Units) if(unit.Out) busy++;
                return $"{busy} builders out, {laid} plates laid";
            }
            game.Home.Locate(site,out var middle,out _);
            Leg("yard settle");
            Whole();
            var outward=Vector3.ProjectOnPlane(middle,Vector3.up).normalized;
            var across=Vector3.Cross(Vector3.up,outward);
            Vector3 On(Vector3 p) => Ground(new Vector3(p.x,middle.y,p.z))+Vector3.up*.05f;
            var from=On(outward*(middle.magnitude*.5f+3)-across*9);
            Stand(from,0);
            float Toward(Vector3 p) { var d=p-game.transform.position; return Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg; }
            yield return For(12,_=>Face(Toward(middle),4));
            Debug.Log("PERF yard before "+Tell());
            for(int pass=0;pass<2;pass++)
            {
                Stand(from,0);
                Whole();
                Leg("yard builders");
                yield return For(6,_=>Face(Toward(middle),4));
                if(pass==0) Shot("yard-builders");
                Leg("yard ship");
                yield return For(5,_=>Face(Toward(Vector3.zero),0));
                if(pass==0) Shot("yard-ship");
                Leg("yard walk");
                float along=Mathf.Atan2(across.x,across.z)*Mathf.Rad2Deg;
                yield return For(8,t=>{ Face(along+50*Mathf.Sin(t*1.6f),3); Press(Key.W); });
                Press();
                Leg("yard turn");
                yield return For(6,t=>Face(along+t*60,3));
            }
            Debug.Log(FormattableString.Invariant($"PERF yard after {Tell()}, {(game.transform.position-from).magnitude:F1} m from the start"));
        }

        // GroundLog budgets 32768 records for roughly four hours of continuous
        // work. Replay two strokes per second, one cut and one pour, settled as
        // on load. This measures the resulting ground, not the moving brush.
        IEnumerator Digging()
        {
            int minutes=int.Parse(Setting("MINUTES","60"));
            string save=Setting("SAVE","");
            bool resume=save.Length>0;
            Leg(resume?"continue":"new");
            var clock=Stopwatch.StartNew();
            if(!resume) game.RequestNew();
            else if(Journey.Available) game.RequestContinue();
            else throw new InvalidOperationException("Unreadable excavation checkpoint");
            yield return null;
            while(!game || game.Boarding || TitleView.Covers)
            {
                if(clock.Elapsed.TotalSeconds>300) throw new TimeoutException("Digging boarding");
                if(!game) game=FindAnyObjectByType<Expedition>();
                yield return null;
            }
            if(game.AtTitle || game.InOrbit || game.JourneyError!=null)
                throw new InvalidOperationException("Expected surface flight "+game.JourneyError);
            Debug.Log(FormattableString.Invariant($"PERF digging minutes {minutes} resume {resume} boarding_ms {clock.Elapsed.TotalMilliseconds:F1}"));
            Leg("prepare");
            keys.MakeCurrent();
            Sit(Expedition.Station.Walking);
            yield return For(4);
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            var back=Quaternion.Inverse(game.Rotation);
            Vector3 Local(float x,float z) => back*new Vector3(x,OceanWorld.IntactHeight(east+x,north+z)-game.Local.Position.y,z);
            if(!resume)
            {
                for(int site=0;site<minutes;site++)
                {
                    // Ten rows of six strokes per bank. Leave a clear approach
                    // at the west end of the first trench for the pilot.
                    for(int i=0;i<60;i++)
                    for(int bank=0;bank<2;bank++)
                    {
                        double x=east+24+8*(site/10)+.42*(i/10);
                        double z=north+8*((site+1)/2)*(site%2==0?-1:1)+4*bank+.36*(i%10)-1.62;
                        float y=OceanWorld.IntactHeight(x,z)+(bank==0?-.18f:.2f);
                        var change=new GroundChange(bank==0?GroundKind.Dig:GroundKind.Fill,GroundForm.Round,
                            new Unity.Mathematics.double3(x,y,z),default,.45f,0,(uint)BinarySystem.Time);
                        if(!change.On(OceanWorld.World) || GroundLog.Full) throw new InvalidOperationException("Invalid excavation");
                        GroundLog.Take(new GroundRecord(OceanWorld.World,change),true);
                    }
                    yield return null;
                }
            }
            var forward=back*Vector3.right;
            float yaw=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
            Stand(Ground(Local(18,0))+Vector3.up*.05f,yaw);
            yield return For(8,_=>Face(yaw,18));
            // Unsealed foam goes away after ten mild minutes. Only the recent
            // spray remains, up to the yard's 90 clumps.
            int drops=minutes>0?90:0;
            if(!resume)
                for(int i=0;i<drops;i++)
                    game.Foam.Take(FoamClump.Planet,new FoamYard.Drop {
                        At=Ground(Local(19.5f+.4f*(i/15),.4f*(i%15-7))), Normal=back*Vector3.up,
                        Seconds=.06f, Outer=true, Tint=(FoamTint)(i%4) });
            yield return For(5);
            Leg("excavation");
            yield return For(20,t=>Face(yaw+45*Mathf.Sin(t*Mathf.PI/5),18));
            Leg("checkpoint");
            var file=new FileInfo(Path.Combine(Folder,"save","Journey.sav"));
            if(!resume)
            {
                var before=file.LastWriteTimeUtc;
                clock.Restart();
                Journey.Save(game);
                clock.Stop();
                file.Refresh();
                if(!file.Exists || file.LastWriteTimeUtc==before) throw new IOException("Missing digging save");
                Debug.Log(FormattableString.Invariant($"PERF digging save_ms {clock.Elapsed.TotalMilliseconds:F2} bytes {file.Length}"));
                save=Path.Combine(Folder,"digging.sav");
                file.CopyTo(save);
            }
            // Compare every ground record and each surviving foam address.
            // Age keeps ticking while the pilot boards.
            var state=new StringBuilder(GroundLog.Capture());
            int foam=0;
            foreach(var c in game.Foam.All)
                if(c.Ship==FoamClump.Planet && c.Foamy)
                {
                    foam++;
                    state.AppendLine(FormattableString.Invariant($" {c.Tint} {c.Spot.World} {c.Spot.East:F3} {c.Spot.North:F3} {c.Spot.Level:F3}"));
                }
            float Relief(double z) => OceanWorld.Height(east+25,north+z)-OceanWorld.IntactHeight(east+25,north+z);
            Debug.Log(FormattableString.Invariant($"PERF digging east {east:F2} north {north:F2} pit_m {Relief(0):F3} heap_m {Relief(4):F3}"));
            Debug.Log($"PERF digging records {GroundLog.Order.Count} foam {foam} feet {game.transform.position}");
            if(foam!=drops || GroundLog.Order.Count<120*minutes) throw new InvalidOperationException("Incomplete excavation");
            if(!resume) File.WriteAllText(save+".txt",state.ToString());
            else if(File.ReadAllText(save+".txt")!=state.ToString()) throw new InvalidOperationException("Excavation changed on Continue");

            // Same low pass before and after two trips outside DugGround's
            // 440 m range. Keep transitions separate from the settled views.
            Sit(Expedition.Station.Helm);
            if(!game.EngineOn) game.HelmAction("Engine");
            yield return For(DriveResponse.StartSeconds+1);
            void Fly(float offset)
            {
                game.Local.ManualEntry((east+offset)/OceanWorld.Radius,north/OceanWorld.Radius,
                    Math.Max(0,OceanWorld.IntactHeight(east+offset,north))+35,Vector3.zero);
                game.StopTurn(Quaternion.Euler(42,90,0));
            }
            for(int visit=0;visit<3;visit++)
            {
                if(visit>0)
                {
                    Leg("away "+visit);
                    yield return For(12,_=>Fly(-900));
                }
                Leg("approach "+visit);
                yield return For(10,_=>Fly(0));
                Leg("overhead "+visit);
                yield return For(15,_=>Fly(0));
            }
            Leg("drain");
            for(int i=0;i<BoundaryFrames;i++) yield return null;
        }

        // Low over the trees round the landing site, the same three straight lines in every build.
        IEnumerator Woods()
        {
            BinarySystem.Reset(0);
            Sit(Expedition.Station.Helm);
            if(!game.EngineOn) game.HelmAction("Engine");
            yield return For(DriveResponse.StartSeconds+.5f);
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            const float speed=70;
            Whole();
            foreach(int course in new[]{30,150,270})
            {
                var way=Quaternion.Euler(0,course,0)*Vector3.forward;
                float height=0;
                double metres=0;
                void Fly(float t)
                {
                    float dt=Mathf.Min(Time.unscaledDeltaTime,.05f);
                    metres+=speed*dt;
                    double e=east+way.x*metres, n=north+way.z*metres;
                    float want=Mathf.Max(0,Mathf.Max(OceanWorld.Height(e,n),OceanWorld.Height(e+way.x*90,n+way.z*90)))+30;
                    height=height==0 ? want : Mathf.Lerp(height,want,dt*2);
                    game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,height,way*speed);
                    game.StopTurn(Quaternion.Euler(8,course,0));
                }
                Leg("woods settle");
                yield return For(5,_=>{ metres=0; Fly(0); });
                Leg("woods "+course);
                yield return For(9,Fly);
                Shot("woods-"+course);
            }
        }

        // Dye the ground colour after presentation. Only successful reprojection
        // can carry it forward. This leg blocks for GPU readback, never time it.
        IEnumerator CheckRefresh(string name,Action<int> move=null)
        {
            var end=new WaitForEndOfFrame();
            var keep=typeof(Weather).GetField("keep",Hidden).GetValue(game.weather);
            if(keep==null) throw new InvalidOperationException("GroundKeep unavailable on "+SystemInfo.graphicsDeviceType);
            var images=(RTHandle[])typeof(GroundKeep).GetField("images",Hidden).GetValue(keep);
            RenderTexture Current(int target)
            {
                int drawn=(int)typeof(GroundKeep).GetField("drawn",Hidden).GetValue(keep);
                if(drawn!=Time.frameCount) throw new InvalidOperationException($"Ground skipped at {Time.frameCount}, last {drawn}, outside {game.Outside}, corners {game.Settings.corners}");
                int frame=(int)typeof(GroundKeep).GetField("frame",Hidden).GetValue(keep);
                return images[images.Length/2*((frame-1)&1)+target].rt;
            }
            yield return end;
            var far=Current(4);
            var read=AsyncGPUReadback.Request(far,0,TextureFormat.RFloat);
            read.WaitForCompletion();
            int plain=0,marked=0;
            foreach(float value in read.GetData<float>())
                if(value>0) plain++; else if(value<0) marked++;
            Debug.Log($"PERF ground {name} {SystemInfo.graphicsDeviceType} {far.width}x{far.height} plain {plain} marked {marked}");
            if(plain+marked==0) throw new InvalidOperationException("No ground in "+name);
            var previous=RenderTexture.active;
            RenderTexture.active=Current(0);
            GL.Clear(false,true,Color.magenta);
            RenderTexture.active=previous;
            for(int i=1;i<=4;i++)
            {
                yield return null;
                move?.Invoke(i);
                yield return end;
                var copy=AsyncGPUReadback.Request(Current(0),0,TextureFormat.RGBA32);
                copy.WaitForCompletion();
                int reused=0;
                foreach(var c in copy.GetData<Color32>())
                    if(c.r==255 && c.g==0 && c.b==255) reused++;
                Debug.Log($"PERF ground {name} frame {i} reused {reused}");
                if((i==1 && plain>1000 && reused==0) || (move==null && !game.enabled && i==4 && reused>0))
                    throw new InvalidOperationException("Ground refresh failed in "+name);
            }
            yield return null;
        }

        IEnumerator CheckGround()
        {
            game.enabled=false;
            foreach(var (world,revision) in new[]{(0,1),(0,2),(1,2),(2,2)})
            {
                OceanWorld.World=world;
                game.SelectTerrain(revision);
                var site=SurveyLanding(world);
                string name=OceanWorld.Name(world)+" "+revision;
                Leg("ground "+name);
                game.Local.Park(site);
                game.StopTurn(Quaternion.identity);
                Stand(new Vector3(16,0,0),0);
                game.eyes.transform.SetPositionAndRotation(new Vector3(16,0,0),Quaternion.Euler(65,0,0));
                void Move(float metres)
                {
                    game.Local.ManualEntry(site.Latitude+metres/OceanWorld.Radius,site.Longitude,site.Deck+20,Vector3.right*30);
                    game.weather.Simulate(game,1f/60);
                }
                yield return For(2,_=>Move(0));
                yield return CheckRefresh(name+" still");
                yield return CheckRefresh(name+" moving",i=>Move(.5f*i));
            }
        }

        // Low, medium and high over open country, with nothing but the ground in view.
        IEnumerator Flight()
        {
            game.enabled=false;
            game.StopTurn(Quaternion.identity);
            game.eyes.transform.SetPositionAndRotation(new Vector3(60,0,60),Quaternion.LookRotation(new Vector3(1,-.35f,1)));
            game.eyes.fieldOfView=60;
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            foreach(var (name,above,speed) in new[]{("low",20f,140f),("medium",260,600),("high",2300,2200)})
            {
                double metres=0;
                float height=above;
                void Fly(float t)
                {
                    float dt=Mathf.Min(Time.unscaledDeltaTime,.05f);
                    metres+=speed*dt*.7071;
                    height=Mathf.Lerp(height,Mathf.Max(0,OceanWorld.Height(east+metres+200,north+metres+200))+above,dt*3);
                    game.Local.ManualEntry((east+metres)/OceanWorld.Radius,(north+metres)/OceanWorld.Radius,height,new Vector3(speed,0,speed)*.7071f);
                    game.weather.Simulate(game,dt);
                }
                Leg("flight");
                yield return For(2,Fly);
                Leg("flight "+name);
                yield return For(5,Fly);
            }
            game.enabled=true;
        }

        // Drive the trike over open ground beside the ship, weaving.
        IEnumerator Ride()
        {
            if(game.Trike is not {Available:true} trike) throw new InvalidOperationException("No trike aboard");
            float best=0,course=0;
            var from=Vector3.zero;
            foreach(float side in new[]{17f,-17})
            for(int turn=0;turn<360;turn+=10)
            {
                var start=Ground(new Vector3(side,0,-6));
                var ahead=Quaternion.Euler(0,turn,0)*Vector3.forward;
                float run=1, last=start.y;
                for(;run<120;run++)
                {
                    var p=Ground(start+ahead*run);
                    if(p.y+game.Local.Position.y<1 || Mathf.Abs(p.y-last)>.4f || Mathf.Abs(p.x)<9 && Mathf.Abs(p.z)<28 ||
                        Physics.CheckSphere(p+Vector3.up*1.6f,.9f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) break;
                    last=p.y;
                }
                if(run>best) (best,course,from)=(run,turn,start);
            }
            var root=trike.Root;
            root.SetPositionAndRotation(from+Vector3.up*.02f,Quaternion.Euler(0,course,0));
            trike.Model.Springs.Forget();
            Stand(from-root.right*1.2f+Vector3.up*.05f,course+90);
            game.eyes.transform.rotation=Quaternion.LookRotation(root.position+Vector3.up*.6f-game.eyes.transform.position);
            Physics.SyncTransforms();
            game.Mount(game.Trike);
            if(!trike.Riding) throw new InvalidOperationException("Could not mount the trike");
            yield return For(.5f);
            if(!trike.Powered) typeof(CargoTrike).GetMethod("TogglePower",Hidden).Invoke(trike,null);
            Leg("trike");
            yield return For(20,t=>Press(t%5<4 ? new[]{Key.W} : new[]{Key.W,(int)(t/5)%2==0?Key.A:Key.D}));
            Debug.Log(FormattableString.Invariant($"PERF drove {(root.position-from).magnitude:F0} m of a {best:F0} m lane"));
            Press(Key.Space);
            yield return For(2);
            Press();
        }

        // Read the scene target after window and pipeline scale limits have applied.
        sealed class TargetSize : ScriptableRenderPass
        {
            internal Vector2Int size;
            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var target=frame.Get<UniversalCameraData>().cameraTargetDescriptor;
                size=new(target.width,target.height);
            }
        }

        IEnumerator Present()
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("present needs Swift");
            var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var target=new TargetSize();
            void MeasureTarget(ScriptableRenderContext context,Camera camera)
            {
                if(camera==game.eyes) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(target);
            }
            IEnumerator Compare(string view,int height)
            {
                // Match the scene pixel count even on a shorter Studio display.
                int pixels=3424*height;
                game.Settings.size=Mathf.Sqrt(pixels/(float)(Screen.width*Screen.height));
                RenderScale.Choose(asset,game.Settings);
                int beats=PictureOptions.Beats(60,Screen.currentResolution.refreshRateRatio.value);
                if(beats==0) throw new InvalidOperationException("Display cannot sync to 60");
                int leg=0;
                foreach(var mode in new[]{"free","sync","cap","cap","sync","free"})
                {
                    Leg("settle");
                    cap=mode=="cap"?60:-1;
                    QualitySettings.vSyncCount=mode=="sync"?beats:0;
                    yield return For(3);
                    target.size=default;
                    RenderPipelineManager.beginCameraRendering+=MeasureTarget;
                    yield return null;
                    RenderPipelineManager.beginCameraRendering-=MeasureTarget;
                    var size=target.size;
                    Debug.Log($"PERF {view} {mode} target {size.x}x{size.y} display {Screen.currentResolution.refreshRateRatio.value} "+
                        $"sync {QualitySettings.vSyncCount} cap {Application.targetFrameRate} eye {game.eyes.transform.position}");
                    if(Math.Abs(size.x*size.y-pixels)>pixels*.005 || QualitySettings.vSyncCount!=(mode=="sync"?beats:0) || Application.targetFrameRate!=cap)
                        throw new InvalidOperationException("Wrong pixel count or pacing");
                    Leg($"{view} {mode} {++leg}");
                    yield return For(mode=="free"?8:float.Parse(Setting("SECONDS","60"),CultureInfo.InvariantCulture));
                }
            }
            Stand(Ground(new Vector3(-5.944f,0,26.477f))+Vector3.up*.05f,-36);
            Face(-36,22);
            yield return Tap(Key.Digit2);
            yield return Compare("soil",1990);
            Leg("rise");
            Sit(Expedition.Station.Helm);
            if(!game.EngineOn) game.HelmAction("Engine");
            yield return For(DriveResponse.StartSeconds+.5f);
            const double height=96250;
            game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,height,
                Vector3.forward*(float)Math.Sqrt(BinarySystem.Mu(OceanWorld.World)/(OceanWorld.Radius+height)));
            typeof(Expedition).GetProperty("Path").SetValue(game,game.Local.Exit());
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,true);
            game.StopTurn(new Quaternion(.194075f,.319567f,-.064165f,.925254f));
            Sit(Expedition.Station.Walking);
            game.CrewHatch(true);
            Stand(new Vector3(1.051f,.05f,0),90);
            Face(90,60);
            yield return Compare("hatch",2060);
        }

        // Same sky and open leaves for both passes. Level zero is the original model.
        IEnumerator Satellites()
        {
            game.enabled=false;
            var eye=game.eyes;
            eye.transform.SetPositionAndRotation(Vector3.up*100,Quaternion.Euler(-60,0,0));
            eye.fieldOfView=60;
            eye.farClipPlane=Mathf.Max(eye.farClipPlane,6000);
            var groups=new LODGroup[5];
            for(int i=0;i<groups.Length;i++)
            {
                var satellite=new SatelliteModel(null){Left=1,Right=1,Aerial=1,Tilt=12};
                groups[i]=satellite.Case.GetComponent<LODGroup>();
            }
            foreach(int number in new[]{1,5})
            foreach(int distance in new[]{5,200,5000})
            foreach(bool full in new[]{true,false})
            {
                Leg("settle");
                for(int i=0;i<groups.Length;i++)
                {
                    var group=groups[i];
                    var offset=new Vector3((i-(number-1)*.5f)*1.65f,0,distance);
                    // The visor marker outlives the body in both versions.
                    group.gameObject.SetActive(i<number && Satellite.InDrawRange(offset));
                    if(!group.gameObject.activeSelf) continue;
                    group.transform.SetPositionAndRotation(eye.transform.TransformPoint(offset),eye.transform.rotation);
                    group.ForceLOD(full?0:-1);
                }
                yield return For(2);
                string name=$"sat {number}x {distance}m {(full?"full":"auto")}";
                long triangles=0;
                int batches=0;
                for(int i=0;i<number;i++)
                {
                    var group=groups[i];
                    if(!group.gameObject.activeSelf) continue;
                    // isVisible can include all levels. Estimate the eye's level from the
                    // projected span of this unscaled, centred group in the fixed pose.
                    float range=Vector3.Distance(group.transform.position,eye.transform.position);
                    float span=group.size*QualitySettings.lodBias/(2*range*Mathf.Tan(eye.fieldOfView*Mathf.Deg2Rad*.5f));
                    var levels=group.GetLODs();
                    int level=full?0:Array.FindIndex(levels,l=>span>=l.screenRelativeTransitionHeight);
                    if(level<0) continue;
                    foreach(var renderer in levels[level].renderers)
                    {
                        if(!renderer.gameObject.activeInHierarchy || !renderer.enabled) continue;
                        var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                        for(int j=0;j<mesh.subMeshCount;j++) triangles+=mesh.GetIndexCount(j)/3;
                        batches+=mesh.subMeshCount;
                    }
                }
                Debug.Log($"PERF {name} expected triangles {triangles} submeshes {batches} bias {QualitySettings.lodBias}");
                Leg(name);
                yield return For(5);
            }
            Leg("drain");
            yield return For(.5f);
            foreach(var group in groups) Destroy(group.gameObject);
            game.enabled=true;
        }

        // Solo Swift or Kestrel, looking down a row of different hulls. Keep the eye and
        // active ship fixed so each step includes the cost of rebuilding the row.
        IEnumerator Parked()
        {
            var other=game.Hull==ShipType.Kestrel ? ShipType.Swift : ShipType.Kestrel;
            var types=new[]{other,ShipType.Dray,ShipType.Turnstone,ShipType.Heron};
            var fleet=new List<ShipRecord>();
            var berth=game.Berth;
            for(int i=0;i<types.Length;i++)
            {
                var type=types[i];
                float x=(i%2==0?1:-1)*18*(1+i/2);
                var deck=Ground(new Vector3(x,0,0))-Vector3.up*type.Gear.Feet[0].y;
                var place=Place.Of(berth).Tread(berth.Rotation*deck);
                fleet.Add(new ShipRecord { Ship=type.Id,Port=new Mooring {
                    World=place.World,East=place.East,North=place.North,Deck=(float)place.Level,Pose=berth.Rotation } });
            }
            Leg("park approach");
            Stand(Ground(new Vector3(0,0,-55))+Vector3.up*.05f,0);
            Face(0,-2);
            yield return For(5);
            for(int n=1;n<=5;n++)
            {
                var records=fleet.GetRange(0,n-1).ToArray();
                Leg($"place {n}");
                var watch=Stopwatch.StartNew();
                game.Crew.SetParked(records);
                // Expedition.LateUpdate presents the new list later this frame.
                double set=watch.Elapsed.TotalMilliseconds;
                yield return null;
                double first=watch.Elapsed.TotalMilliseconds;
                // A failed constructor can reload a whole hull every LateUpdate.
                if(n>1 && !GameObject.Find("Remote "+types[n-2].Name))
                {
                    game.Crew.SetParked(null);
                    throw new InvalidOperationException($"Missing parked {types[n-2].Name} after placement");
                }
                yield return For(2);
                Debug.Log($"PERF parked {n} set={set:F2} firstFrame={first:F2} ms");
                Leg($"park settle {n}");
                yield return For(5);
                Leg($"parked {n}");
                yield return For(10);
                Leg($"park check {n}");
                Debug.Log($"PERF parked {n} UnityMiB={Profiler.GetTotalAllocatedMemoryLong()/1048576f:F1} managedMiB={GC.GetTotalMemory(false)/1048576f:F1}");
                for(int i=0;i<n;i++)
                {
                    var root=i==0?game.Model.gameObject:GameObject.Find("Remote "+types[i-1].Name);
                    if(!root) throw new InvalidOperationException($"Missing ship {i}");
                    var p=game.eyes.WorldToViewportPoint(root.transform.position+Vector3.up);
                    int visible=0;
                    foreach(var renderer in root.GetComponentsInChildren<Renderer>())
                        if(renderer.isVisible) visible++;
                    Debug.Log($"PERF parked {n} {root.name} viewport {p:F3} visible={visible}");
                }
                yield return For(1);
            }
            game.Crew.SetParked(null);
        }

        // The places from which a big hull costs most, each with a picture that
        // proves what was timed. The same route runs for every class of ship.
        IEnumerator Ships()
        {
            // A display lower than the owner's window shows fewer lines. Draw as many
            // pixels as he does all the same.
            var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var asked=Setting("SIZE","2974x1466").Split('x');
            float whole=Mathf.Sqrt(float.Parse(asked[0],CultureInfo.InvariantCulture)*float.Parse(asked[1],CultureInfo.InvariantCulture)/(Screen.width*(float)Screen.height));
            var ship=Fleet.Active;
            var deck=ship.Deck;
            float side=ship.Size.x*.5f;
            IEnumerator Stay(string name,float seconds,Action<float> each=null)
            {
                RenderScale.Apply(asset,whole);
                Leg("settle");
                yield return For(2.5f,each);
                Leg(name);
                yield return For(seconds,each);
                Leg("settle");
                ScreenCapture.CaptureScreenshot(Path.Combine(Folder,name.Replace(' ','-')+".png"));
                yield return For(.6f);
            }
            IEnumerator On(string name,Vector3 feet,float yaw,float pitch,float turn=0)
            {
                Stand(feet,yaw);
                yield return Stay(name,5,t=>Face(yaw+turn*t/5,pitch));
            }
            Sit(Expedition.Station.Helm);
            yield return Stay("ship seat",6);
            Sit(Expedition.Station.Walking);
            yield return On("ship behind the seat",deck.HelmExit,0,6);
            bool hold=ship.Air.Volumes.Hold>0;
            float middle=ship.Plan!=null?1:-13;
            if(hold) yield return On("ship hold",new Vector3(0,.06f,middle),180,6);
            if(hold) yield return On("ship hold turning",new Vector3(0,.06f,middle),180,6,360);
            yield return On("ship entry",deck.Spawn,ship.Plan!=null?270:90,4);
            Vector3 Out(float x,float z) => Ground(new Vector3(x,0,z))+Vector3.up*.05f;
            yield return On("ship 10 m",Out(-side-10,3),90,-4);
            yield return On("ship 10 m bow",Out(-6,ship.Size.z*.5f+10),165,-4);
            yield return On("ship 40 m",Out(-side-40,6),92,-1);
            yield return On("ship 130 m",Out(-side-130,6),92,0);
            var display=new CrewDisplay(game);
            foreach(var type in new[]{ship,ShipType.Kestrel})
            {
                if(type==ShipType.Kestrel && ship==type) continue;
                var peers=new List<CrewShip>();
                var berths=new List<Vector3>();
                var frame=game.CaptureShip();
                float pace=type.Size.x*.5f+side+8;
                for(int i=0;i<4;i++)
                {
                    peers.Add(new CrewShip(game,display.Vessel(type)));
                    var at=Out(pace+i*(type.Size.x+8),i*3);
                    berths.Add(new(at.x,at.y-type.Legs[0].Sole.y,at.z));
                }
                void Moor(float t)
                {
                    for(int i=0;i<peers.Count;i++)
                    {
                        peers[i].Show(berths[i],Quaternion.identity,true,0,0,Time.unscaledDeltaTime,true);
                        peers[i].Aft(7+i,frame,game.Manifest,Time.unscaledDeltaTime,null);
                    }
                }
                var eye=Out(pace-3,ship.Size.z*.5f+12);
                Stand(eye,145);
                yield return Stay($"ship with four of {type}",6,t=>{ Moor(t); Face(145,0); });
                foreach(var peer in peers) peer.Dispose();
            }
            display.Dispose();
        }

        IEnumerator Tap(Key key)
        {
            Press(key);
            yield return null;
            Press();
            yield return null;
        }

        // Land on level sand among the high dunes of Ochre.
        void Desert()
        {
            OceanWorld.World=1;
            for(int i=0;i<60000;i++)
            {
                uint h=OceanWorld.SiteSeed(1,i,91);
                int x=(-28600/4+((int)(h & 1023)-512)*2)*4, z=(-646000/4+((int)(h>>16 & 1023)-512)*2)*4;
                if(OceanWorld.SandAt(1,x,z).loose<.999f) continue;
                float y=OceanWorld.Height(x,z);
                if(y<6 || !LandingSite.Survey(1,x,z,y,out var site,out _)) continue;
                game.Local.Park(site);
                game.StopTurn(site.Pose);
                return;
            }
            throw new InvalidOperationException("No landing in the dunes.");
        }

        // The nearest landing beside a gentle beach, and the way to its water.
        static bool Beach(int world,out LandingSite site,out Vector3 way,out float edge)
        {
            var home=LandingSite.Find(1);
            site=home;
            way=default;
            edge=0;
            // On Vesper's highlands the first safe shore deep enough to swim
            // lies 9.33 km from the survey landing.
            for(float far=0;far<12000;far+=24)
            for(int i=0,n=Mathf.Max(1,Mathf.CeilToInt(far*2*Mathf.PI/40));i<n;i++)
            {
                double a=2*Math.PI*i/n;
                int x=(int)Math.Round((home.East+far*Math.Cos(a))/4)*4, z=(int)Math.Round((home.North+far*Math.Sin(a))/4)*4;
                float y=OceanWorld.Height(x,z);
                if(y is <1 or >7 || !LandingSite.Survey(world,x,z,y,out var spot,out _)) continue;
                for(int k=0;k<16;k++)
                {
                    var to=Quaternion.Euler(0,22.5f*k,0)*Vector3.forward;
                    float Bed(float r) => OceanWorld.Height(spot.East+to.x*r,spot.North+to.z*r)+OpenOcean.Draft;
                    float r=26;
                    while(r<60 && Bed(r)>0) r+=.5f;
                    if(r is <28 or >=60 || Bed(r-6) is <.1f or >1.6f || Bed(r+8)>-.6f || Bed(r+20)>-1.9f || Bed(r+20)<-9) continue;
                    (site,way,edge)=(spot,to,r);
                    return true;
                }
            }
            return false;
        }

        // Down the beach and under, by day and by lamplight, on foot and on wheels.
        IEnumerator Wade(int world,WeatherPreset sky,double noon,LandingSite site,Vector3 way,float edge)
        {
            bool night=sky==WeatherPreset.Clear;
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            Sit(Expedition.Station.Walking);
            game.weather.DebugPanel.Set(game,sky);
            yield return For(1);
            way=Vector3.ProjectOnPlane(Quaternion.Inverse(game.Rotation)*way,Vector3.up).normalized;
            float yaw=Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg;
            Leg($"wade {OceanWorld.Name(world)} {sky}");
            for(int dark=0;dark<(night?2:1);dark++)
            {
                BinarySystem.Reset(noon+dark*SolarSystem.Period*.5);
                Stand(Ground(way*(edge-5))+Vector3.up*.05f,yaw);
                yield return For(10,t=>{ Press(Key.W); Face(yaw,20*Mathf.Sin(t)); });
                Stand(Ground(way*(edge+20))+Vector3.up*.05f,yaw);
                float deepest=0;
                yield return For(5,t=>{ Press(Key.W); Face(yaw+40*t,30*Mathf.Sin(t)); deepest=Mathf.Max(deepest,game.Feet.Water); });
                yield return For(5,_=>Press(Key.Space));
                Press();
                yield return Tap(Key.V);
                yield return For(.8f);
                yield return Tap(Key.V);
                Debug.Log(FormattableString.Invariant($"PERF waded {deepest:F1} m deep, swimming {game.Feet.Swimming}, eye {game.Waters.Eye:F2}"));
                foreach(var ride in game.Vehicles)
                {
                    ride.RestoreFlood(false);
                    ride.Root.SetPositionAndRotation(Ground(way*(edge-4))+Vector3.up*.02f,Quaternion.Euler(0,yaw,0));
                    ride.Frame.Springs.Forget();
                    Stand(ride.Root.position-ride.Root.right*1.4f+Vector3.up*.05f,yaw+90);
                    game.eyes.transform.rotation=Quaternion.LookRotation(ride.Root.position+Vector3.up*.6f-game.eyes.transform.position);
                    Physics.SyncTransforms();
                    game.Mount(ride);
                    if(!ride.Riding) { Debug.Log("PERF could not mount the "+ride.Spec.Name); continue; }
                    yield return For(.3f);
                    if(!ride.Powered) ride.TogglePower();
                    if(!ride.Headlamp) yield return Tap(Key.L);
                    yield return For(9,_=>Press(Key.W));
                    Debug.Log(FormattableString.Invariant($"PERF drove the {ride.Spec.Name} {ride.Depth:F1} m deep, {ride.Flooded}, lamp {ride.Lit}"));
                    Press(Key.Space);
                    yield return For(1);
                    Press();
                    ride.ReleaseRider();
                    ride.Return();
                    Sit(Expedition.Station.Walking);
                }
            }
            BinarySystem.Reset(noon);
        }

        // A blizzard against clear air at the same spot, in turns, then the same
        // blizzard without its flakes and without what it leaves on things.
        IEnumerator Snow()
        {
            OceanWorld.World=3;
            LandingSite site=default;
            for(uint seed=1;seed<400;seed++)
            {
                site=LandingSite.Find(seed);
                if(site.Deck is >4 and <60 && SnowReading.Temperature(3,site.East,site.North,site.Deck,0) is >-14 and <-4) break;
            }
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            Stand(Ground(new Vector3(16,0,8))+Vector3.up*.05f,-70);
            yield return For(8);
            game.enabled=false;
            var air=game.weather.Airflow;
            void Front(WeatherPreset kind) => game.weather.DebugPanel.Follow(new CrewWeather { World=3, Preset=kind, Start=air.Seconds-900,
                East=game.Latitude*OceanWorld.Radius, North=game.SurfaceAngle*OceanWorld.Radius, Direction=Vector2.up });
            air.Seek(Mathf.Max(air.Seconds,1000),game.Local.Position.y,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            asset.renderScale=float.Parse(Setting("SCALE","1"),CultureInfo.InvariantCulture);
            bool bare=false;
            void Melt(ScriptableRenderContext context,Camera camera)
            {
                if(!bare) return;
                Shader.SetGlobalVector("_Snow",Vector4.zero);
                Shader.SetGlobalVector("_SnowCoat",Vector4.zero);
            }
            RenderPipelineManager.beginCameraRendering+=Melt;
            var most=(int[])Snowfall.Count.Clone();
            var trials=new(string name,Action<bool> set)[]
            {
                ("A blizzard, against clear air",on=>Front(on ? WeatherPreset.Squall : WeatherPreset.Clear)),
                ("Flakes",on=>{ for(int i=0;i<most.Length;i++) Snowfall.Count[i]=on ? most[i] : 0; }),
                ("Snow on the ground, ship and plants",on=>bare=!on)
            };
            Front(WeatherPreset.Squall);
            var ground=Ground(new Vector3(16,0,8))+Vector3.up*1.7f;
            foreach(var (place,eye,target) in new[]{("snow outside",ground,new Vector3(0,1.4f,0)),("snow away",ground,ground+new Vector3(30,-1,24)),
                ("snow helm",new Vector3(0,1.55f,9.2f),new Vector3(0,.9f,24))})
            {
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                void Frame(float t) => game.weather.Simulate(game,Time.unscaledDeltaTime);
                Leg(place);
                yield return For(3,Frame);
                foreach(var (name,set) in trials)
                    for(int pass=0;pass<24;pass++)
                    {
                        Leg(place+" | all");
                        yield return For(.3f,Frame);
                        set(false);
                        Leg(place+" | settle");
                        yield return For(.15f,Frame);
                        Leg(place+" | "+name);
                        yield return For(.3f,Frame);
                        set(true);
                        Leg(place+" | settle");
                        yield return For(.3f,Frame);
                    }
                Debug.Log(FormattableString.Invariant($"PERF {place} fall {game.weather.Snow.Air.Fall:F2} lying {game.weather.Snow.Lying:F2} hull {game.weather.Snow.Hull:F2}"));
            }
            RenderPipelineManager.beginCameraRendering-=Melt;
            game.enabled=true;
        }

        void BeginWarp()
        {
            // A world can be eclipsed, or the lane blocked from this side of orbit.
            var route=game.Route;
            for(int target=0;target<OceanWorld.WorldCount;target++)
            {
                if(target==OceanWorld.World || !route.Select(target)) continue;
                for(int i=0;i<24;i++)
                {
                    var path=new Orbit(i*Math.PI/12);
                    route.Observe(path,game.Attitude);
                    if(!route.Clear) continue;
                    typeof(Expedition).GetProperty("Path").SetValue(game,path);
                    game.StopTurn(Quaternion.LookRotation(route.Target));
                    route.Observe(path,game.Attitude);
                    if(!route.Begin(path,game.Rotation))
                        throw new InvalidOperationException("Warp refused to "+route.Destination);
                    return;
                }
            }
            throw new InvalidOperationException("No open warp lane from "+game.Route.Origin);
        }

        // From orbit into a warp with the planet behind, then down through the
        // heights where the far clouds change over to the near ones. With shots
        // the same way again, slowly, for a picture of single live frames.
        IEnumerator Space()
        {
            var home=typeof(Expedition).GetProperty("InOrbit");
            Sit(Expedition.Station.Helm);
            if(!game.EngineOn) game.HelmAction("Engine");
            yield return For(DriveResponse.StartSeconds+.5f);
            void Rise(double height)
            {
                game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,height,
                    Vector3.forward*(float)Math.Sqrt(BinarySystem.Mu(OceanWorld.World)/(OceanWorld.Radius+height)));
                typeof(Expedition).GetProperty("Path").SetValue(game,game.Local.Exit());
                home.SetValue(game,true);
            }
            bool shots=Setting("SHOTS","0")=="1";
            string folder=Environment.GetEnvironmentVariable("HELIOPAUSE_PERF");
            IEnumerator Series(string name,int count,float apart)
            {
                for(int i=0;shots && i<count;i++)
                {
                    ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder,$"{name}-{i:00}.png"));
                    yield return null;
                    yield return null;
                    if(apart>0) yield return For(apart);
                }
            }
            Leg("orbit");
            Rise(181000);
            game.StopTurn(Quaternion.Euler(35,0,0));
            yield return For(6);
            yield return Series("orbit",3,0);
            Leg("orbit turn");
            var turn=game.Rotation;
            yield return For(4,t=>game.StopTurn(turn*Quaternion.Euler(0,60*t,0)));
            yield return Series("turn",1,0);
            Leg("warp");
            yield return Tap(Key.V);
            BeginWarp();
            Leg("warp away");
            yield return Series("warp",14,.15f);
            yield return For(8);
            if(game.Route.Active) game.HelmAction("Jump");
            yield return Tap(Key.V);
            home.SetValue(game,false);
            Leg("descent");
            var place=(game.Latitude,game.SurfaceAngle);
            int last=-1;
            for(float t=0;t<24;t+=Time.deltaTime)
            {
                float height=Mathf.Lerp(150000,16000,t/24);
                game.Local.ManualEntry(place.Item1,place.Item2+t*300/OceanWorld.Radius,height,new Vector3(0,-5600,300));
                game.StopTurn(Quaternion.Euler(40,0,0));
                if(shots && (int)(t/2)!=last) { last=(int)(t/2); yield return Series("descent-"+(int)(height*.001f),1,0); }
                else yield return null;
            }
            home.SetValue(game,false);
        }

        // Every world, weather, view and altitude that draws something new.
        IEnumerator Survey()
        {
            IEnumerator Look(float seconds)
            {
                yield return For(seconds,t=>Face(t/seconds*360,20*Mathf.Sin(t*4)));
                yield return Tap(Key.V);
                yield return For(.8f);
                yield return Tap(Key.V);
            }
            var home=typeof(Expedition).GetProperty("InOrbit");
            double noon=BinarySystem.Time;
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                Leg("survey "+OceanWorld.Name(world));
                BinarySystem.Reset(noon);
                OceanWorld.World=world;
                var clearing=SurveyLanding(world);
                game.Local.Park(clearing);
                game.StopTurn(clearing.Pose);
                Sit(Expedition.Station.Helm);
                yield return For(.5f);
                Sit(Expedition.Station.Walking);
                foreach(WeatherPreset sky in Enum.GetValues(typeof(WeatherPreset)))
                {
                    if(!game.weather.DebugPanel.Supports(sky)) continue;
                    game.weather.DebugPanel.Set(game,sky);
                    Stand(new Vector3(0,.05f,3),0);
                    yield return Look(1.5f);
                    Stand(Ground(new Vector3(14,0,-4))+Vector3.up*.05f,0);
                    Press(Key.W);
                    yield return Look(2.5f);
                    Press();
                }
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                // The other picture settings draw with shaders of their own.
                // Seen here, they do not stall the first time a player picks one.
                foreach(var change in new Action<FlightSettings>[]{s=>s.Choose("Low"),s=>s.Choose("Medium"),s=>s.Choose("Ultra"),
                    s=>s.corners=0,s=>s.edges=0,s=>s.edges=2,s=>{ s.size=.7f; s.grain=50; },s=>{ s.size=.7f; s.enlarge=1; },s=>s.blur=100,s=>{}})
                {
                    game.Settings=new FlightSettings();
                    change(game.Settings);
                    yield return Look(1);
                }
                if(world==1)
                {
                    Desert();
                    yield return For(1);
                    foreach(var sky in new[]{WeatherPreset.Gusts,WeatherPreset.Clear})
                    {
                        if(!game.weather.DebugPanel.Set(game,sky)) continue;
                        Stand(Ground(new Vector3(18,0,-4))+Vector3.up*.05f,0);
                        Press(Key.W);
                        yield return Look(3);
                        Press();
                    }
                    game.Local.Park(clearing);
                    game.StopTurn(clearing.Pose);
                    yield return For(.5f);
                }
                if(OceanWorld.HasSea(world))
                {
                    if(!Beach(world,out var site,out var way,out float edge)) throw new InvalidOperationException("No beach on "+OceanWorld.Name(world));
                    foreach(var sky in new[]{WeatherPreset.Clear,WeatherPreset.Rain}) yield return Wade(world,sky,noon,site,way,edge);
                }
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                game.Local.Park(clearing);
                game.StopTurn(clearing.Pose);
                yield return For(.5f);
                yield return Behind();
                for(int slot=0;slot<3;slot++)
                {
                    typeof(Inventory).GetMethod("Use",Hidden).Invoke(game.Pack,new object[]{game,slot});
                    yield return For(.8f);
                    typeof(Inventory).GetMethod("Use",Hidden).Invoke(game.Pack,new object[]{game,slot});
                }
                // Once around the clock, for dusk, darkness and lamps.
                for(int hour=1;hour<8;hour++)
                {
                    BinarySystem.Reset(noon+SolarSystem.Period*hour/8);
                    yield return Look(.8f);
                }
                BinarySystem.Reset(noon);
                Stand(new Vector3(0,.05f,3),0);
                foreach(var room in new[]{new Vector3(0,.05f,8.2f),new(-2.2f,.05f,-4.1f),new(0,.06f,-7.4f),new(.7f,.05f,-13.2f)})
                {
                    if(room.z<-12 && Fleet.Active.Air.Volumes.Hold<=0) continue;
                    Stand(room,90);
                    yield return Look(1.2f);
                }
                Sit(Expedition.Station.Helm);
                if(!game.EngineOn) game.HelmAction("Engine");
                yield return For(DriveResponse.StartSeconds+.5f);
                yield return For(3,_=>Press(Key.Space));
                Press();
                foreach(float height in new[]{60f,300,900,2200,3600,5200,8000,13000,21000,40000,70000})
                {
                    game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,height,new Vector3(0,20,60+height*.03f));
                    yield return For(.5f,_=>Press(Key.W));
                    yield return Tap(Key.V);
                    yield return For(.7f,_=>Press(Key.W));
                    yield return Tap(Key.V);
                }
                yield return Tap(Key.M);
                yield return For(1);
                yield return Tap(Key.M);
                // The enlarging filter that RenderScale brings in under load.
                var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                RenderScale.Apply(asset,.88f);
                yield return For(1);
                RenderScale.Apply(asset,1);
                foreach(float height in new[]{112000f,400000})
                {
                    game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,height,
                        Vector3.forward*(float)Math.Sqrt(BinarySystem.Mu(world)/(OceanWorld.Radius+height)));
                    typeof(Expedition).GetProperty("Path").SetValue(game,game.Local.Exit());
                    home.SetValue(game,true);
                    game.StopTurn(Quaternion.Euler(35,0,0));
                    yield return For(1);
                    yield return Tap(Key.V);
                    yield return For(1);
                    yield return Tap(Key.V);
                    yield return Tap(Key.M);
                    yield return For(1);
                    yield return Tap(Key.M);
                }
                // One transfer per hull covers the field shared by all worlds.
                if(world==0)
                {
                    BeginWarp();
                    yield return For(2);
                    var field=FindAnyObjectByType<WarpField>();
                    if(!game.Route.Active || !field || field.Intensity<=0)
                        throw new InvalidOperationException("No warp field to "+game.Route.Destination);
                    Debug.Log($"PERF warp {game.Route.Active} {game.Route.Origin} to {game.Route.Destination} intensity {field.Intensity:F2}");
                    game.HelmAction("Jump");
                    if(game.Route.Active) throw new InvalidOperationException("Failed to drop out of warp");
                    game.Route.ClearDestination();
                    game.Route.LeaveOrbit();
                }
                home.SetValue(game,false);
            }
        }

        // The usual starter clearing requires grass. An airless moon only needs
        // level ground, searched in the same spiral as the moon camera route.
        static LandingSite SurveyLanding(int world)
        {
            if(OceanWorld.HasLife(world)) return LandingSite.Find(1);
            for(int i=0;i<60000;i++)
            {
                double range=40+i*(1+.004*i),turn=i*2.39996323;
                int x=(int)Math.Round(Math.Cos(turn)*range/4)*4,z=(int)Math.Round(Math.Sin(turn)*range/4)*4;
                if(LandingSite.Survey(world,x,z,OceanWorld.Height(x,z),out var site,out _)) return site;
            }
            throw new InvalidOperationException("No level ground on "+OceanWorld.Name(world));
        }

        // The rider, both vehicles and the hold as only V shows them. Without these
        // the first press after a new build compiled for more than a second.
        IEnumerator Behind()
        {
            Sit(Expedition.Station.Walking);
            foreach(var sky in new[]{WeatherPreset.Live,WeatherPreset.Clear,WeatherPreset.Rain})
            {
                if(!game.weather.DebugPanel.Supports(sky)) continue;
                game.weather.DebugPanel.Set(game,sky);
                float side=game.Hull.Size.x*.5f+8;
                foreach(var ride in game.Vehicles)
                {
                    if(!ride.Available) continue;
                    ride.Root.SetPositionAndRotation(Ground(new Vector3(side,0,-6))+Vector3.up*.05f,Quaternion.Euler(0,90,0));
                    ride.Frame.Springs.Forget();
                    side+=7;
                    Stand(Ground(ride.Root.position-ride.Root.right*1.6f)+Vector3.up*.05f,180);
                    yield return For(.4f);
                    game.eyes.transform.rotation=Quaternion.LookRotation(ride.Root.position+Vector3.up*.6f-game.eyes.transform.position);
                    Physics.SyncTransforms();
                    game.Mount(ride);
                    if(!ride.Riding) { Debug.Log($"PERF could not mount {ride.Spec.Callsign} on {OceanWorld.Name(OceanWorld.World)}"); continue; }
                    yield return For(.4f);
                    for(int i=0;i<2;i++) { yield return Tap(Key.V); yield return For(.8f); }
                    ride.ReleaseRider();
                    ride.Return();
                    Sit(Expedition.Station.Walking);
                }
            }
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            if(game.Cargo.Crane is not DrayCrane crane) yield break;
            Stand(new Vector3(0,crane.Control.y-1.3f,crane.Control.z),0);
            yield return For(.4f);
            typeof(Expedition).GetMethod("TakeCrane",Hidden).Invoke(game,null);
            yield return For(.8f);
            for(int i=0;i<2;i++) { yield return Tap(Key.V); yield return For(.8f); }
            typeof(Expedition).GetMethod("LeaveCrane",Hidden).Invoke(game,null);
            yield return For(.5f);
        }

        static List<ScriptableRendererFeature> Features(UniversalRenderPipelineAsset asset)
        {
            var all=new List<ScriptableRendererFeature>();
            foreach(var data in asset.rendererDataList) all.AddRange(data.rendererFeatures);
            return all;
        }

        // The same hard arrival three times, and the pull out of the ground after
        // each: with cold shaders, in the hole that it left, and beside it with
        // a hull that is already torn.
        IEnumerator Crash()
        {
            // The climb and the survey can end anywhere, with the drive running.
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
            if(game.EngineOn) game.HelmAction("Engine");
            OceanWorld.World=0;
            var site=LandingSite.Find(1);
            game.Local.Park(site);
            Sit(Expedition.Station.Helm);
            typeof(Expedition).GetProperty("GearDown").SetValue(game,false);
            for(int k=1;k<=3;k++)
            {
                double north=site.North+(k==3 ? 45 : 0);
                void Enter(Vector3 velocity)
                {
                    game.Local.ManualEntry(site.Latitude,(north-90)/OceanWorld.Radius,site.Deck+158,velocity);
                    game.StopTurn(Quaternion.Euler(8,0,0));
                }
                Leg("approach "+k);
                yield return For(1.5f,_=>Enter(Vector3.zero));
                Enter(new Vector3(0,-76,45));
                yield return For(1.4f);
                Leg("crash "+k);
                yield return For(1.6f);
                Leg("metal "+k);
                for(float t=0;t<8 && (t<3 || !game.damage.skin.Settled);t+=Time.unscaledDeltaTime) yield return null;
                if(ImpactField.Count<k) throw new InvalidOperationException("The ship did not reach the ground");
                Debug.Log(FormattableString.Invariant($"PERF crash {k} active {game.Local.Active} speed {game.PilotSpeed:F0} hull {game.damage.Integrity:F0}% strokes {ImpactField.Count}"));
                // Out again with nothing but Space, and the earth that comes down after her.
                if(!game.EngineOn) game.HelmAction("Engine");
                yield return For(5);
                Leg("pull "+k);
                float held=0;
                for(;held<40 && game.Local.Embedded;held+=Time.unscaledDeltaTime) { Press(Key.Space); yield return null; }
                bool free=!game.Local.Embedded;
                Leg("falling "+k);
                yield return For(.5f);
                Press();
                yield return For(4);
                Debug.Log(FormattableString.Invariant($"PERF pull {k} free {free} after {held:F1} s"));
                game.HelmAction("Engine");
            }
        }

        // Set while the skid leg keeps the ruts of a sliding ship out of the ground.
        // perf.py puts Cut in place of the write in Furrow.cs, in the timing copy only.
        static bool withheld;
        static readonly StringBuilder cuts=new("round\twithheld\trow\tat\teast\tnorth\tdepth\tlength\n");
        static PerfRoute current;
        static int round;

        internal static void Cut(int world,in GroundStroke stroke)
        {
            // The row that is written next holds the length of this frame.
            cuts.AppendLine(FormattableString.Invariant($"{round}\t{(withheld?1:0)}\t{(current?current.count:0)}\t{Time.realtimeSinceStartupAsDouble:F4}\t{stroke.east:F2}\t{stroke.north:F2}\t{stroke.depth:F3}\t{stroke.length:F2}"));
            if(!withheld) ImpactField.Lay(world,stroke);
        }

        // The same slide over soft soil with the ruts and without them, in turns and
        // from the same place, after one slide of each that nobody counts.
        IEnumerator Skid()
        {
            current=this;
            OceanWorld.World=0;
            ImpactField.Reset();
            // Sample the shoes and belly along the slide once, before comparing cuts.
            bool Soft(double x,double z)
            {
                for(int along=-12;along<=36;along+=6)
                for(int side=-6;side<=6;side+=6)
                {
                    double e=x+side,n=z+along;
                    if(!OceanWorld.TryLand(e,n,out float y,out var up) || y<3 || up.y<.995f ||
                        GroundMatter.Sandy(0,e,n) || GroundMatter.Bedrock(0,e,n,y,up)>.2f) return false;
                }
                return true;
            }
            var survey=new System.Random(17);
            double east=-54772,north=-24608;
            for(int i=0;!Soft(east,north);i++)
            {
                if(i==10000) throw new InvalidOperationException($"No soft skid lane on Vesper {ReliefMap.Revision}");
                east=survey.Next(-90000,90000);
                north=survey.Next(-90000,90000);
            }
            Debug.Log($"PERF skid Vesper {ReliefMap.Revision} lane {east},{north}");
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Sit(Expedition.Station.Helm);
            bool sync=Setting("SYNC","0")=="1";
            foreach(bool plain in new[]{false,true,false,true,true,false,false,true,true,false})
            {
                withheld=plain;
                string mode=plain ? "whole" : "cut";
                if(round<2) mode="warm "+mode;
                game.damage.Service();
                ImpactField.Reset();
                if(!game.EngineOn) game.HelmAction("Engine");
                if(!OceanWorld.TryLand(east,north,out float deck,out _))
                    throw new InvalidOperationException($"Skid lane lost at {east},{north}");
                void Enter(Vector3 velocity)
                {
                    QualitySettings.vSyncCount=sync ? 1 : 0;
                    game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,deck+.5f,velocity);
                    game.StopTurn(Quaternion.identity);
                }
                Leg("hold");
                yield return For(round==0 ? 20 : 4,_=>Enter(Vector3.zero));
                GC.Collect();
                Leg(mode+" still");
                yield return For(1.5f,_=>Enter(Vector3.zero));
                Enter(new Vector3(0,-3.1f,15));
                Leg(mode+" slide");
                float still=0, took=0, top=0;
                var path=new StringBuilder();
                float mark=0;
                yield return For(5,t=>
                {
                    Press(Key.C);
                    if(t>=mark) { path.Append(FormattableString.Invariant($" {game.SurfaceAngle*OceanWorld.Radius-north:F2}@{game.PilotSpeed:F1}")); mark+=.5f; }
                    if(game.PilotSpeed>.2f) took=t; else still=t;
                    top=Mathf.Max(top,game.Local.Furrowing);
                });
                int strokes=ImpactField.Count;
                if(!(top>0) || !plain && strokes==0)
                    throw new InvalidOperationException($"Skid {round} {mode} at {east},{north} furrowing {top}, strokes {strokes}");
                Leg(mode+" after");
                yield return For(2,_=>Press(Key.C));
                Press();
                Debug.Log(FormattableString.Invariant($"PERF skid {round} {mode} ship {game.Hull} engine {game.EngineOn} gear {game.GearDown} stopped after {took:F2} s, hull {game.damage.Integrity:F0}%, legs {game.damage.LegsIntact}, furrowing {top:F2}, strokes {strokes}, metres@speed{path}"));
                if(round==2 || round==3) Shot("skid-"+mode);
                round++;
            }
            File.WriteAllText(Path.Combine(Folder,"cuts.tsv"),cuts.ToString());
        }

        // Turn one effect off at a time in a fixed view. Alternating with the
        // full image removes the drift of clocks and temperature.
        IEnumerator Costs()
        {
            // The weather asked for arrives with the next frames.
            yield return For(1);
            var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var eyes=game.eyes.GetUniversalAdditionalCameraData();
            var features=Features(asset);
            var film=new List<VolumeComponent>();
            foreach(var volume in FindObjectsByType<Volume>()) film.AddRange(volume.sharedProfile.components);
            var effects=new List<(string name,Action<bool> set)>();
            foreach(var feature in features) effects.Add((feature.name,feature.SetActive));
            // A volume above the default profile, so its asset stays as it is.
            var above=new GameObject("Trial").AddComponent<Volume>();
            above.isGlobal=true;
            above.priority=1000;
            above.gameObject.layer=FindAnyObjectByType<Volume>().gameObject.layer;
            var corners=above.profile.Add<ScreenSpaceAmbientOcclusionVolumeOverride>();
            var samples=typeof(ScreenSpaceAmbientOcclusionVolumeOverride).GetField("m_SampleCount",Hidden).GetValue(corners);
            corners.active=false;
            ((VolumeParameter)samples).overrideState=true;
            foreach(var grade in new[]{ScreenSpaceAmbientOcclusionSampleCount.Medium,ScreenSpaceAmbientOcclusionSampleCount.Low})
                effects.Add(("Occlusion from high to "+grade,on=>
                {
                    samples.GetType().GetProperty("value").SetValue(samples,grade);
                    corners.active=!on;
                }));
            foreach(var part in film)
            {
                if(part is Bloom) effects.Add((part.name,on=>part.active=on));
                if(part is ScreenSpaceReflectionVolumeSettings mirror)
                {
                    effects.Add(("Reflections from half to quarter size",on=>mirror.resolution.Override(on?
                        ScreenSpaceReflectionVolumeSettings.Resolution.Half:ScreenSpaceReflectionVolumeSettings.Resolution.Quarter)));
                    effects.Add(("Reflection steps from 64 to 32",on=>mirror.maxRaySteps.Override(on?64:32)));
                }
            }
            effects.Add(("SMAA",on=>eyes.antialiasing=on?AntialiasingMode.SubpixelMorphologicalAntiAliasing:AntialiasingMode.None));
            effects.Add(("Sun shadow map from 4096 to 2048",on=>asset.mainLightShadowmapResolution=on?4096:2048));
            effects.Add(("Sun cascades from 4 to 3",on=>asset.shadowCascadeCount=on?4:3));
            // Zero means every lamp follows the pipeline asset, three is 7x7.
            var softness=typeof(UniversalRenderPipelineAsset).GetField("m_SoftShadowQuality",Hidden);
            object soft=softness.GetValue(asset);
            effects.Add(("Shadow filter from 7x7 to 4 taps",on=>softness.SetValue(asset,on?soft:Enum.ToObject(softness.FieldType,1))));
            var shafts=typeof(Weather).GetField("shafts",Hidden).GetValue(game.weather);
            var owner=typeof(LightShafts).GetField("game",Hidden);
            effects.Add(("Light shafts",on=>owner.SetValue(shafts,on?game:null)));
            float reach=asset.shadowDistance;
            effects.Add(("Sun shadows",on=>asset.shadowDistance=on?reach:.01f));
            var all=FindObjectsByType<Light>();
            var lamps=Array.FindAll(all,lamp=>lamp.type!=LightType.Directional && lamp.shadows!=LightShadows.None && lamp.isActiveAndEnabled);
            effects.Add(($"{lamps.Length} lamp shadows",on=>{ foreach(var lamp in lamps) lamp.shadows=on?LightShadows.Soft:LightShadows.None; }));
            var points=Array.FindAll(all,lamp=>lamp.type!=LightType.Directional && lamp.isActiveAndEnabled);
            effects.Add(($"{points.Length} lamps",on=>{ foreach(var lamp in points) lamp.enabled=on; }));
            effects.Add(("Opaque copy",on=>eyes.requiresColorOption=on?CameraOverrideOption.UsePipelineSettings:CameraOverrideOption.Off));
            effects.Add(("Post processing",on=>eyes.renderPostProcessing=on));
            var streaks=game.weather.shower.GetComponent<Renderer>();
            if(streaks.gameObject.activeInHierarchy) effects.Add(("Rain streaks",on=>streaks.enabled=on));
            // An idle GPU lowers its clock and hides what an effect costs. Draw
            // enough pixels to keep it the slowest part of every frame.
            float normal=asset.renderScale, scale=float.Parse(Setting("SCALE","2"),CultureInfo.InvariantCulture);
            asset.renderScale=scale;
            effects.Add(("Three quarters of the pixels",on=>asset.renderScale=on?scale:scale*.5f));
            bool clear=false;
            void Overcast(ScriptableRenderContext context,Camera camera) { if(clear) Shader.SetGlobalVector("_CloudSpan",Vector4.zero); }
            RenderPipelineManager.beginCameraRendering+=Overcast;
            effects.Add(("Clouds",on=>clear=!on));
            game.enabled=false;
            foreach(var (place,eye,target) in new[]{("cost cabin",new Vector3(0,1.62f,-1.5f),new Vector3(0,1.3f,6)),
                ("cost engineering",new(0,1.62f,-5.9f),new(0,1.2f,-10)),("cost outside",new(15,2,-4),new(40,2,20)),
                ("cost sky",new(.91f,1.35f,8.92f),new(.91f,1.277f,9.917f))})
            {
                if(!place.Contains(Setting("PLACE",""))) continue;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                Action<float> each=null;
                if(place=="cost sky")
                {
                    // Fly the last second before the shot over and over.
                    game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                    BinarySystem.Reset(64.58161663264036);
                    game.weather.Airflow.Seek(SkyClock,SkyHeight,OceanWorld.Point(SkyEast/OceanWorld.Radius,SkyNorth/OceanWorld.Radius));
                    each=_=>{ Soar(Mathf.Repeat(Time.unscaledTime,1)-1,Vector3.zero); game.weather.Simulate(game,Time.unscaledDeltaTime); };
                }
                Leg(place);
                yield return For(1,each);
                foreach(var (name,set) in effects)
                    for(int pass=0;pass<3;pass++)
                    {
                        Leg(place+" | all");
                        yield return For(.35f,each);
                        set(false);
                        Leg(place+" | settle");
                        yield return For(.2f,each);
                        Leg(place+" | "+name);
                        yield return For(.35f,each);
                        set(true);
                        Leg(place+" | settle");
                        yield return For(.15f,each);
                    }
            }
            RenderPipelineManager.beginCameraRendering-=Overcast;
            asset.renderScale=normal;
            game.enabled=true;
        }
    }

    public sealed partial class Instruments
    {
        internal RenderTexture SurveyPane(out int fill)
        {
            fill=scanFill.Count;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            var ink=pulseMask?.Pen(Screen.width/scale,Screen.height/scale);
            if(!ink || ink.shader.name!="Heliopause/Scan windows" || ink.passCount!=2) return null;
            // The shader samples an HLSL texture, not a ShaderLab material property.
            // Read the RTHandle only after Pen has verified the camera and frame.
            var handle=typeof(PulseMask).GetField("mask",BindingFlags.Instance|BindingFlags.NonPublic);
            return (handle?.GetValue(pulseMask) as RTHandle)?.rt;
        }
    }

    // Only compiled into the performance player. These marks never enter the save or crew lists.
    sealed partial class FoamClump
    {
        internal bool Recorded(MaterialPropertyBlock block,Vector4 dye)
        {
            var renderer=Seal.Any ? weld : coat;
            if(!renderer || !renderer.isVisible || renderer.sharedMaterial!=FoamYard.Material) return false;
            renderer.GetPropertyBlock(block);
            if(Seal.Any) return block.GetFloat("_Metal")==1 && plate.GetVertexAttributeDimension(VertexAttribute.TexCoord0)==2 &&
                plate.GetVertexAttributeFormat(VertexAttribute.TexCoord0)==VertexAttributeFormat.Float32;
            return block.GetFloat("_Metal")==0 && block.GetVector("_Pigment")==dye && (block.GetFloat("_Wet")>0)==Wet;
        }
    }

    sealed partial class FoamYard
    {
        internal IEnumerator RecordColours(string folder)
        {
            if(Material.shader.name!="Heliopause/Foam" || !Material.shader.isSupported || Material.FindPass("ForwardLit")!=0)
                throw new InvalidOperationException("Missing foam lighting pass");
            var pack=game.Pack;
            int slot=Array.FindIndex(pack.Store.Slots,0,Inventory.BeltSize,s=>s.Item==Inventory.Tool.Foam);
            if(slot<0) throw new InvalidOperationException("No foam on the belt");
            if(!Ready) pack.Use(game,slot);
            for(int i=0;i<120 && !game.Tools.Spout;i++) yield return null;
            if(!Ready || !game.Tools.Spout) throw new InvalidOperationException("Foam nozzle did not appear");
            var eye=game.eyes;
            var marks=new List<FoamClump>();
            var mouse=InputSystem.AddDevice<Mouse>();
            var before=selected;
            var block=new MaterialPropertyBlock();
            FoamClump Mark(float x,float y,FoamTint tint,float age)
            {
                var at=eye.ViewportToWorldPoint(new Vector3(x,y,1.1f));
                var c=new FoamClump { At=at, Up=-eye.transform.forward, Age=age, Tint=tint, Outer=true };
                marks.Add(c);
                if(age>=FoamClump.Dry)
                    c.Seal=new FoamSeal { Any=true, Hole=HullDamage.Hole(at,-c.Up,HullDamage.Pane.None,false), Wide=.075f };
                else
                {
                    c.Add(Vector3.zero,.065f);
                    c.Rest();
                    c.Skin(true);
                }
                c.Show(true,at,Quaternion.identity,false);
                return c;
            }
            var uv=new List<Vector4>();
            bool Dyed(GameObject go,Mesh mesh,FoamTint a,FoamTint b)
            {
                if(!go || !go.activeSelf || !go.TryGetComponent<MeshRenderer>(out var renderer) ||
                    !renderer.isVisible || renderer.sharedMaterial!=Material ||
                    !mesh || mesh.vertexCount==0 || mesh.GetIndexCount(0)==0 ||
                    mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord1)!=4 ||
                    mesh.GetVertexAttributeFormat(VertexAttribute.TexCoord1)!=VertexAttributeFormat.Float32) return false;
                mesh.GetUVs(1,uv);
                // Lerp at the far end of the strand can differ by a float rounding step.
                return uv.Count==mesh.vertexCount && uv.Exists(v=>v==Dye(a)) && uv.Exists(v=>v==Dye(b));
            }
            var link=default(Strand);
            try
            {
                for(int i=0;i<4;i++) Mark(.30f+.10f*i,.74f,(FoamTint)i,90);
                Mark(.70f,.74f,FoamTint.Cream,FoamClump.Dry);
                var a=Mark(.29f,.56f,FoamTint.Blue,2);
                var b=Mark(.42f,.56f,FoamTint.Green,2);
                if(!a.Wet || !b.Wet || marks.FindAll(c=>c.Firm).Count!=4)
                    throw new InvalidOperationException("Foam samples have the wrong cure");
                link=new Strand { A=a, B=b, Wide=.013f, Rest=Vector3.Distance(a.At,b.At), Limit=.2f };
                strands.Add(link);
                Web();
                selected=FoamTint.Coral;
                mouse.MakeCurrent();
                var held=new MouseState { position=new Vector2(Screen.width*.5f,Screen.height*.5f) }.WithButton(MouseButton.Left);
                int seen=0;
                for(int i=0;i<120;i++)
                {
                    InputSystem.QueueStateEvent(mouse,held);
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    if(Force<=0 || !Dyed(stream,jet,selected,selected) || !Dyed(web,strings,a.Tint,b.Tint) ||
                        !marks.TrueForAll(c=>c.Recorded(block,Dye(c.Tint)))) continue;
                    if(++seen<3) continue;
                    var shot=ScreenCapture.CaptureScreenshotAsTexture();
                    try { File.WriteAllBytes(Path.Combine(folder,"foam.png"),shot.EncodeToPNG()); }
                    finally { UnityEngine.Object.Destroy(shot); }
                    Debug.Log($"PERF foam material {Material.shader.name} ForwardLit");
                    Debug.Log($"PERF foam jet {jet.vertexCount} strand {strings.vertexCount} float4 UV1 set 4 weld 1");
                    yield break;
                }
                throw new InvalidOperationException("Foam jet, wet strand, set colours and weld did not render together");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                selected=before;
                strands.Remove(link);
                Web();
                foreach(var c in marks) c.Dispose();
            }
        }
    }
}
