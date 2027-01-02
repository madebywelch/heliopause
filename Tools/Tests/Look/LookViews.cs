using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // Marks a view that a *Views.cs file adds. It takes a place on open ground and
    // the direction of the light, and runs after the others when it is asked for.
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class LookViewAttribute : Attribute
    {
        public readonly string Name;
        public LookViewAttribute(string name) => Name=name;
    }

    // Fixed close-ups of the suit, boot tracks, hull, plants and animals in
    // clear daylight. Copied only into an isolated editor project by render.sh.
    [InitializeOnLoad, Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class LookViews
    {
        const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.FlattenHierarchy;
        static string Folder=>Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK");
        static string Requested=>Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK_VIEWS")??"";
        // Opt into a matched capture of the original ground without a saved flight.
        static string Wished=>Requested.StartsWith("legacy:",StringComparison.Ordinal) ||
            Requested.StartsWith("relief:",StringComparison.Ordinal) ? Requested[7..] : Requested;
        // "bare:" in front of any views takes the suit off first.
        static string Only=>Wished.StartsWith("bare:",StringComparison.Ordinal)?Wished[5..]:Wished;
        static Expedition game;
        static EditorWindow view;
        static Keyboard keys;
        static double deadline;
        static bool failed;

        static bool RecordedUplands(string name) => name is "shot-154" or "shot-156" or "outside-cost";

        // Each editor run starts one flight. Select the recorded ground before
        // Expedition chooses its berth, even for a comma-separated set of views.
        static int? RecordedLand(string name)
        {
            if(name is "contacts-outrun" or "dry" or "dry-shots" or "far" or "shade" ||
                name.StartsWith("shade-",StringComparison.Ordinal) ||
                name=="contacts" && Setting("PLACES",0)==0 ||
                name.StartsWith("snow-road",StringComparison.Ordinal) ||
                name.StartsWith("holes",StringComparison.Ordinal)) return 0;
            if(name.StartsWith("crash-",StringComparison.Ordinal))
            {
                var words=name.Split('-');
                if(Array.IndexOf(words,"owner")>=0) return 0;
                if(Array.IndexOf(words,"coastsave")>=0) return 1;
            }
            return name switch
            {
                "vesper-bay" or "vesper-water" or "vesper-water-cost" or "staircase-falls" => 3,
                _ when RecordedUplands(name) => 1,
                "home-blade" or "home-blade-grass" or "home-strip-grade" or "home-edge-grade" or
                "home-grade-pairs" or "ridge-flight" => 1,
                // Recorded pastures, bank surveys and the Tidewillow edge.
                "bank-gusts" or "foldray" or "foldray-return" or "foldray-cost" or "foldray-wings" or
                "foldray-range" or "foldray-banks" or "wickwing" or "wickwing-cost" or
                "wick-flight" or "meadow-pair" or "wick-nest" or "pasture-rest" or "pasture-bite" or
                "pasture-nitrogen" or "pocketbill-wild" or "sand-plug" or "marsh-wake" or "marsh-sneak" or
                "marsh-hunt" => 1,
                _ when name.StartsWith("hollowheath",StringComparison.Ordinal) ||
                    name.StartsWith("knotbloom",StringComparison.Ordinal) => 1,
                // The staged creek predates the live outlet at FloraField.ReedEast.
                "backsilver" or "backsilver-marsh" or "pipereed" or "pipereed-cut" or "pipereed-walk" or
                "pipereed-cost" or "stitchcase-wader" or "stitchcase-near" or "stitchcase-cost" or
                "stitchcase-emerge" or "stitchcase-leaves" or "stitchcase-wings" => 1,
                "shore-shelves" or "ores-vesper-graphite" or "stitchcase-bed" or "vesper-landings" or "plant-wheel" or "pasture-glove" or "foldray-paid" or "heap-flight" or "landing-hooves" => ReliefMap.Current,
                _ when name.StartsWith("cave-",StringComparison.Ordinal) => ReliefMap.Current,
                _ => null
            };
        }

        static LookViews()
        {
            if(string.IsNullOrEmpty(Folder)) return;
            if(Only=="suit-gauge") Environment.SetEnvironmentVariable("HELIOPAUSE_SHIP","Dray");
            LavaTubes.PreviewPools=Only=="cave-pool";
            IslandStream.PreviewBeach=Only switch { "shore-sand"=>1, "shore-wrack"=>2, "shore-cove"=>3, _=>0 };
            // Batch mode has no save folder. Pass this run's profile as
            // HELIOPAUSE_SAVE_ROOT to continue the quest in the next run.
            if(Only=="restart" || Only=="home-quest" && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT")))
                Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",Path.Combine(Folder,"profile"));
            if(Only is "quest-first-iron" or "quest-fifty" or "claw-iron-bite" or "claw-progress" or "claw-screens" or "claw-upgrade" or "home-first-iron" or "home-level" or "home-iron-tick" or "home-crate-opening" or "power-shelter-cable" or "power-shelter-clips" or "power-shelter-stow" or "home-graphite-helm" or "home-swift-boarding" or "vesper-bay" or "vesper-water" or "vesper-water-cost") Environment.SetEnvironmentVariable("HELIOPAUSE_SITE_SEED",LandingSite.First.ToString());
            if(Only=="river-mountains")
            {
                ReliefMap.NewFlight=2;
                Environment.SetEnvironmentVariable("HELIOPAUSE_SITE_SEED","987735");
                Environment.SetEnvironmentVariable("HELIOPAUSE_LOOK_SIZE","3456x2168");
            }
            else if(Only=="bay-183") PrepareBay183();
            else if(Only=="helm-valley") LandingSite.DriveStart();
            else if(Requested.StartsWith("legacy:",StringComparison.Ordinal)) ReliefMap.NewFlight=0;
            else if(Requested.StartsWith("relief:",StringComparison.Ordinal)) ReliefMap.NewFlight=ReliefMap.Current;
            else
            {
                var lands=Only.Split(',').Select(RecordedLand).Where(r=>r.HasValue).Distinct().ToArray();
                if(lands.Length>1) throw new InvalidOperationException($"Run views from different Vesper revisions separately: {Only}");
                if(lands.Length==1) ReliefMap.NewFlight=lands[0].Value;
            }
            EditorApplication.playModeStateChanged+=state=>{
                if(state!=PlayModeStateChange.EnteredPlayMode) return;
                // A machine that has not seen this ground shader yet compiles it for ten minutes.
                deadline=EditorApplication.timeSinceStartup+1800;
                EditorApplication.update+=()=>{
                    if(EditorApplication.timeSinceStartup<deadline) return;
                    Debug.LogError("LOOK timeout");
                    EditorApplication.Exit(1);
                };
                RenderPipelineManager.beginCameraRendering+=Compiled;
                game=UnityEngine.Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(Guard(Run()));
            };
            Application.logMessageReceived+=(message,trace,type)=>{
                if(type is not (LogType.Exception or LogType.Error or LogType.Assert)) return;
                failed=true;
                File.AppendAllText(Path.Combine(Folder,"failure.txt"),message+"\n"+trace+"\n");
            };
        }

        public static void Start()
        {
            if(string.IsNullOrEmpty(Folder) || !File.Exists(".lighting-cache")) throw new InvalidOperationException();
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Application.runInBackground=true;
            ShaderUtil.allowAsyncCompilation=false;
            // The Game view goes by the project's own setting while it draws. With that
            // one on, a frame that needs a new shader variant comes out in flat cyan.
            EditorSettings.asyncShaderCompilation=false;
            // Unity Search creates its first index on delayCall and skips it once play is pending.
            EditorApplication.delayCall+=()=>EditorApplication.EnterPlaymode();
        }

        // Asked whenever a picture is drawn, because the answer differs outside of that
        // and in the first frames.
        static void Compiled(ScriptableRenderContext context,Camera camera)
        {
            if(!ShaderUtil.allowAsyncCompilation) return;
            RenderPipelineManager.beginCameraRendering-=Compiled;
            Debug.LogError("LOOK FAILED pictures are drawn before their shaders are compiled");
        }

        // Unity abandons a coroutine that throws. Exit instead of timing out.
        static IEnumerator Guard(IEnumerator run)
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
                    EditorApplication.Exit(1);
                    yield break;
                }
                yield return next is IEnumerator inner ? Guard(inner) : next;
            }
        }

        static void SetResolution()
        {
            view=EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"),false,null,false);
            view.Show();
            view.ShowTab();
            var sizes=Type.GetType("UnityEditor.GameViewSizes,UnityEditor");
            var instance=typeof(ScriptableSingleton<>).MakeGenericType(sizes).GetProperty("instance",Static).GetValue(null);
            var group=sizes.GetProperty("currentGroup",Instance).GetValue(instance);
            var labels=(string[])group.GetType().GetMethod("GetDisplayTexts",Instance).Invoke(group,null);
            int index=Array.FindIndex(labels,s=>s.Contains("1920x1080"));
            if(index<0) throw new InvalidOperationException("No Full HD Game view preset.");
            // The owner's window halves to odd numbers, which even test sizes hide.
            // Pictures for print are drawn at 8K and shrunk, for clean edges.
            var asked=(Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK_SIZE")??(Only=="weave" || Only.StartsWith("holes") || Only.StartsWith("march")?"2974x1466":"")).Split('x');
            if(asked.Length==2) { Resize(int.Parse(asked[0]),int.Parse(asked[1])); return; }
            view.GetType().GetProperty("selectedSizeIndex",Instance).SetValue(view,index);
        }

        static RenderTexture GameViewTarget()
        {
            view.Repaint();
            return (RenderTexture)Type.GetType("UnityEditor.PlayModeView,UnityEditor").GetField("m_TargetTexture",Instance).GetValue(view);
        }

        static void Save(string label)
        {
            if(PlayerViews.Series(Only)) Debug.Log($"LOOK {label} {PlayerViews.State(game)}");
            var rt=GameViewTarget();
            var prior=RenderTexture.active;
            var copy=RenderTexture.GetTemporary(rt.width,rt.height,0,RenderTextureFormat.ARGB32);
            var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(rt,copy,new Vector2(1,-1),Vector2.up);
            else Graphics.Blit(rt,copy);
            RenderTexture.active=copy;
            image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(Folder,label+".png"),image.EncodeToPNG());
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(copy);
            UnityEngine.Object.Destroy(image);
        }

        static IEnumerator Frames(int count)
        {
            for(int i=0;i<count;i++) { view.Repaint(); yield return null; }
        }

        // The names asked for that some view answered to.
        static readonly System.Collections.Generic.HashSet<string> answered=new();

        static bool Wanted(string label)
        {
            if(Only.Length==0) return true;
            string name=Array.Find(Only.Split(','),n=>n==label || n=="cinder" && label.StartsWith("cinder"));
            if(name!=null) answered.Add(name);
            return name!=null;
        }

        // Freeze the player while the camera moves, then let exposure settle.
        static IEnumerator Shot(string label,Vector3 eye,Vector3 target,float fov,bool helmet=false)
        {
            if(Wanted(label)) yield return Photograph(label,eye,target,fov,helmet);
        }

        static IEnumerator Photograph(string label,Vector3 eye,Vector3 target,float fov,bool helmet=false)
        {
            game.enabled=false;
            Time.timeScale=1;
            if(helmet) Helmet(true);
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            game.eyes.fieldOfView=fov;
            if(Only=="home-thermometer-off") game.eyes.GetComponent<CameraResponse>().Snap();
            yield return Settle(label);
            Time.timeScale=1;
            game.enabled=true;
        }

        // A quick picture for long series, without the timing run.
        static IEnumerator Still(string label,Vector3 eye,Vector3 target,Vector3 up,float fov)
        {
            bool live=game.enabled;
            game.enabled=false;
            var home=(game.eyes.transform.localPosition,game.eyes.transform.localRotation,game.eyes.fieldOfView);
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
            game.eyes.fieldOfView=fov;
            if(Only=="room-air") game.eyes.GetComponent<CameraResponse>().Snap();
            yield return Frames(24);
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            yield return Frames(3);
            Save(label);
            (game.eyes.transform.localPosition,game.eyes.transform.localRotation,game.eyes.fieldOfView)=home;
            game.enabled=live;
        }

        static IEnumerator Hold(string label)
        {
            if(Wanted(label) || label==sizing) yield return Settle(label);
        }

        static IEnumerator Settle(string label)
        {
            yield return Frames(45);
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            yield return Frames(3);
            var timing=new FrameTiming[1];
            double gpu=0;
            int n=0;
            for(int i=0;i<60;i++)
            {
                FrameTimingManager.CaptureFrameTimings();
                yield return Frames(1);
                if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) { gpu+=timing[0].gpuFrameTime; n++; }
            }
            Save(label);
            Debug.Log(FormattableString.Invariant($"LOOK {label} gpu={(n>0?gpu/n:0):F3} ev={game.eyes.GetComponent<CameraResponse>()?.ExposureEV:F2}"));
        }

        static void Press(params Key[] down)
        {
            InputSystem.QueueStateEvent(keys,new KeyboardState(down));
            InputSystem.Update();
        }

        static void Face(float yaw,float pitch)
        {
            typeof(Expedition).GetField("yaw",Instance).SetValue(game,yaw);
            typeof(Expedition).GetField("pitch",Instance).SetValue(game,pitch);
        }

        // Breathe ahead of the clock, as if the wearer had just done the work.
        // Returns the lungs as they were.
        static object Exert(float seconds,float work)
        {
            var visor=typeof(Expedition).GetProperty("Visor",Instance).GetValue(game);
            var field=visor.GetType().GetField("Lungs",Instance);
            object prior=field.GetValue(visor), lungs=field.GetValue(visor);
            var step=lungs.GetType().GetMethod("Step",Instance);
            for(float t=0;t<seconds;t+=1/60f) step.Invoke(lungs,new object[]{1/60f,work,.6f,1f});
            field.SetValue(visor,lungs);
            return prior;
        }

        // P steps through three states. Reach the wanted one from any of them.
        static Instruments Layer(bool open)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=open;
            while(hud.Overlay!=open) typeof(Instruments).GetMethod("ToggleLayer",Instance).Invoke(hud,null);
            return hud;
        }

        // The layer over the live game, and the main thread time of its parts.
        static IEnumerator Marks(string label,Action frame=null)
        {
            if(!Wanted(label)) yield break;
            var hud=Layer(true);
            using var draw=ProfilerRecorder.StartNew(ProfilerCategory.Gui,"GUI.Repaint",120);
            for(int i=0;i<240;i++) { frame?.Invoke(); yield return Frames(1); }
            double sum=0;
            for(int i=0;i<draw.Count;i++) sum+=draw.GetSample(i).Value;
            var clock=Stopwatch.StartNew();
            int found=0;
            for(int i=0;i<50;i++) found=UnityEngine.Object.FindObjectsByType<AudioSource>().Length;
            double scan=clock.Elapsed.TotalMilliseconds/50;
            yield return Hold(label);
            Debug.Log(FormattableString.Invariant($"LOOK {label} marks {hud.SoundMarks} sounds and {hud.AnimalMarks} animals, IMGUI {sum*1e-6/Math.Max(1,draw.Count):F2} ms a frame, {scan:F3} ms to list {found} voices once a second"));
            if(hud.SoundMarks+hud.AnimalMarks==0) throw new InvalidOperationException("The debug layer drew no marks.");
            Layer(false);
        }

        // Sea animals, from three metres above deep water.
        static IEnumerator Shoal()
        {
            if(!Wanted("layer-sea")) yield break;
            game.enabled=false;
            var random=new System.Random(5);
            double east=0, north=0;
            for(int i=0;i<30000 && (i==0 || OceanWorld.ChartHeight(east,north) is >-12 or <-40);i++)
                (east,north)=((random.NextDouble()-.5)*400000,(random.NextDouble()-.5)*400000);
            game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,14,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            var eye=Vector3.up*(3-game.Local.Position.y);
            void Swim()
            {
                game.eyes.transform.position=eye;
                game.weather.Simulate(game,1f/30);
                game.Marine.Tick(1f/30);
                game.Fauna.Tick(1f/30);
                int near=-1;
                for(int i=0;i<game.Marine.Count;i++)
                    if(near<0 || (game.Marine[i].Position-eye).sqrMagnitude<(game.Marine[near].Position-eye).sqrMagnitude) near=i;
                if(near>=0) game.eyes.transform.rotation=Quaternion.LookRotation(game.Marine[near].Position-eye);
            }
            for(int i=0;i<120;i++) { Swim(); yield return Frames(1); }
            Debug.Log($"LOOK {game.Marine.Count} swimmers over {OceanWorld.ChartHeight(east,north):F0} m");
            yield return Marks("layer-sea",Swim);
            game.enabled=true;
        }

        // Hole the cabin around the wearer, then stop the clock once the
        // faceplate is down.
        static IEnumerator Breach()
        {
            if(!Wanted("breach")) yield break;
            var damage=game.damage;
            var visor=typeof(Expedition).GetProperty("Visor",Instance).GetValue(game);
            var worn=visor.GetType().GetField("Lungs",Instance);
            object prior=worn.GetValue(visor);
            var hole=Activator.CreateInstance(typeof(HullDamage.Opening),Instance,null,
                new object[]{new Vector3(1.9f,1.4f,1),Vector3.left,"Look breach",12f,HullDamage.Pane.None,false,1f,Vector3.zero},null);
            typeof(HullDamage).GetMethod("Breach",Instance).Invoke(damage,new[]{hole});
            for(int i=0;i<600 && !game.OnSuit;i++) yield return Frames(1);
            yield return Frames(20);
            object lungs=worn.GetValue(visor);
            float Read(string name) => (float)lungs.GetType().GetProperty(name,Instance).GetValue(lungs);
            Debug.Log(FormattableString.Invariant($"LOOK breach suit {game.OnSuit} cabin {damage.Pressure:F0} kPa shock {Read("Shock"):F2} bloom {Read("Bloom"):F2} film {Read("Film"):F2}"));
            Time.timeScale=0;
            yield return Hold("breach");
            Time.timeScale=1;
            damage.Service();
            game.Atmosphere.Reset(101.3f,100);
            yield return Frames(40);
            worn.SetValue(visor,prior);
        }

        static void Helmet(bool visible) =>
            typeof(Footing).GetMethod("ShowHelmet",Instance).Invoke(game.Feet,new object[]{visible});

        static Vector3 Ground(Vector3 p)
        {
            var hits=Physics.RaycastAll(p+Vector3.up*30,Vector3.down,80,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var hit in hits) if(hit.collider is MeshCollider) return hit.point;
            throw new InvalidOperationException("No ground at "+p);
        }

        static void Place(Vector3 feet,float yaw)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=Ground(feet)+Vector3.up*.05f;
            motor.enabled=true;
            Physics.SyncTransforms();
            Face(yaw,0);
        }

        // Crowns at walking range, the turf underfoot, and one bench of
        // specimens for each other world held up against the open sky.
        static IEnumerator Greenery(Vector3 stand,Vector3 side,Vector3 light)
        {
            Helmet(false);
            var clear=stand+side*2.5f;
            yield return Shot("turf",clear+Vector3.up*1.65f,Ground(clear+side*3.4f),60);
            yield return Shot("turf-near",clear+Vector3.up*.55f,Ground(clear+side*1.9f)+Vector3.up*.14f,50);
            var stems=UnityEngine.Object.FindObjectsByType<FloraTrunk>();
            Array.Sort(stems,(a,b)=>(a.transform.position-stand).sqrMagnitude.CompareTo((b.transform.position-stand).sqrMagnitude));
            if(stems.Length>0)
            {
                var stem=stems[0].transform;
                float size=stem.lossyScale.y;
                var level=new Vector3(light.x,0,light.z).normalized;
                var across=Vector3.Cross(Vector3.up,level);
                Vector3 Eye(Vector3 from) => Ground(stem.position+from*(7.4f*size))+Vector3.up*1.7f;
                var crown=stem.position+Vector3.up*(5.4f*size);
                yield return Shot("crown",Eye((across+level*.6f).normalized),crown,52);
                yield return Shot("crown-backlit",Eye((across*.35f-level).normalized),crown,52);
                yield return Shot("grove",Eye(across*.8f)+across*26,stem.position+Vector3.up*3,40);
            }
            foreach(var (label,world) in new[]{("ochre",1),("lumen",2),("frost",3)})
            {
                if(!Wanted(label)) continue;
                var level=new Vector3(light.x,0,light.z).normalized;
                var across=Vector3.Cross(Vector3.up,level);
                var bench=stand+Vector3.up*50;
                var material=UnityEngine.Object.FindAnyObjectByType<FloraField>().leaves;
                var bed=new GameObject(label).transform;
                for(int species=0;species<4;species++)
                for(int variant=0;variant<3;variant++)
                {
                    var plant=new GameObject("Specimen",typeof(MeshFilter),typeof(MeshRenderer));
                    plant.transform.SetParent(bed,false);
                    plant.transform.position=bench+across*((variant-1)*(species switch{0=>7.5f,1=>2.7f,2=>1.7f,_=>.9f}))
                        +level*(species*2.8f)+Vector3.up*(species switch{0=>0,1=>.55f,2=>.75f,_=>.85f});
                    plant.GetComponent<MeshFilter>().sharedMesh=FloraGeometry.Build(world,species,variant,0);
                    plant.GetComponent<MeshRenderer>().sharedMaterial=material;
                }
                yield return Shot(label,bench+(level+across*.3f).normalized*13+Vector3.up*2.6f,bench+Vector3.up*3.8f,54);
                UnityEngine.Object.Destroy(bed.gameObject);
            }
        }

        // Stop the clock at the peak of an exhalation, then photograph it.
        static IEnumerator Exhale(string label)
        {
            var visor=typeof(Expedition).GetProperty("Visor",Instance).GetValue(game);
            var lungs=visor.GetType().GetField("Lungs",Instance);
            float Fog()
            {
                var state=lungs.GetValue(visor);
                return (float)state.GetType().GetProperty("Bloom",Instance).GetValue(state);
            }
            float last=Fog();
            bool rising=false;
            for(int i=0;i<400;i++)
            {
                yield return Frames(1);
                float fog=Fog();
                if(rising && fog<last) break;
                rising=fog>last;
                last=fog;
            }
            Debug.Log(FormattableString.Invariant($"LOOK {label} fresh fog {last:F2}"));
            Time.captureDeltaTime=0;
            Time.timeScale=0;
            yield return Hold(label);
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
        }

        // The wearer's own view through the dome, outdoors.
        static IEnumerator Visor(Vector3 start,float sunward)
        {
            if(!Wanted("visor-rest") && !Wanted("visor-sun") && !Wanted("visor-breath") && !Wanted("visor-rain")) yield break;
            Press();
            FoulAir.Set(game,true); // Or the visor would be up.
            if(Wanted("visor-rest") || Wanted("visor-sun"))
            {
                Place(start,sunward+75);
                yield return Frames(300);
                if(Wanted("visor-rest")) yield return Exhale("visor-rest");
                Face(sunward+14,-6);
                if(Wanted("visor-sun")) yield return Exhale("visor-sun");
            }
            if(Wanted("visor-breath"))
            {
                // Sprint in a tight circle to stay on the open ground.
                Place(start,sunward);
                yield return Frames(20);
                Press(Key.LeftShift,Key.W);
                for(int i=0;i<660;i++)
                {
                    Face(sunward+75+i*3,0);
                    yield return Frames(1);
                }
                Press();
                Face(sunward+75,0);
                yield return Exhale("visor-breath");
            }
            if(Wanted("visor-rain"))
            {
                Place(start,sunward+75);
                if(!game.weather.DebugPanel.Set(game,WeatherPreset.Rain)) throw new InvalidOperationException("Rain unavailable");
                yield return Frames(420);
                yield return Exhale("visor-rain");
            }
            FoulAir.Set(game,false);
        }

        // The same suit facing the light, and the hands the player always sees.
        static IEnumerator Wearer(Vector3 start,float sunward)
        {
            var body=game.transform;
            if(Wanted("suit-lit") || Wanted("suit-near"))
            {
                Place(start,sunward+38);
                yield return Frames(40);
                var chest=body.position+Vector3.up*1.18f;
                yield return Shot("suit-lit",chest+body.forward*2.05f-body.right*.7f+Vector3.up*.2f,chest-Vector3.up*.12f,48,true);
                yield return Shot("suit-near",chest+body.forward*.92f-body.right*.42f+Vector3.up*.1f,chest+Vector3.up*.03f-body.right*.05f,40,true);
                Helmet(false);
            }
            if(Wanted("sleeve"))
            {
                Place(start,sunward+75);
                yield return Frames(20);
                var pack=game.Pack;
                var use=pack.GetType().GetMethod("Use",Instance);
                use.Invoke(pack,new object[]{game,2});
                yield return Frames(40);
                yield return Exhale("sleeve");
                use.Invoke(pack,new object[]{game,2});
            }
        }

        // Offsets are metres in the vehicle frame: right, up, forward. It parks
        // facing aft with its left side to the aisle.
        static IEnumerator Trike()
        {
            var root=game.Trike.Root;
            var model=game.Trike.Model;
            foreach(var (label,eye,target,fov) in new[]{
                ("trike",new Vector3(-1.75f,1.45f,1.55f),new Vector3(0,.53f,.02f),52f),
                ("trike-rear",new(-1.6f,1.5f,-1.75f),new(0,.5f,-.15f),54),
                ("trike-near",new(-.92f,.88f,.42f),new(-.12f,.56f,.10f),50),
                ("trike-front",new(-.55f,.95f,1.62f),new(-.05f,.72f,.80f),44),
                ("trike-wheel",new(-1.02f,.62f,-.62f),new(-.40f,.32f,-.78f),50),
                ("trike-detail",new(-.66f,.58f,.02f),new(-.15f,.46f,.05f),50),
                ("trike-fork",new(-.62f,.62f,.50f),new(-.10f,.42f,.76f),50),
                ("trike-seat",new(0,1.636f,.07f),new(0,1.06f,.72f),62)})
            {
                if(!Wanted(label)) continue;
                model.SetPower(label!="trike-near",label=="trike-front");
                yield return Shot(label,root.TransformPoint(eye),root.TransformPoint(target),fov);
            }
            model.SetPower(false,false);
            yield return Hose(root,model);
            if(!Wanted("trike-rider") && !Wanted("trike-ride")) yield break;
            // Seat a crewmate and strap down a case to check reach and clearance.
            var rider=new TrikeRider(game.pilot,model,1);
            rider.Show(model.Fork);
            var load=FreightCase.Build(model.Mounts[0]);
            yield return Shot("trike-rider",root.TransformPoint(-1.9f,1.5f,.9f),root.TransformPoint(0,.75f,-.05f),52);
            yield return Shot("trike-ride",root.TransformPoint(0,1.76f,.02f),root.TransformPoint(0,.98f,.72f),68);
            rider.Hide();
            UnityEngine.Object.Destroy(load.gameObject);
        }

        // The air line at arm's length, and again with its port out of view.
        static IEnumerator Hose(Transform root,object model)
        {
            var port=(Transform)model.GetType().GetProperty("AirPort",Instance).GetValue(model);
            var type=typeof(CargoTrike).Assembly.GetType("Heliopause.TrikeHose");
            var line=Activator.CreateInstance(type,true);
            var curve=type.GetMethod("Curve",Instance,null,new[]{typeof(Transform),typeof(Vector3),typeof(Vector3),typeof(bool),typeof(float),typeof(float)},null);
            var render=type.GetMethod("Render",Instance);
            var belt=port.position+root.TransformDirection(new Vector3(-.55f,.18f,-2.1f));
            var middle=(port.position+belt)*.5f;
            var side=root.right;
            foreach(var (label,eye,target,fov) in new[]{
                ("hose",middle-side*1.5f+Vector3.up*.55f,middle,58f),
                ("hose-near",belt-side*.38f+Vector3.up*.22f+root.forward*.35f,belt+root.forward*.45f-Vector3.up*.08f,42f),
                ("hose-down",belt+Vector3.up*.68f+root.forward*.05f,belt+root.forward*.12f-Vector3.up*.5f,60f)})
            {
                if(!Wanted(label)) continue;
                curve.Invoke(line,new object[]{port,belt,Vector3.up,false,1f,.02f});
                render.Invoke(line,new object[]{port});
                yield return Shot(label,eye,target,fov);
                var hose=port.Find("Air hose").GetComponent<MeshRenderer>();
                Debug.Log($"LOOK {label} drawn {hose.isVisible} bounds {hose.bounds.size}");
            }
            type.GetMethod("Dispose").Invoke(line,null);
        }

        // Seconds until the sun first stands about seven degrees above the site.
        static double DuskEpoch()
        {
            for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/2000)
            {
                var star=SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,BinarySystem.Time+t);
                if(star.Direction.y is >.10f and <.14f && star.Visibility>.99f) return t;
            }
            throw new InvalidOperationException("No low sun over this site.");
        }

        // The walk line of the test menu, the slider, the pilot's own legs in full
        // stride and a crew mate's from the side.
        static IEnumerator Striding(Vector3 start,float yaw)
        {
            if(!Wanted("stride")) yield break;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            Place(start,yaw);
            Press(Key.F4); yield return Frames(1); Press(); yield return Frames(30);
            Save("walk-1-menu");
            Press(Key.F4); yield return Frames(1); Press(); yield return Frames(4);
            game.SetPaused(true); yield return Frames(20);
            Save("walk-2-settings");
            game.SetPaused(false);
            hud.enabled=false;
            Press(Key.W,Key.LeftShift);
            for(int i=0;i<84;i++) { Face(yaw,52); yield return Frames(1); if(i>=60 && i%6==0) Save("walk-3-own-"+i); }
            Press(); yield return Frames(60);
            // The same legs from outside: a start, a stop, a sharp corner and steps
            // to the side. The camera goes along, except where the boots should rest.
            var way=Quaternion.Euler(0,yaw,0);
            var eye=game.eyes.transform;
            game.enabled=false;
            var helmet=typeof(Footing).GetMethod("ShowHelmet",Instance);
            helmet.Invoke(game.Feet,new object[]{true});
            foreach(var (name,held,lead,stay) in new[]{("start",new[]{Key.W,Key.LeftShift},0,false),("stop",new[]{Key.W,Key.LeftShift},75,true),("walkstop",new[]{Key.W},60,true),
                ("corner",new[]{Key.W,Key.LeftShift},75,true),("diagonal",new[]{Key.W,Key.D,Key.LeftShift},60,false),("side",new[]{Key.D},60,false),("back",new[]{Key.S},60,false)})
            {
                Place(start,yaw);
                game.transform.rotation=game.Feet.Facing(yaw);
                game.Feet.Reset();
                Press();
                for(int i=0;i<30;i++) game.Feet.Walk(game.Hands,1/60f,true);
                Press(held);
                for(int i=0;i<lead;i++) game.Feet.Walk(game.Hands,1/60f,true);
                var mark=game.transform.position+(stay ? way*new Vector3(0,0,name=="walkstop"?.2f:1f) : Vector3.zero);
                for(int i=0;i<60;i++)
                {
                    if(i==0 && stay && name!="corner") Press();
                    if(name=="corner") game.transform.rotation=game.Feet.Facing(yaw+90);
                    if(i>0) game.Feet.Walk(game.Hands,1/60f,true);
                    var at=stay ? mark : game.transform.position;
                    bool front=name=="side";
                    eye.SetPositionAndRotation(at+way*(front?new Vector3(.2f,1.1f,3.4f):new Vector3(name=="corner"?-4.6f:3.4f,1.15f,.4f)),
                        Quaternion.LookRotation(way*(front?new Vector3(-.2f,-.3f,-3.4f):new Vector3(name=="corner"?4.6f:-3.4f,-.3f,-.4f))));
                    yield return Frames(1);
                    if(i%4==0) Save($"walk-4-{name}-{i:00}");
                }
            }
            Press();
            helmet.Invoke(game.Feet,new object[]{false});
            game.enabled=true;
            Place(start,yaw);
            yield return Frames(4);
        }

        // Real mouse notches, touchpad fragments and key presses through the normal input loop.
        static IEnumerator Hotbar()
        {
            var kit=game.Pack;
            var slots=kit.Store.Slots;
            void Check(bool ok,string what)
            {
                Debug.Log($"LOOK hotbar {(ok?"pass":"FAIL")} {what} held={kit.Held} context={game.Hands.Context}");
                if(!ok) failed=true;
            }
            IEnumerator Roll(float delta,bool shift=false)
            {
                InputSystem.QueueStateEvent(Mouse.current,new MouseState { scroll=new Vector2(0,delta) });
                if(shift) Press(Key.LeftShift); else Press();
                yield return Frames(1);
                Press();
                yield return Frames(1);
            }

            game.GetComponent<Instruments>().enabled=true;
            game.Settings.hud=true;
            game.Settings.text=0;
            game.Wear(Outfit.Field);
            Place(new Vector3(15,0,-4),30);
            Face(30,25);
            yield return Frames(30);
            Check(Inventory.OnFoot(game) && game.Outside,"walking outside");
            // Exercise loose tools in the original arrangement as well as the starting belt.
            kit.Reset();
            slots[1]=ItemStack.Of(Inventory.Tool.Monocular);
            slots[2]=ItemStack.Of(Inventory.Tool.Detector);
            slots[3]=ItemStack.Of(Inventory.Tool.Builder);
            slots[6]=ItemStack.Of(Inventory.Tool.Mover);
            slots[7]=default;
            kit.Store.Revision++;
            yield return Roll(-120);
            Check(kit.Held==Inventory.Tool.Monocular,"skip bottle");
            yield return Tap(Key.Digit3);
            Check(kit.Held==Inventory.Tool.Detector,"digit selects detector");
            yield return Frames(24);
            Save("hotbar-detector");
            yield return Roll(.45f);
            Check(kit.Held==Inventory.Tool.Detector,"partial notch");
            yield return Roll(.55f);
            Check(kit.Held==Inventory.Tool.Monocular,"combined notch");
            yield return Roll(1);
            Check(kit.Held==Inventory.Tool.Mover,"wrap backwards");
            float brush=game.Cutter.Brush;
            Check(Mathf.Approximately(brush,.8f),"equipping leaves brush alone");
            yield return Roll(120);
            Check(kit.Held==Inventory.Tool.Mover && game.Cutter.Brush>brush,"brush owns wheel");
            brush=game.Cutter.Brush;
            yield return Roll(-1,true);
            Check(kit.Held==Inventory.Tool.Monocular && game.Cutter.Brush==brush,"shift wraps forwards");
            kit.Stow();
            yield return Tap(Key.Digit4);
            yield return Frames(20);
            game.Settings.text=2;
            yield return Frames(5);
            Save("hotbar-builder");
            yield return Roll(-120);
            Check(kit.Held==Inventory.Tool.Builder,"ordinary builder turn");
            Press(Key.Q);
            yield return Frames(18);
            Check(game.Build.Wheel.Open,"parts open");
            Save("hotbar-parts");
            int page=game.Build.Wheel.Page;
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { scroll=Vector2.down });
            Press(Key.Q,Key.LeftShift);
            yield return Frames(1);
            Check(game.Build.Wheel.Page!=page && kit.Held==Inventory.Tool.Builder,"parts own wheel");
            Press();
            yield return Frames(16);
            yield return Roll(-1,true);
            Check(kit.Held==Inventory.Tool.Kit,"shift leaves builder");
            yield return Roll(-1);
            Check(kit.Held==Inventory.Tool.Kit,"crate turn");
            yield return Roll(-1,true);
            Check(kit.Held==Inventory.Tool.Foam,"shift leaves crate");
            kit.Stow();
            yield return Tap(Key.Digit2);
            foreach(var key in new[]{Key.Tab,Key.M,Key.Escape})
            {
                yield return Tap(key);
                yield return Roll(-120);
                Check((kit.Open || game.Map.Open || game.Paused) && kit.Held==Inventory.Tool.Monocular,"modal "+key);
                yield return Tap(Key.Escape);
            }
            var awake=Heliopause.Hands.Awake;
            Heliopause.Hands.Awake=()=>false;
            try { yield return Roll(-1); } finally { Heliopause.Hands.Awake=awake; }
            Check(kit.Held==Inventory.Tool.Monocular,"window in background");
            Set(game,"Stowing",true);
            yield return Roll(120);
            float turn=(float)Get(game,"caseTurn");
            Check(kit.Held==Inventory.Tool.Monocular && turn==15,$"case owns wheel, {turn} degrees");
            yield return Roll(-.65f);
            yield return Tap(Key.Tab);
            yield return Tap(Key.Tab);
            yield return Roll(-.55f);
            Check(kit.Held==Inventory.Tool.Monocular,"partial gesture stops at pack");
            kit.Stow();
            kit.Store.Clear();
            slots[0]=ItemStack.Of(Inventory.Tool.Cartridge);
            slots[1]=ItemStack.Of(Inventory.Tool.FieldSuit);
            slots[2]=ItemStack.Of(Inventory.Tool.Steel);
            yield return Roll(-1);
            Check(kit.Held==Inventory.Tool.None && slots[0].Charge==Items.Bottle && slots[1].Item==Inventory.Tool.FieldSuit,"no tools or consumption");
            slots[4]=ItemStack.Of(Inventory.Tool.Lamp);
            yield return Roll(1);
            Check(kit.Held==Inventory.Tool.Lamp,"only tool");
            yield return Roll(-1);
            Check(kit.Held==Inventory.Tool.Lamp,"one tool stays equipped");
            yield return Tap(Key.Digit5);
            Check(kit.Held==Inventory.Tool.None,"stow");
            yield return Frames(10);
            Save("hotbar-empty");
            kit.Reset();
            var pad=InputSystem.AddDevice<Gamepad>();
            foreach(var button in new[]{GamepadButton.RightShoulder,GamepadButton.LeftShoulder})
            {
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(button));
                InputSystem.Update();
                yield return Frames(2);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(2);
                Check(kit.Held==(button==GamepadButton.RightShoulder?Inventory.Tool.Kit:Inventory.Tool.None),"bumper "+button);
            }
            if(game.Hull==ShipType.Swift)
            {
                Board(new(-.2f,.05f,-2.75f),0,0);
                yield return Frames(38);
                Look(new(-1,.85f,-2.75f));
                yield return Roll(1);
                yield return Frames(15);
                Check(!game.Outside && game.Prompt.Length>0 && kit.Held==Inventory.Tool.Builder,$"indoor wheel and prompt {game.Outside} {game.Prompt}");
                Save("hotbar-prompt");
            }
        }

        // What the pilot reads while flying by W, wheel and Shift. It flies the
        // ship away, so it runs alone.
        static IEnumerator Controls()
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            game.HelmAction("Engine");
            yield return Frames(100);
            yield return Frames(20);
            if(Only=="controls-shift")
            {
                typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
                Press(Key.Space);
                yield return Frames(300);
                Press(Key.LeftShift);
                yield return Frames(75);
                if(!game.Message.Contains("HOLD W")) throw new InvalidOperationException("Missing Shift hint at the helm: "+game.Message);
                Save("controls-shift");
                yield break;
            }
            Save("controls-1-ready");
            Press(Key.Space);
            yield return Frames(210);
            Press(Key.W);
            yield return Frames(75);
            yield return Frames(20);
            Save("controls-2-go");
            game.SetLimiter(Expedition.LimiterAt(100));
            yield return Frames(300);
            Save("controls-3-at-limit");
            game.SetLimiter(Expedition.LimiterAt(600));
            Press(Key.W,Key.LeftShift);
            yield return Frames(90);
            yield return Frames(20);
            Save("controls-4-boost");
            Press();
            game.HelmAction("Cruise");
            yield return Frames(20);
            Press(Key.V);
            yield return Frames(1);
            Press();
            yield return Frames(20);
            Save("controls-5-cruise-outside");
            Press(Key.V);
            yield return Frames(1);
            Press(Key.X);
            yield return Frames(120);
            yield return Frames(20);
            Save("controls-6-brake");
            Press();
            game.SetPaused(true);
            yield return Frames(20);
            Save("controls-7-keys");
            game.SetPaused(false);
        }

        static object Get(object from,string name)
        {
            for(var type=from.GetType();type!=null;type=type.BaseType)
            {
                if(type.GetField(name,Instance) is FieldInfo field) return field.GetValue(from);
                if(type.GetProperty(name,Instance) is PropertyInfo property) return property.GetValue(from);
            }
            throw new MissingMemberException(from.GetType().Name,name);
        }

        static object Call(object on,string name,params object[] with)
        {
            for(var type=on.GetType();type!=null;type=type.BaseType)
                if(type.GetMethod(name,Instance|BindingFlags.DeclaredOnly) is MethodInfo method) return method.Invoke(on,with);
            throw new MissingMethodException(on.GetType().Name,name);
        }

        delegate (float share,float loose) Loose(int world,double east,double north);
        delegate bool Level(int world,int x,int z,float height,out LandingSite site,out float relief);

        static T Internal<T>(Type type,string name,params Type[] signature) where T:Delegate =>
            (T)(signature.Length>0?type.GetMethod(name,Static,null,signature,null):type.GetMethod(name,Static)).CreateDelegate(typeof(T));

        // Angle of the skyline along a bearing, whether rock makes it, and how
        // much ground lies open in front of it.
        static (float angle,bool rock,float open) Skyline(Loose sand,double x,double z,float eye,Vector2 way)
        {
            float angle=-1, open=0;
            bool rock=false;
            for(float r=6;r<2600;r*=1.13f)
            {
                double e=x+way.x*r, n=z+way.y*r;
                float a=(OceanWorld.Height(e,n)-eye)/r;
                if(a<angle) continue;
                open+=.13f;
                angle=a;
                rock=sand(1,e,n).loose<.4f;
            }
            return (angle,rock,open);
        }

        // Move the clock on until the star climbs to this height over a place.
        static void Morning(int world,double east,double north,float degrees)
        {
            float Height(double t) => Mathf.Asin(Mathf.Clamp(SolarSystem.Surface(world,east/OceanWorld.RadiusOf(world),
                north/OceanWorld.RadiusOf(world),0,t).Direction.y,-1,1))*Mathf.Rad2Deg;
            double step=SolarSystem.Period/4000;
            for(double t=step;t<2*SolarSystem.Period;t+=step)
            {
                if(Height(t-step)>=degrees || Height(t)<degrees) continue;
                BinarySystem.Reset(t);
                return;
            }
            throw new InvalidOperationException($"The star never climbs to {degrees} degrees at {east}, {north}.");
        }

        // Search the seed's lattice for a landing in the dunes with a view, and
        // park there. Only the land around the first landing stays where it is
        // when a world changes its size, so all of these stand there.
        static IEnumerator Dunes(double centreEast,double centreNorth,float rockShare,float sun,Action<Vector3,float> found)
        {
            Morning(1,centreEast,centreNorth,sun);
            var sand=Internal<Loose>(typeof(OceanWorld),"SandAt");
            var level=Internal<Level>(typeof(LandingSite),"Survey",typeof(int),typeof(int),typeof(int),typeof(float),
                typeof(LandingSite).MakeByRefType(),typeof(float).MakeByRefType());
            OceanWorld.World=1;
            LandingSite chosen=default;
            var stand=Vector3.zero;
            float heading=0, best=float.NegativeInfinity;
            var star=SolarSystem.Surface(1,centreEast/OceanWorld.Radius,centreNorth/OceanWorld.Radius,0,BinarySystem.Time).Direction;
            float sunAt=Mathf.Atan2(star.x,star.z)*Mathf.Rad2Deg;
            int tested=0;
            for(int i=0;i<60000 && tested<70;i++)
            {
                uint h=OceanWorld.SiteSeed(1,i,91);
                int x=(int)(centreEast/4)*4+((int)(h & 1023)-512)*(rockShare<1?2:4), z=(int)(centreNorth/4)*4+((int)(h>>16 & 1023)-512)*(rockShare<1?2:4);
                if(sand(1,x,z).loose<.999f) continue;
                float y=OceanWorld.Height(x,z);
                if(rockShare==1)
                {
                    bool wall=false;
                    for(int k=0;k<12 && !wall;k++)
                    {
                        float a=k*30*Mathf.Deg2Rad;
                        wall=OceanWorld.Height(x+Mathf.Sin(a)*140,z+Mathf.Cos(a)*140)>y+30;
                    }
                    if(!wall) continue;
                }
                if(y<6 || !level(1,x,z,y,out var site,out _)) continue;
                tested++;
                for(int k=0;k<40;k++)
                {
                    float turn=k*2.39996f, reach=34+2.4f*k;
                    double ex=x+Mathf.Sin(turn)*reach, ez=z+Mathf.Cos(turn)*reach;
                    if(sand(1,ex,ez).loose<.999f) continue;
                    float eye=OceanWorld.Height(ex,ez)+1.7f;
                    var ring=new (float angle,bool rock,float open)[24];
                    for(int a=0;a<24;a++)
                    {
                        float bearing=a*15*Mathf.Deg2Rad;
                        ring[a]=Skyline(sand,ex,ez,eye,new Vector2(Mathf.Sin(bearing),Mathf.Cos(bearing)));
                    }
                    for(int a=0;a<24;a++)
                    {
                        float across=Mathf.Abs(Mathf.DeltaAngle(a*15,sunAt));
                        if(rockShare==1 ? across<105 : across<50 || across>140) continue;
                        // Stand high on the back of a dune, with others in view.
                        float score=.05f*(eye-y)-Mathf.Abs(across-72)*.012f, stone=0;
                        for(int b=-2;b<=2;b++)
                        {
                            var line=ring[(a+b+24)%24];
                            score+=.34f*line.open+Mathf.Clamp(line.angle,-.05f,rockShare==1?.4f:.16f)*(rockShare==1?14:2.2f)
                                -(rockShare==1?0:Mathf.Max(0,line.angle-.22f)*6);
                            if(line.rock) stone+=.2f;
                        }
                        score-=2.4f*Mathf.Abs(stone-rockShare);
                        if(score<=best) continue;
                        best=score;
                        chosen=site;
                        stand=new Vector3((float)(ex-x),0,(float)(ez-z));
                        heading=a*15;
                    }
                }
            }
            if(!chosen.Valid) throw new InvalidOperationException("No landing in the dunes.");
            game.Local.Park(chosen);
            game.StopTurn(chosen.Pose);
            yield return Frames(20);
            if(!game.weather.DebugPanel.Set(game,Sky())) throw new InvalidOperationException("Weather unavailable");
            Debug.Log(FormattableString.Invariant(
                $"LOOK dune landing {chosen.East:F0},{chosen.North:F0} of {tested}, score {best:F2}, sun {Mathf.Asin(star.y)*Mathf.Rad2Deg:F1}, stand {stand}, heading {heading}"));
            found(stand,heading);
        }

        static WeatherPreset Sky() =>
            Enum.Parse<WeatherPreset>(Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK_WEATHER")??"Clear");

        // Stand on the sand and let the tiles and relief maps arrive.
        static IEnumerator Camp(Vector3 at,float heading)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            var turn=Quaternion.Inverse(game.Rotation);
            float deck=game.Local.Position.y;
            double e=game.Latitude*OceanWorld.Radius+at.x, n=game.SurfaceAngle*OceanWorld.Radius+at.z;
            game.transform.position=turn*new Vector3(at.x,OceanWorld.Height(e,n)-deck+.05f,at.z);
            Face(heading,0);
            yield return Frames(90);
            game.transform.position=Ground(game.transform.position)+Vector3.up*.05f;
            motor.enabled=true;
            Physics.SyncTransforms();
        }

        static readonly string[] Sands={"dunes","dunes-near","dunes-far","dunes-low","dune-steps","dune-cliff","dunes-glare","dunes-wind","dunes-high","dune-rocks","dunes-cost"};

        static IEnumerator Desert()
        {
            if(Array.TrueForAll(Sands,label=>!Wanted(label))) yield break;
            Helmet(false);
            var stand=Vector3.zero;
            float heading=0;
            void Take(Vector3 at,float way) { stand=at; heading=way; }
            Vector3 Eye()=>game.transform.position+Vector3.up*1.7f;
            Vector3 Way(float yaw,float pitch)=>Quaternion.Euler(pitch,yaw,0)*Vector3.forward;
            if(Wanted("dunes") || Wanted("dunes-near") || Wanted("dunes-far") || Wanted("dune-steps") || Wanted("dunes-glare") || Wanted("dunes-wind") || Wanted("dunes-high") || Wanted("dunes-cost"))
            {
                yield return Dunes(-44000,40000,.3f,25,Take);
                yield return Camp(stand,heading);
                ProbeDunes();
                yield return Shot("dunes",Eye(),Eye()+Way(heading,1),58);
                yield return Shot("dunes-near",Eye(),Eye()+Way(heading+18,24),56);
                yield return Shot("dunes-far",Eye()+Vector3.up*70,Eye()+Vector3.up*70+Way(heading,9),58);
                yield return Shot("dunes-high",Eye()+Vector3.up*420,Eye()+Vector3.up*420+Way(heading,18),58);
                var light=-RenderSettings.sun.transform.forward;
                float sunward=Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg;
                yield return Shot("dunes-glare",Eye(),Eye()+Way(sunward+12,6),58);
                if(Wanted("dunes-cost")) yield return DuneCost();
                if(Wanted("dunes-wind"))
                {
                    if(!game.weather.DebugPanel.Set(game,WeatherPreset.Gusts)) throw new InvalidOperationException("Gusts unavailable");
                    yield return Frames(120);
                    yield return Shot("dunes-wind",Eye()+Vector3.up*9,Eye()+Vector3.up*9+Way(sunward+24,3),58);
                }
                if(Wanted("dune-steps"))
                {
                    // Level sand beside the ship, crossed by a short walk.
                    yield return Camp(new Vector3(34,0,30),sunward+120);
                    var from=game.transform.position;
                    Press(Key.W);
                    yield return Frames(120);
                    Press();
                    yield return Frames(20);
                    Debug.Log("LOOK prints "+(game.TryGetComponent<Footprints>(out var prints)?prints.Count:0));
                    var trail=game.transform.position-from;
                    var beside=Vector3.Cross(Vector3.up,trail).normalized;
                    var at=from+trail*.72f;
                    yield return Shot("dune-steps",Ground(at+beside*1.1f)+Vector3.up*1.25f,Ground(at-trail.normalized*.9f),52);
                }
            }
            if(Wanted("dunes-low"))
            {
                yield return Dunes(-44000,40000,.15f,16,Take);
                yield return Camp(stand,heading);
                yield return Shot("dunes-low",Eye(),Eye()+Way(heading,1),58);
            }
            if(Wanted("dune-cliff") || Wanted("dune-rocks"))
            {
                yield return Dunes(-50500,26800,1,34,Take);
                yield return Camp(stand,heading);
                yield return Shot("dune-cliff",Eye(),Eye()+Way(heading,-3),58);
                // The nearest boulder that is taller than a boot, seen from its sunlit side.
                var rock=Vector3.zero;
                float reach=float.MaxValue;
                foreach(var cell in Part<Array>(Part<object>(game.weather,"islands"),"cells"))
                foreach(var root in Part<System.Collections.Generic.List<Vector3>>(cell,"footprint"))
                {
                    var tile=Part<Vector2>(cell,"tile");
                    var at=new Vector3(tile.x+root.x,0,tile.y+root.z);
                    float away=(at-Eye()).sqrMagnitude;
                    if(root.y is <1.5f or >2.45f || away>=reach) continue;
                    reach=away;
                    rock=at;
                }
                if(reach<float.MaxValue)
                {
                    var light=-RenderSettings.sun.transform.forward;
                    rock=Ground(rock);
                    var from=Ground(rock+Quaternion.Euler(0,55,0)*new Vector3(light.x,0,light.z).normalized*4.2f)+Vector3.up*1.6f;
                    yield return Shot("dune-rocks",from,rock+Vector3.up*.25f,54);
                }
            }
        }

        // Paint the heights the shaders use and compare each with the sampler
        // that collision, planting and saves use.
        static void ProbeDunes()
        {
            var painter=new Material(Resources.Load<Shader>("DuneRelief"));
            const int size=1024;
            var target=new RenderTexture(size,size,0,UnityEngine.Experimental.Rendering.GraphicsFormat.R32G32_SFloat);
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            foreach(var (texel,width) in new[]{(1f,0f),(4f,0f),(8f,8f),(11f,12f)})
            for(int side=0;side<2;side++)
            {
                var block=new MaterialPropertyBlock();
                float x=side*1300, z=side*-900;
                block.SetVector("_DuneWindow",new Vector4(x,z,texel,0));
                block.SetFloat("_DuneProbe",width);
                var paint=new CommandBuffer();
                paint.SetRenderTarget(target);
                paint.DrawProcedural(Matrix4x4.identity,painter,0,MeshTopology.Triangles,3,1,block);
                Graphics.ExecuteCommandBuffer(paint);
                var request=AsyncGPUReadback.Request(target);
                request.WaitForCompletion();
                var data=request.GetData<Vector2>();
                float worst=0;
                double sum=0;
                int count=0,off=0;
                for(int j=3;j<size;j+=9)
                for(int i=5;i<size;i+=9)
                {
                    float gpu=data[j*size+i].x;
                    float cpu=OceanWorld.Height(east+x+(i+.5-512)*texel,north+z+(j+.5-512)*texel,width);
                    float gap=Mathf.Abs(gpu-cpu);
                    worst=Mathf.Max(worst,gap);
                    sum+=gap;
                    if(gap>.1f) off++;
                    count++;
                }
                Debug.Log(FormattableString.Invariant(
                    $"LOOK probe {texel} m texels, {width} m filter: {count} points, mean {sum/count*1000:F2} mm, worst {worst*1000:F0} mm, {off} over 100 mm"));
                if(worst>.25f) Debug.LogError("Dunes.hlsl and Dunes.cs no longer agree.");
            }
        }

        // Interleave a change with its absence, so that neither clock speed nor
        // another process can favour one side.
        static IEnumerator Cost(string label,Action on,Action off)
        {
            var timing=new FrameTiming[1];
            var times=new[]{new System.Collections.Generic.List<double>(),new System.Collections.Generic.List<double>()};
            for(int round=0;round<16;round++)
            for(int side=0;side<2;side++)
            for(int i=0;i<24;i++)
            {
                if(side==0) on(); else off();
                FrameTimingManager.CaptureFrameTimings();
                yield return Frames(1);
                if(i>7 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) times[side].Add(timing[0].gpuFrameTime);
            }
            foreach(var list in times) list.Sort();
            Debug.Log($"LOOK samples {times[0].Count} and {times[1].Count}");
            double Middle(int side)=>times[side].Count>0 ? times[side][times[side].Count/2] : 0;
            Debug.Log(FormattableString.Invariant($"LOOK cost {label} {Middle(0)-Middle(1):F3} ms of {Middle(0):F3}"));
        }

        // Fields of the streamed ground, reached while the game stands still.
        static T Part<T>(object owner,string field)=>(T)owner.GetType().GetField(field,Instance).GetValue(owner);

        static IEnumerator DuneCost()
        {
            game.enabled=false;
            Helmet(false);
            var maps=Shader.GetGlobalVectorArray("_DuneMaps");
            yield return Frames(60);
            // Without its maps the ground falls back to the older material.
            yield return Cost("shading",()=>Shader.SetGlobalVectorArray("_DuneMaps",maps),
                ()=>Shader.SetGlobalVectorArray("_DuneMaps",new Vector4[3]));
            Shader.SetGlobalVectorArray("_DuneMaps",maps);
            var islands=Part<object>(game.weather,"islands");
            var ground=Part<Transform>(islands,"root").GetComponent<MonoBehaviour>();
            var skin=Shader.GetGlobalVector("_DuneSkin");
            yield return Cost("fine sand and rocks",()=>{ ground.enabled=true; Shader.SetGlobalVector("_DuneSkin",skin); },
                ()=>{ ground.enabled=false; Shader.SetGlobalVector("_DuneSkin",Vector4.zero); });
            ground.enabled=true;
            Shader.SetGlobalVector("_DuneSkin",skin);
            var shadows=Part<object>(Part<object>(islands,"dunes"),"shadows");
            void Shadows(bool far) => shadows.GetType().GetMethod("Reach").Invoke(shadows,new object[]{ far });
            yield return Cost("long shadows",()=>Shadows(true),()=>Shadows(false));
            Shadows(true);
            var region=Part<object>(islands,"region");
            var shown=Part<MeshFilter>(region,"shown");
            Mesh fine=Part<Mesh>(region,"sand"), coarse=Part<Mesh>(region,"grid");
            yield return Cost("finer grid",
                ()=>{ shown.sharedMesh=fine; Shader.SetGlobalVector("_RegionalBands",new Vector4(96,160)); },
                ()=>{ shown.sharedMesh=coarse; Shader.SetGlobalVector("_RegionalBands",new Vector4(48,128)); });
            shown.sharedMesh=fine;
            Shader.SetGlobalVector("_RegionalBands",new Vector4(96,160));
            var relief=Part<object>(islands,"dunes");
            var idle=new CommandBuffer();
            idle.SetRenderTarget(new RenderTexture(1,1,0));
            idle.ClearRenderTarget(false,true,Color.clear);
            void Moving(int level) => relief.GetType().GetField("moving",Instance).SetValue(relief,level);
            void Trail(int stage)
            {
                relief.GetType().GetField("stage",Instance).SetValue(relief,stage);
                relief.GetType().GetMethod("Update").Invoke(relief,new object[]{ game.Latitude*OceanWorld.Radius,
                    game.SurfaceAngle*OceanWorld.Radius,game.Local.Position.y,game.Rotation*game.eyes.transform.position,
                    game.Rotation*-RenderSettings.sun.transform.forward });
            }
            foreach(var (stage,label) in new[]{(0,"a strip of heights"),(4,"slopes"),(5,"half the light")})
            {
                // The timer also counts the gap after any work submitted ahead of the
                // frame, so the other side submits a clear of one pixel.
                yield return Cost("relief map, "+label,()=>{ Moving(0); Trail(stage); },()=>Graphics.ExecuteCommandBuffer(idle));
                Moving(-1);
            }
            game.enabled=true;
        }

        static void Log(FormattableString text) => Debug.Log("LOOK "+FormattableString.Invariant(text));

        delegate void Follow(Vector3 position,Quaternion rotation,Vector3 up,float gravity,Vector3 soil,float dt);

        // Drives the vehicle's spring model over an invented road, without the
        // rest of the game. Pose the contact plane exactly as the solver does.
        sealed class SpringRig
        {
            const float Base=.795f,Track=.389f;
            internal readonly object springs=Activator.CreateInstance(typeof(CargoTrike).Assembly.GetType("Heliopause.TrikeSprings"),true);
            internal float gravity=1.5f,distance,speed;
            readonly Func<float,float,float> road;
            internal SpringRig(Func<float,float,float> road) => this.road=road;

            internal object[] Wheels { get { var a=(Array)Get(springs,"wheels"); return new[]{a.GetValue(0),a.GetValue(1),a.GetValue(2)}; } }
            internal float[] Travel => Array.ConvertAll(Wheels,w=>1000*(float)Get(w,"Compression"));
            internal float Value(string name) => (float)Get(springs,name);

            internal (Vector3,Quaternion) Pose(float along)
            {
                Vector3 Contact(float x,float z) => new(x,road(x,along+z),along+z);
                Vector3 nose=Contact(0,Base),left=Contact(-Track,-Base),right=Contact(Track,-Base),rear=(left+right)*.5f;
                return ((rear+nose)*.5f,Quaternion.LookRotation(nose-rear,Vector3.Cross(nose-rear,right-left)));
            }

            internal void Step(float dt)
            {
                var (at,turn)=Pose(distance);
                Call(springs,"Follow",at,turn,Vector3.up,gravity,Vector3.zero,dt);
            }

            // The production loop never moves more than a tenth of a metre between contact tests.
            internal void Frame(float dt,float acceleration)
            {
                for(float rest=dt;rest>0;)
                {
                    float step=Mathf.Min(rest,.1f/Mathf.Max(10,Mathf.Abs(speed)));
                    rest-=step;
                    float next=Mathf.Max(0,speed+acceleration*step);
                    distance+=(speed+next)*.5f*step;
                    speed=next;
                    Step(step);
                }
            }
        }

        static void Springs()
        {
            foreach(float g in new[]{1.1f,1.5f,1.8f,9.81f})
                foreach(var (rider,kg) in new[]{(false,0f),(true,0f),(true,60f)})
                {
                    var rig=new SpringRig((x,z)=>0){gravity=g};
                    Call(rig.springs,"Carry",286f,rider,kg);
                    rig.Step(.01f);
                    var direct=rig.Travel;
                    for(int i=0;i<600;i++) rig.Step(.01f);
                    var s=rig.Travel;
                    Log($"springs sag g={g:F2} rider={rider} case={kg:F0} kg front {s[0]:F1} mm rear {s[1]:F1} {s[2]:F1} squash {1000*(float)Get(rig.Wheels[0],"Squash"):F1} solve error {Mathf.Abs(s[0]-direct[0]):F2} asleep={!(bool)Get(rig.springs,"Moving")}");
                }
            {
                // Mount, then watch the bounce ring down.
                var rig=new SpringRig((x,z)=>0);
                rig.Step(.002f);
                for(int i=0;i<1500;i++) rig.Step(.002f);
                var before=rig.Travel;
                Call(rig.springs,"Carry",286f,true,0f);
                var text="springs mount front";
                float peak=0;
                for(int i=0;i<1500;i++)
                {
                    rig.Step(.002f);
                    peak=Mathf.Max(peak,rig.Travel[0]);
                    if(i%50==49 && i<750) text+=FormattableString.Invariant($" {rig.Travel[0]:F1}");
                }
                Log($"{text} from {before[0]:F1} peak {peak:F1} settles {rig.Travel[0]:F1}");
            }
            foreach(int end in new[]{0,1})
            {
                // Lift one axle's road slowly under a lightly damped copy to read its frequency.
                var rig=new SpringRig((x,z)=>0);
                Call(rig.springs,"Carry",286f,true,0f);
                var wheels=(Array)Get(rig.springs,"wheels");
                for(int i=0;i<3;i++)
                {
                    var w=wheels.GetValue(i);
                    w.GetType().GetField("bump",Instance).SetValue(w,30f);
                    w.GetType().GetField("rebound",Instance).SetValue(w,30f);
                    wheels.SetValue(w,i);
                }
                rig.Step(.002f);
                for(int i=0;i<500;i++) rig.Step(.002f);
                float mean=rig.Travel[end];
                rig.springs.GetType().GetProperty("Moving",Instance).SetValue(rig.springs,true);
                foreach(var (name,kick) in new[]{("heaveRate",.03f),("pitchRate",end==0?.04f:-.04f)}) 
                    rig.springs.GetType().GetField(name,Instance).SetValue(rig.springs,(float)Get(rig.springs,name)+kick);
                int turns=0,first=0,last=0;
                float was=rig.Travel[end]-mean;
                for(int i=1;i<3000;i++)
                {
                    rig.Step(.002f);
                    float now=rig.Travel[end]-mean;
                    if(was<0 && now>=0) { if(turns++==0) first=i; last=i; }
                    was=now;
                }
                Log($"springs {(end==0?"front":"rear")} ridden frequency {(turns-1)/((last-first)*.002f):F2} Hz");
            }
            {
                float Course(float x,float z)
                {
                    float y=.018f*Mathf.Sin(z*2.9f+x*1.3f)+.011f*Mathf.Sin(z*6.1f-x*3);
                    if(x<0) { float d=(z-14)/.34f; if(d*d<1) y+=.07f*(1-d*d)*(1-d*d); }
                    y+=z>22?-.16f*(z-22)+.16f*Mathf.Min(3,Mathf.Max(0,z-25)):0;
                    return y;
                }
                float[][] reference=null;
                foreach(int hz in new[]{1000,20,30,60,144})
                {
                    var rig=new SpringRig(Course);
                    Call(rig.springs,"Carry",286f,true,20f);
                    rig.Step(.001f);
                    var trace=new float[12][];
                    float error=0,worst=0,peakFront=0,peakRear=0,air=0;
                    for(int k=0;k<12;k++)
                    {
                        // Half second marks land on a frame at every rate.
                        for(int i=0;i<hz/2;i++)
                        {
                            float a=k<3?4.2f:k<8?0:-11;
                            rig.Frame(1f/hz,a);
                            foreach(var w in rig.Wheels) air=Mathf.Max(air,(float)Get(w,"Airborne"));
                            peakFront=Mathf.Max(peakFront,rig.Travel[0]);
                            peakRear=Mathf.Max(peakRear,Mathf.Max(rig.Travel[1],rig.Travel[2]));
                        }
                        var now=rig.Travel;
                        trace[k]=now;
                        if(reference!=null) for(int i=0;i<3;i++)
                        {
                            float d=Mathf.Abs(now[i]-reference[k][i]);
                            error+=d*d/36; worst=Mathf.Max(worst,d);
                        }
                    }
                    reference??=trace;
                    Log($"springs course {hz} Hz peak front {peakFront:F1} rear {peakRear:F1} mm air {1000*air:F0} mm at {rig.distance:F2} m, rms {Mathf.Sqrt(error):F2} worst {worst:F2} mm against 1000 Hz strikes {Get(rig.Wheels[0],"Strikes")} {Get(rig.Wheels[1],"Strikes")}");
                }
            }
            {
                // An observer sees 15 poses a second, smoothed the way the crew view smooths them.
                float Course(float x,float z) => .02f*Mathf.Sin(z*2.3f+x)+.012f*Mathf.Sin(z*5.1f-x*2)+(x<0?.05f*Mathf.Exp(-(z-24)*(z-24)*9):0);
                SpringRig owner=new(Course){speed=6},other=new(Course);
                Vector3 sentAt=default,seenAt=default;
                Quaternion sentTurn=Quaternion.identity,seenTurn=Quaternion.identity;
                float error=0,range=0,worst=0,ownPeak=0,seenPeak=0,shake=0,ownShake=0,lastSeen=0,lastOwn=0,trend=0,ownTrend=0;
                var delay=new float[6];
                for(int i=0;i<600;i++)
                {
                    owner.Frame(1f/60,0);
                    if(i%4==0) (sentAt,sentTurn)=owner.Pose(owner.distance);
                    if(i==0) (seenAt,seenTurn)=(sentAt,sentTurn);
                    float t=1-Mathf.Exp(-18f/60);
                    seenAt=Vector3.Lerp(seenAt,sentAt,t);
                    seenTurn=Quaternion.Slerp(seenTurn,sentTurn,t);
                    Call(other.springs,"Follow",seenAt,seenTurn,Vector3.up,1.5f,Vector3.zero,1f/60);
                    float own=owner.Travel[0],seen=other.Travel[0];
                    if(i>60)
                    {
                        float lagged=delay[i%6];
                        error+=(seen-lagged)*(seen-lagged)/539; range+=(own-22)*(own-22)/539; worst=Mathf.Max(worst,Mathf.Abs(seen-lagged));
                        ownPeak=Mathf.Max(ownPeak,own); seenPeak=Mathf.Max(seenPeak,seen);
                        ownShake=Mathf.Max(ownShake,Mathf.Abs(own-lastOwn-ownTrend)); shake=Mathf.Max(shake,Mathf.Abs(seen-lastSeen-trend));
                    }
                    delay[i%6]=own;
                    ownTrend=own-lastOwn; trend=seen-lastSeen; lastOwn=own; lastSeen=seen;
                }
                Log($"springs remote front travel rms {Mathf.Sqrt(range):F1} mm about sag, observer differs {Mathf.Sqrt(error):F1} rms {worst:F1} worst after 0.1 s lag, peaks {ownPeak:F0} {seenPeak:F0}, largest frame to frame change of rate {ownShake:F1} {shake:F1} mm");
            }
            {
                var springs=new SpringRig((x,z)=>0).springs;
                var go=(Follow)Delegate.CreateDelegate(typeof(Follow),springs,springs.GetType().GetMethod("Follow",Instance));
                var clock=new Stopwatch();
                for(int pass=0;pass<2;pass++)
                {
                    long before=GC.GetAllocatedBytesForCurrentThread();
                    clock.Restart();
                    for(int i=0;i<6000;i++) go(new Vector3(0,.01f*Mathf.Sin(i*.2f),i*.1f),Quaternion.identity,Vector3.up,1.5f,Vector3.one,1f/60);
                    clock.Stop();
                    if(pass==1) Log($"springs cost {clock.Elapsed.TotalMilliseconds*1000/6000:F1} us per 60 Hz frame at speed in the editor, {GC.GetAllocatedBytesForCurrentThread()-before} bytes allocated in 6000 frames");
                }
            }
            {
                var rig=new SpringRig((x,z)=>0);
                rig.Step(.01f);
                var random=new System.Random(4);
                float Any() => random.Next(12) switch{0=>float.NaN,1=>float.PositiveInfinity,2=>-1e30f,3=>1e6f,_=>(float)random.NextDouble()*2-1};
                bool finite=true;
                for(int i=0;i<20000;i++)
                {
                    Call(rig.springs,"Follow",new Vector3(Any(),Any(),Any()),new Quaternion(Any(),Any(),Any(),Any()),new Vector3(Any(),Any(),Any()),Any()*10,new Vector3(Any(),i%2,0),Any()*.1f);
                    if(i%50==0) Call(rig.springs,"Carry",Any()*400,i%100==0,Any()*60);
                    finite&=float.IsFinite(rig.Value("Heave")+rig.Value("Pitch")+rig.Value("Roll")+rig.Travel[0]+rig.Travel[1]+rig.Travel[2]);
                    // Violent but legal motion must stay inside the stroke.
                    rig.gravity=1.5f;
                    if(i%10==0) { rig.distance+=(float)random.NextDouble()*.4f; rig.Step(.016f); }
                }
                Log($"springs hostile input finite={finite} travel {rig.Travel[0]:F1} {rig.Travel[1]:F1}");
                float held=rig.Value("Heave");
                for(int i=0;i<50;i++) rig.Step(0);
                Log($"springs paused moves {Mathf.Abs(rig.Value("Heave")-held):F6}");
            }
        }

        // A straight trial road held clear of the scenery: one rock in the
        // port wheel's path, a washboard, then a crest with a short drop.
        static float Trial(float x,float z)
        {
            float y=0;
            float a=(x+.389f)/.30f, b=(z-14)/.42f, d=1-a*a-b*b;
            if(d>0) y+=.115f*d*(2-d);
            if(z is >20 and <25) y+=.022f*Mathf.Sin((z-20)*6.2832f/1.25f);
            y+=.62f*Mathf.SmoothStep(0,1,(z-30)/4.2f)-.62f*Mathf.SmoothStep(0,1,(z-34.4f)/2.6f);
            return y;
        }

        static GameObject BuildTrial(Vector3 at,Quaternion turn)
        {
            const int wide=81,run=901;
            var points=new Vector3[wide*run];
            var strip=new System.Collections.Generic.List<int>();
            for(int j=0;j<run;j++) for(int i=0;i<wide;i++)
            {
                float x=(i-40)*.05f, z=j*.06f;
                points[j*wide+i]=new(x,Trial(x,z),z);
                if(i==0 || j==0) continue;
                int k=j*wide+i;
                strip.AddRange(new[]{k-wide-1,k-1,k,k-wide-1,k,k-wide});
            }
            var mesh=new Mesh{indexFormat=IndexFormat.UInt32,vertices=points,triangles=strip.ToArray()};
            mesh.RecalculateNormals();
            // The solver accepts streamed terrain by this name.
            var track=new GameObject("Ocean island",typeof(MeshFilter),typeof(MeshRenderer),typeof(MeshCollider));
            track.transform.SetPositionAndRotation(at,turn);
            track.GetComponent<MeshFilter>().sharedMesh=mesh;
            track.GetComponent<MeshCollider>().sharedMesh=mesh;
            track.GetComponent<MeshRenderer>().sharedMaterial=new Material(Shader.Find("Universal Render Pipeline/Lit")){color=new Color(.36f,.33f,.29f)};
            return track;
        }

        static object TrikeBody => Get(game.Trike,"Model");

        static void Trace(string label,int frame,ref float eyeWas,ref float eyeRate,ref float jolt)
        {
            var springs=Get(TrikeBody,"Springs");
            var wheels=(Array)Get(springs,"wheels");
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            float eye=Vector3.Dot(game.eyes.transform.position,up), rate=(eye-eyeWas)/Time.deltaTime;
            float accel=(rate-eyeRate)/Time.deltaTime;
            eyeWas=eye; eyeRate=rate;
            if(frame>2) jolt=Mathf.Max(jolt,Mathf.Abs(accel));
            float Mm(int i,string name) => 1000*(float)Get(wheels.GetValue(i),name);
            if(frame%3==0) Log($"{label} t={frame/30f:F2} v={(float)Get(game.Trike,"Speed"):F2} heave={1000*(float)Get(springs,"Heave"):F0} pitch={57.3f*(float)Get(springs,"Pitch"):F2} roll={57.3f*(float)Get(springs,"Roll"):F2} travel {Mm(0,"Compression"):F0} {Mm(1,"Compression"):F0} {Mm(2,"Compression"):F0} air {Mm(0,"Airborne"):F0} {Mm(1,"Airborne"):F0} {Mm(2,"Airborne"):F0} tyre {Mm(0,"Squash"):F0} {Mm(1,"Squash"):F0} {Mm(2,"Squash"):F0} eye a={accel:F1}");
        }

        // Follow the moving vehicle from outside and keep every nth frame.
        static IEnumerator Chase(string label,Vector3 eye,Vector3 target,float fov,int frames,int every,Func<int,Key[]> hands)
        {
            float was=0,rate=0,jolt=0;
            int shot=0;
            var outside=typeof(Expedition).GetProperty("Exterior",Instance);
            for(int i=0;i<frames;i++)
            {
                Press(hands(i));
                yield return null;
                Trace(label,i,ref was,ref rate,ref jolt);
                var root=game.Trike.Root;
                var from=root.TransformPoint(eye);
                game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(root.TransformPoint(target)-from,Quaternion.Inverse(game.Rotation)*Vector3.up));
                game.eyes.fieldOfView=fov;
                // The wearer's faceplate does not belong in an outside view.
                outside.SetValue(game,true);
                view.Repaint();
                yield return new WaitForEndOfFrame();
                outside.SetValue(game,false);
                if(i%every==0) Save($"{label}-{shot++:D2}");
            }
            var wheels=(Array)Get(Get(TrikeBody,"Springs"),"wheels");
            Log($"{label} ended strikes {Get(wheels.GetValue(0),"Strikes")} {Get(wheels.GetValue(1),"Strikes")} {Get(wheels.GetValue(2),"Strikes")} peak eye acceleration {jolt:F1} m/s2");
        }

        static void Stand(Vector3 at,float yaw)
        {
            var root=game.Trike.Root;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            root.SetPositionAndRotation(at,Quaternion.FromToRotation(Vector3.up,up)*Quaternion.Euler(0,yaw,0));
            Call(Get(TrikeBody,"Springs"),"Forget");
            var type=typeof(CargoTrike);
            type.GetField("speed",Instance).SetValue(game.Trike,0f);
            type.GetField("skid",Instance).SetValue(game.Trike,Vector3.zero);
        }

        // Skin the tread's centre line from the live bones, and measure it
        // against the ground under each hub. Returns the deepest point.
        static float Patch(out string text)
        {
            var root=game.Trike.Root;
            var wheels=(Array)Get(Get(TrikeBody,"Springs"),"wheels");
            float worst=0;
            text="";
            int k=0;
            foreach(var path in new[]{"Steering head/Fork foot/Front wheel","Port arm/Port motor","Starboard arm/Starboard motor"})
            {
                var wheel=root.Find("Chassis/"+path);
                var bones=wheel.GetComponent<SkinnedMeshRenderer>().bones;
                var hub=root.InverseTransformPoint(wheel.position);
                float squash=(float)Get(wheels.GetValue(k),"Squash"), road=(float)Get(wheels.GetValue(k),"rut");
                float low=9,at=0,fore=9,aft=9;
                for(int d=0;d<360;d++)
                {
                    int a=d/15;
                    var tread=Quaternion.Euler(d,0,0)*new Vector3(0,.29f,0);
                    Vector3 Skin(int i) => bones[i].TransformPoint(Quaternion.Inverse(Quaternion.Euler(i*15,0,0))*tread);
                    var p=root.InverseTransformPoint(Vector3.Lerp(Skin(a),Skin((a+1)%24),d/15f-a));
                    float z=p.z-hub.z, y=p.y-road;
                    if(y<low) { low=y; at=z; }
                    if(z is >.05f and <.07f) fore=Mathf.Min(fore,y);
                    if(z is <-.05f and >-.07f) aft=Mathf.Min(aft,y);
                }
                if(squash>0) worst=Mathf.Min(worst,low);
                text+=FormattableString.Invariant($" | squeeze {1000*(float)Get(wheels.GetValue(k++),"Compression"):F0} squash {1000*squash:F0} low {1000*low:F1} at {1000*at:F0} fore {1000*fore:F1} aft {1000*aft:F1}");
            }
            return worst;
        }

        static IEnumerator Ride(Vector3 light)
        {
            string[] all={"contact","patch","ramp","stroke","rock","crest","turn","terrain","walk"};
            if(Array.TrueForAll(all,s=>!Wanted("ride-"+s))) yield break;
            var trike=game.Trike;
            var root=trike.Root;
            var home=(root.position,root.rotation);
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var body=game.transform;
            game.GetComponent<CharacterController>().enabled=false;
            body.position=root.position-root.right*1.2f;
            game.eyes.transform.SetPositionAndRotation(body.position+Vector3.up*1.6f,Quaternion.LookRotation(root.position+Vector3.up*.6f-body.position-Vector3.up*1.6f));
            Physics.SyncTransforms();
            game.Mount(trike);
            if(!trike.Riding) throw new InvalidOperationException("Could not mount");
            Press();
            yield return Frames(40);
            Call(trike,"TogglePower");
            var level=Quaternion.FromToRotation(Vector3.up,up);
            float yaw=Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg+130;
            var at=new Vector3(Mathf.Sign(light.x)*60,16,-20);
            var track=BuildTrial(at,level*Quaternion.Euler(0,yaw,0));
            Vector3 On(float x,float z) => track.transform.TransformPoint(x,Trial(x,z),z);
            Physics.SyncTransforms();
            if(Wanted("ride-stroke"))
            {
                Stand(On(0,3),yaw);
                yield return Frames(5);
                game.enabled=false;
                var springs=Get(TrikeBody,"Springs");
                var wheels=(Array)Get(springs,"wheels");
                foreach(var (label,f,l,r) in new[]{("full",.140f,.085f,.085f),("droop",0f,0f,0f),("cross",.09f,.085f,0f)})
                {
                    for(int i=0;i<3;i++)
                    {
                        var w=wheels.GetValue(i);
                        w.GetType().GetField("squeeze",Instance).SetValue(w,i==0?f:i==1?l:r);
                        w.GetType().GetField("lift",Instance).SetValue(w,0f);
                        wheels.SetValue(w,i);
                    }
                    void Set(string name,float v) => springs.GetType().GetProperty(name,Instance).SetValue(springs,v);
                    float nose=.020f-f,tail=.012f-(l+r)*.5f;
                    Set("Heave",(nose+tail)*.5f); Set("Pitch",(nose-tail)/1.59f); Set("Roll",(l-r)/.778f); 
                    springs.GetType().GetProperty("Moving",Instance).SetValue(springs,true);
                    Call(TrikeBody,"Pose");
                    foreach(var (view,eye,target,fov) in new[]{("side",new Vector3(-2.3f,.75f,.1f),new Vector3(0,.5f,0),46f),
                        ("fork",new(-.95f,.62f,1.5f),new(-.05f,.55f,.78f),42),("arm",new(-.30f,.42f,-2.0f),new(-.05f,.40f,-.75f),46),
                        ("coil",new(-.02f,.56f,-1.62f),new(-.20f,.46f,-.83f),38)})
                    {
                        string name="ride-stroke-"+label+"-"+view;
                        var from=root.TransformPoint(eye);
                        game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(root.TransformPoint(target)-from,up));
                        game.eyes.fieldOfView=fov;
                        yield return Frames(12);
                        Save(name);
                    }
                }
                game.enabled=true;
                Call(springs,"Forget");
            }
            if(Wanted("ride-contact"))
            {
                Stand(On(0,3),yaw);
                yield return Frames(25);
                foreach(var (label,eye,target,fov) in new[]{("rear",new Vector3(-.95f,.16f,-1.35f),new Vector3(-.40f,.10f,-.80f),38f),
                    ("eyes",new(0,1.70f,.06f),new(0,1.0f,.72f),66),("saddle",new(-1.7f,1.5f,.9f),new(0,.8f,.1f),50)})
                {
                    game.enabled=false;
                    var from=root.TransformPoint(eye);
                    game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(root.TransformPoint(target)-from,up));
                    game.eyes.fieldOfView=fov;
                    typeof(Expedition).GetProperty("Exterior",Instance).SetValue(game,true);
                    yield return Frames(12);
                    Save("ride-contact-"+label);
                    typeof(Expedition).GetProperty("Exterior",Instance).SetValue(game,false);
                    game.enabled=true;
                }
            }
            if(Wanted("ride-patch"))
            {
                // Loaded tyres at each depth of the stroke, up to the ship's own gravity.
                Stand(On(0,3),yaw);
                yield return Frames(5);
                game.enabled=false;
                var springs=Get(TrikeBody,"Springs");
                foreach(var (g,kg,dive) in new[]{(1.5f,0f,0f),(9.81f,0f,0f),(9.81f,60f,0f),(9.81f,60f,20f),(9.81f,60f,-20f)})
                {
                    // A grade under the same plane loads one end to its stop.
                    var pull=root.localRotation*Quaternion.Euler(dive,0,0)*Vector3.up;
                    Call(springs,"Carry",286f,true,kg);
                    Call(springs,"Forget");
                    for(int i=0;i<200;i++) Call(springs,"Follow",root.localPosition,root.localRotation,pull,g,Vector3.zero,.01f);
                    springs.GetType().GetProperty("Moving",Instance).SetValue(springs,true);
                    Call(TrikeBody,"Pose");
                    float worst=Patch(out var text);
                    Log($"patch g={g:F2} case={kg:F0} grade={dive:F0} deepest {1000*worst:F1} mm{text}");
                    var from=root.TransformPoint(new(-1.7f,.18f,-.80f));
                    game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(root.TransformPoint(new(0,.18f,-.80f))-from,up));
                    game.eyes.fieldOfView=30;
                    yield return Frames(12);
                    Save(FormattableString.Invariant($"ride-patch-{g:F0}g-{kg:F0}kg-{dive:F0}"));
                }
                game.enabled=true;
                Call(springs,"Forget");
            }
            var w0=new[]{Key.W};
            var none=Array.Empty<Key>();
            var brake=new[]{Key.Space};
            if(Wanted("ride-rock"))
            {
                Stand(On(0,10.9f),yaw);
                yield return Chase("ride-rock",new(-.55f,.75f,-2.7f),new(0,.42f,-.4f),44,84,3,i=>(float)Get(trike,"Speed")<2.7f?w0:none);
            }
            if(Wanted("ride-crest"))
            {
                Stand(On(0,19),yaw);
                yield return Chase("ride-crest",new(-3.6f,1.0f,.5f),new(0,.55f,.1f),46,120,4,i=>i<78?w0:brake);
            }
            if(Wanted("ride-turn"))
            {
                Stand(On(0,37.5f),yaw);
                yield return Chase("ride-turn",new(0,1.1f,-4.2f),new(0,.55f,0),40,54,4,i=>i<30?w0:i<44?new[]{Key.W,Key.D}:new[]{Key.Space,Key.A});
            }
            UnityEngine.Object.Destroy(track);
            if(Wanted("ride-ramp"))
            {
                Press(Key.Space);
                Stand(home.position,home.rotation.eulerAngles.y);
                root.SetPositionAndRotation(home.position,home.rotation);
                yield return Frames(20);
                Log($"ramp {game.ToggleCargoRamp()}");
                yield return Frames(170);
                Log($"ramp progress {game.CargoRamp.Progress:F2} slope {game.CargoRamp.SlopeDegrees:F1}");
                yield return Chase("ride-ramp",new(-1.9f,.75f,-1.5f),new(0,.45f,-.1f),58,190,10,i=>i<165?w0:brake);
            }
            if(Wanted("ride-terrain") || Wanted("ride-walk"))
            {
                // Choose an open lane with the most relief that is still a road.
                float best=0,course=0;
                var from=Vector3.zero;
                foreach(float side in new[]{1f,-1f}) for(int k=0;k<36;k++)
                {
                    var begin=new Vector3(side*17,0,-6);
                    var ahead=Quaternion.Euler(0,k*10,0)*Vector3.forward;
                    float rough=0,last=0,slope=0,run=0;
                    try
                    {
                        for(;run<34;run+=.5f)
                        {
                            var p=Ground(begin+ahead*run);
                            if(p.y+game.Local.Position.y<1 || Mathf.Abs(p.x)<6 && Mathf.Abs(p.z)<26) break;
                            bool open=true;
                            foreach(var c in Physics.OverlapSphere(p+Vector3.up*1.1f,.85f)) open&=c.name=="Ocean island" || c.transform==game.transform;
                            if(!open) break;
                            if(run>0) { float s=(p.y-last)/.5f; if(Mathf.Abs(s)>.42f) break; if(run>.5f) rough=Mathf.Max(rough,Mathf.Abs(s-slope)); slope=s; }
                            last=p.y;
                        }
                    }
                    catch(InvalidOperationException) {}
                    if(run<22) continue;
                    Log($"lane {side} {k*10} run {run:F0} kink {rough:F3}");
                    if(rough+run*.002f>best) { best=rough+run*.002f; course=k*10; from=Ground(begin); }
                }
                if(best==0) throw new InvalidOperationException("No open ground");
                if(Wanted("ride-walk"))
                {
                    Stand(from,course);
                    yield return Chase("ride-walk",new(-3.1f,1.1f,.2f),new(0,.5f,0),44,90,9,i=>(float)Get(trike,"Speed")<1.4f?w0:none);
                }
                if(Wanted("ride-terrain"))
                {
                    Stand(from,course);
                    yield return Chase("ride-terrain",new(-3.1f,1.1f,.2f),new(0,.5f,0),44,135,9,i=>i<108?w0:brake);
                }
            }
            Press();
            Stand(home.position,home.rotation.eulerAngles.y);
            root.SetPositionAndRotation(home.position,home.rotation);
            Call(trike,"ReleaseRider");
            yield return Frames(5);
        }

        // Stand somewhere in the hold, in ship coordinates.
        static void Board(Vector3 feet,float yaw,float pitch)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=feet;
            motor.enabled=true;
            Physics.SyncTransforms();
            Face(yaw,pitch);
        }

        static void Look(Vector3 at)
        {
            var angles=Quaternion.LookRotation(at-game.eyes.transform.position).eulerAngles;
            Face(angles.y,Mathf.DeltaAngle(0,angles.x));
        }

        static IEnumerator ReadAlmanac(Vector3 light)
        {
            deadline+=1200;
            game.GetComponent<Instruments>().enabled=true;
            Place(new Vector3(light.x>0?15:-15,0,-4),Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg+140);
            var book=game.Book;
            void Require(bool ok,string message)
            {
                if(!ok) throw new InvalidOperationException("Almanac "+message);
            }
            foreach(string bad in new[]{null,"{","{\"format\":2,\"entries\":[]}","{\"format\":1,\"entries\":[null]}"})
                Require(new Almanac(bad).Count==0,"bad data");
            foreach(var (w,h) in new[]{(1280,800),(2974,1466)})
            {
                Resize(w,h);
                yield return Frames(60);
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                var start=Time.realtimeSinceStartupAsDouble;
                Press(Key.F1);
                yield return Frames(1);
                Debug.Log($"LOOK Almanac {w} opening frame {(Time.realtimeSinceStartupAsDouble-start)*1000:F2} ms");
                Press();
                yield return Frames(5);
                Require(game.Reading && book.Count>=3,"open");
                Save($"almanac-index-{w}x{h}");
                book.Filter("buGGy");
                yield return Frames(4);
                Require(book.Count==1,"case-insensitive alias search");
                Save($"almanac-search-{w}x{h}");
                book.Filter("crane");
                yield return Tap(Key.Enter);
                Require(book.Page?.id=="dray","read Dray");
                void CheckPicture(Almanac.Picture picture)
                {
                    string name=Path.GetFileNameWithoutExtension(picture.src);
                    Require(Resources.Load<Texture2D>("AlmanacPictures/"+name)!=null,"missing texture "+name);
                }
                CheckPicture(book.Page.hero);
                foreach(var section in book.Page.sections)
                    if(section.picture!=null) CheckPicture(section.picture);
                yield return Frames(4);
                Save($"almanac-entry-{w}x{h}");
                yield return Tap(Key.Tab);
                yield return Tap(Key.Tab);
                yield return Frames(4);
                Save($"almanac-scroll-{w}x{h}");
                var target=book.Page.Related[0].id;
                // Step past Overview and Dray's sections to the first related entry.
                for(int i=0;i<=book.Page.sections.Length;i++) yield return Tap(Key.RightArrow);
                yield return Tap(Key.Enter);
                Require(book.Page?.id==target,"follow link");
                yield return Tap(Key.Escape);
                Require(book.Page?.id=="dray","back to article");
                yield return Tap(Key.Escape);
                Require(book.Page==null && game.Reading,"back to results");
                book.Filter("");
                yield return Tap(Key.F1);
                Require(!game.Reading,"close");
            }
        }

        static IEnumerator Tap(Key key)
        {
            Press(key);
            yield return Frames(1);
            Press();
            yield return Frames(1);
        }

        // The star map away from the helm, and the places it leaves behind.
        static IEnumerator Chart(Vector3 start,float sunward)
        {
            string[] labels={"map-closed","map-foot","map-path","map-scroll","map-name","map-places","map-near","map-full","map-you","place-ground","place-far","map-trike","place-trike","map-helm","place-helm"};
            if(!Array.Exists(labels,Wanted)) yield break;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            var map=game.Map;
            var mouse=Mouse.current;
            void Expect(bool good,string what) { if(!good) throw new InvalidOperationException("map: "+what); }
            Rect Box(string name,params object[] with)
            {
                var type=typeof(StarMap);
                return (Rect)(with.Length>0?type.GetMethod(name,Instance).Invoke(map,with):type.GetProperty(name,Instance).GetValue(map));
            }
            IEnumerator Mousing(Vector2 at,MouseButton? button=null,float wheel=0)
            {
                var state=new MouseState { position=at,scroll=new Vector2(0,wheel) };
                InputSystem.QueueStateEvent(mouse,button.HasValue?state.WithButton(button.Value):state);
                InputSystem.Update();
                yield return Frames(1);
                InputSystem.QueueStateEvent(mouse,new MouseState { position=at });
                InputSystem.Update();
                yield return Frames(1);
            }
            IEnumerator Write(string text)
            {
                foreach(char c in text)
                {
                    InputSystem.QueueTextEvent(keys,c);
                    InputSystem.Update();
                    yield return Frames(1);
                }
            }
            Place(start,sunward+110);
            yield return Frames(60);
            var stood=game.transform.position;
            if(Only=="map-scroll")
            {
                typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
                Resize(1920,1080);
                yield return Frames(10);
                map.ClearSurfacePins();
                int world=OceanWorld.World;
                void Mark(string label,int metres,PlaceKind kind) =>
                    map.AddPlace(world,game.Latitude+metres/OceanWorld.Radius,game.SurfaceAngle,label,kind);
                Mark("Ridge",90,PlaceKind.View);
                // The globe has exactly one row. The ground also lists Swift.
                map.OpenChart(game,world);
                yield return Frames(15);
                var row=map.RowPixels(0).center;
                yield return Mousing(row,null,120);
                yield return Frames(15);
                Expect((int)Get(map,"VisibleRows")==1 && map.Zoom>1 && !(bool)Get(map,"ScrollPlaces"),"one row lets the wheel zoom");
                Save("map-scroll-short");
                var pad=HomeViews.DualSense();
                IEnumerator PointAtRow()
                {
                    foreach(var direction in new[]{Vector2.right,Vector2.zero})
                    {
                        using(StateEvent.From(pad,out var ev))
                        {
                            pad.leftStick.WriteValueIntoEvent(direction,ev);
                            InputSystem.QueueEvent(ev);
                        }
                        InputSystem.Update();
                        yield return Frames(1);
                    }
                    game.Hands.Put(row);
                    yield return Frames(2);
                }
                IEnumerator Trigger(bool up,int frames)
                {
                    foreach(float value in new[]{1f,0f})
                    {
                        using(StateEvent.From(pad,out var ev))
                        {
                            (up?pad.rightTrigger:pad.leftTrigger).WriteValueIntoEvent(value,ev);
                            InputSystem.QueueEvent(ev);
                        }
                        InputSystem.Update();
                        yield return Frames(value>0?frames:1);
                    }
                }
                yield return PointAtRow();
                float zoom=map.Zoom;
                yield return Trigger(true,2);
                Expect(game.Hands.OnPad && map.Zoom>zoom,"trigger zooms over one row");
                yield return Tap(Key.M);
                yield return Tap(Key.M);
                yield return Frames(10);
                int shown=(int)Get(map,"RowsShown");
                string[] names={"Spring","North camp","Lake","East pass","Shelf","Bluff","River bend","Overlook","West camp","Bay","Hilltop"};
                for(int i=0;i<shown;i++) Mark(names[i],130+45*i,PlaceKind.Flag);
                yield return Frames(6);
                int Scroll()=>(int)Get(map,"scroll");
                float Partial()=>(float)Get(map,"rolled");
                row=map.RowPixels(2).center;
                zoom=map.Zoom;
                yield return Mousing(row,null,120);
                Expect(Scroll()==0 && (bool)Get(map,"ScrollPlaces"),"top keeps wheel");
                yield return Mousing(row,null,-120);
                Expect(Scroll()==1,"wheel moves one row");
                Save("map-scroll");
                for(int i=0;i<4;i++) yield return Mousing(row,null,-120);
                int last=((System.Collections.IList)Get(map,"rows")).Count-shown;
                Expect(Scroll()==last && map.Zoom==zoom,"bottom keeps wheel");
                yield return PointAtRow();
                yield return Trigger(false,2);
                Expect(Scroll()==last && Partial()==0 && map.Zoom==zoom,"bottom keeps trigger");
                yield return Trigger(true,1);
                Expect(Partial()>0 && Scroll()==last,"partial trigger");
                var outside=new Vector2(Screen.width*.55f,Screen.height*.5f);
                game.Hands.Put(outside);
                yield return Frames(2);
                Expect(Partial()==0 && !(bool)Get(map,"ScrollPlaces"),"leaving clears the fraction");
                yield return Trigger(true,2);
                Expect(map.Zoom>zoom && Scroll()==last,"trigger zooms off list");
                yield return Frames(25);
                zoom=map.Zoom;
                game.Hands.Put(row);
                yield return Trigger(true,1);
                Expect(Scroll()==last,"no stray row on return");
                Save("map-scroll-pad");
                for(int i=0;i<60 && Scroll()>0;i++) yield return Trigger(true,3);
                yield return Trigger(true,2);
                Expect(Scroll()==0 && Partial()==0 && map.Zoom==zoom,"top keeps trigger");
                Resize(2560,1080);
                yield return Frames(12);
                row=map.RowPixels(2).center;
                game.Hands.Put(row);
                yield return Frames(5);
                Save("map-scroll-pad-wide");
                yield return Mousing(row,null,-120);
                Save("map-scroll-wide");
                yield return Mousing(outside,null,-120);
                Expect(map.Zoom<zoom && Scroll()==1,"wheel zooms off list");
                yield return Mousing(row,MouseButton.Left);
                Expect((bool)Get(map,"HasChoice"),"row opens Follow");
                var follow=(Rect)Call(map,"Pixels",Get(map,"followAction"));
                yield return Mousing(follow.center,MouseButton.Left);
                Expect(map.FollowedName(world)!="","Follow sets guidance");
                InputSystem.RemoveDevice(pad);
                Debug.Log("LOOK Places wheel, triggers, ends, leave, return and Follow passed");
            }
            yield return Hold("map-closed");
            if(Only!="map-scroll") yield return Tap(Key.M);
            yield return Frames(20);
            Expect(map.Open && map.FocusedWorld==OceanWorld.World && !game.Paused,"M opens it on foot over a running world");
            yield return Hold("map-foot");
            if(Only is "map-path" or "map-scroll")
            {
                yield return Mousing(Box("PlacesButton").center,MouseButton.Left);
                yield return Mousing(Box("WorldPathButton").center,MouseButton.Left);
                yield return Mousing(new Vector2(Screen.width*.8f,Screen.height*.3f));
                for(float t=0;t<5 && !Mathf.Approximately(map.Zoom,1);t+=Time.unscaledDeltaTime)
                    yield return Frames(1);
                Expect(map.Open && map.FocusedWorld==OceanWorld.World && Mathf.Approximately(map.Zoom,1),"planet row returns to globe");
                yield return Tap(Key.Escape); // Dismiss the planet card once the globe has arrived.
                yield return Hold("map-path");
                yield return Mousing(Box("SystemPathButton").center,MouseButton.Left);
                for(float t=0;t<3 && (map.FocusedWorld>=0 || !Mathf.Approximately(map.Zoom,1));t+=Time.unscaledDeltaTime)
                    yield return Frames(1);
                Expect(map.Open && map.FocusedWorld<0 && Mathf.Approximately(map.Zoom,1),"system row returns to full system");
                yield return Tap(Key.M);
                yield break;
            }
            // A hand is never exact. A few pixels off still means this spot.
            var here=(Vector2)Call(map,"HerePixel",game);
            yield return Mousing(here+new Vector2(6,-4),MouseButton.Right);
            yield return Write("Home, by the big mast");
            yield return Mousing(Box("KindPixels",PlaceKind.Home).center,MouseButton.Left);
            // Letters that are controls everywhere else.
            Expect(map.Open && map.SurfacePinCount(OceanWorld.World)==1,"typing stays in the name");
            yield return Hold("map-name");
            yield return Tap(Key.Enter);
            double r=OceanWorld.Radius;
            Expect(map.TrySurfacePin(OceanWorld.World,0,out double lat,out double lon),"home is kept");
            void Add(string name,PlaceKind kind,double east,double north) =>
                map.AddPlace(OceanWorld.World,lat+east/r,lon+north/r,name,kind);
            Add("Clear spring",PlaceKind.Water,64,38);
            Add("Tin outcrop",PlaceKind.Ore,-90,140);
            Add("Hunters at dusk",PlaceKind.Danger,240,-60);
            Add("North camp",PlaceKind.Camp,1900,5200);
            Add("Long view",PlaceKind.View,-310000,420000);
            Add("Glass coast",PlaceKind.Flag,520000,-260000);
            yield return Frames(4);
            yield return Mousing(Box("RowPixels",0).center,MouseButton.Left);
            yield return Mousing(new Vector2(Screen.width*.45f,Screen.height*.5f));
            yield return Hold("map-places");
            for(int i=0;i<15;i++) yield return Mousing(new Vector2(Screen.width*.45f,Screen.height*.5f),null,120);
            yield return Hold("map-near");
            yield return Tap(Key.M);
            Expect(!map.Open && (game.transform.position-stood).magnitude<.2f,"standing still while reading");
            Debug.Log($"LOOK map names {map.SurfacePinCount(OceanWorld.World)}, follows '{map.FollowedName(OceanWorld.World)}'");
            if(Wanted("map-full") || Wanted("map-you"))
            {
                int few=map.SurfacePinCount(OceanWorld.World);
                for(int i=few;i<StarMap.SurfacePinLimit;i++)
                    Add(i==few?new string('W',24):"Survey "+i,(PlaceKind)(i%8),700+90*i,-400+60*i);
                yield return Tap(Key.M);
                yield return Mousing(Box("RowPixels",3).center,null,-120);
                yield return Hold("map-full");
                yield return Tap(Key.M);
                while(map.SurfacePinCount(OceanWorld.World)>few) Call(map,"Delete",game,OceanWorld.World,few);
                // Three kilometres out, where the ship no longer stands for both.
                // The ground out there needs a moment to arrive.
                float High(Vector3 p)
                {
                    var off=game.Rotation*p;
                    return OceanWorld.Height(game.Latitude*r+off.x,game.SurfaceAngle*r+off.z);
                }
                var walk=Vector3.forward*3000;
                for(int i=1;i<36 && High(walk)<3;i++) walk=Quaternion.Euler(0,10*i,0)*Vector3.forward*3000;
                walk.y=High(walk)-game.Local.Position.y+.1f;
                for(int i=0;i<90;i++)
                {
                    game.transform.position=walk;
                    Physics.SyncTransforms();
                    yield return Frames(1);
                }
                Place(walk,sunward);
                yield return Frames(30);
                yield return Tap(Key.M);
                for(int i=0;i<18;i++) yield return Mousing(new Vector2(Screen.width*.45f,Screen.height*.5f),null,120);
                yield return Hold("map-you");
                yield return Tap(Key.Escape);
                Expect(!map.Open,"one Escape on foot");
            }

            var home=stood;
            foreach(var (label,away) in new[]{("place-ground",26f),("place-far",150f)})
            {
                if(!Wanted(label)) continue;
                var side=Quaternion.Euler(0,sunward+110,0)*Vector3.forward;
                Place(home-side*away,0);
                yield return Frames(30);
                Look(home+Vector3.up*1.8f);
                yield return Hold(label);
            }
            if(game.Trike is CargoTrike trike && (Wanted("map-trike") || Wanted("place-trike")))
            {
                game.GetComponent<CharacterController>().enabled=false;
                var body=game.transform;
                body.position=trike.Root.position-trike.Root.right*1.2f;
                var eye=body.position+Vector3.up*1.6f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(trike.Root.position+Vector3.up*.6f-eye));
                Physics.SyncTransforms();
                game.Mount(trike);
                Expect(trike.Riding,"mounted");
                yield return Frames(60);
                yield return Hold("place-trike");
                yield return Tap(Key.M);
                Expect(map.Open,"M opens it in the saddle");
                yield return Hold("map-trike");
                yield return Tap(Key.M);
                trike.GetType().GetMethod("ReleaseRider",Instance).Invoke(trike,null);
            }
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Frames(60);
            yield return Hold("place-helm");
            yield return Tap(Key.M);
            Expect(map.Open && map.FocusedWorld<0,"at the helm it still opens on the system");
            yield return Hold("map-helm");
            yield return Tap(Key.M);
            hud.enabled=false;
        }

        // One removable cell in each of the places it can live.
        static IEnumerator Cells()
        {
            string[] labels={"cell","cell-back","cell-dock","cell-dock-near","cell-bay-empty","cell-bay-fitted","cell-bay-side",
                "cell-gauge","cell-carry","cell-crew","cell-probe"};
            if(!Array.Exists(labels,Wanted)) yield break;
            var ledger=game.Cells.Ledger;
            var root=game.Trike.Root;
            FuelCell At(CellPlace place,int slot) => ledger.At(place,game.FreightPeer,slot);
            void Take(FuelCell c) { if(!ledger.Take(c.Id,c.Revision,game.FreightPeer)) throw new InvalidOperationException("Take "+c.Place); }
            var spare=At(CellPlace.Dock,1);
            At(CellPlace.Bay,0).Charge=FuelCell.Capacity*.62;
            At(CellPlace.Bay,1).Charge=FuelCell.Capacity*.62;
            At(CellPlace.Dock,0).Charge=FuelCell.Capacity*.34;
            yield return Frames(30);
            Vector3 port=root.TransformPoint(-.18f,.594f,-.02f);
            yield return Shot("cell-bay-fitted",root.TransformPoint(-.78f,.92f,.20f),port,46);
            yield return Shot("cell-bay-side",root.TransformPoint(-1.5f,1.35f,.55f),root.TransformPoint(0,.55f,-.02f),50);
            var dock=game.Hull.Garage.Cells;
            yield return Shot("cell-dock",dock+new Vector3(1.28f,.38f,.47f),dock,48);
            yield return Shot("cell-dock-near",dock+new Vector3(.58f,.2f,.26f),dock,44);

            Take(spare);
            spare.Charge=FuelCell.Capacity*.87;
            var spot=new FuelCell { Place=CellPlace.Deck, Ship=game.FreightPeer, Position=new(.15f,.0982f,-6.1f),
                Rotation=Quaternion.Euler(0,38,0) };
            if(!ledger.SetDown(spare.Id,spare.Revision,game.FreightPeer,spot)) throw new InvalidOperationException("Set down");
            spare=ledger.Find(spare.Id);
            yield return Frames(40);
            var stand=spot.Position;
            yield return Shot("cell",stand+spot.Rotation*new Vector3(.19f,.22f,-.43f),stand,42);
            yield return Shot("cell-back",stand+spot.Rotation*new Vector3(.21f,.20f,.42f),stand,42);

            Take(At(CellPlace.Bay,0));
            yield return Frames(40);
            var held=ledger.Held(game.FreightPeer);
            spot.Position=new(.9f,.0982f,-7.6f);
            ledger.SetDown(held.Id,held.Revision,game.FreightPeer,spot);
            yield return Frames(20);
            yield return Shot("cell-bay-empty",root.TransformPoint(-.78f,.92f,.20f),port,46);
            if(Wanted("cell-gauge"))
            {
                // One bay empty, as the rider's display counts it.
                var service=typeof(CargoTrike).GetMethod("ToggleService",Instance);
                service.Invoke(game.Trike,null);
                yield return Frames(20);
                var screen=root.Find("Steering head/Trike instruments");
                yield return Shot("cell-gauge",screen.position-screen.forward*.36f,screen.position,36);
                service.Invoke(game.Trike,null);
            }
            Take(ledger.Find(held.Id));
            if(Wanted("cell-carry"))
            {
                Board(new(.45f,.05f,-6.0f),310,14);
                yield return Frames(60);
                yield return Hold("cell-carry");
                // Full stride and a hard turn, where the sway is greatest.
                Press(Key.W,Key.LeftShift);
                for(int i=0;i<14;i++) { Face(310+4*i,14); yield return Frames(1); if(i is 6 or 9 or 13) Save("cell-carry-sway"+i); }
                Press();
            }
            if(Wanted("cell-crew"))
            {
                // A crewmate with the same cell, as another pilot sees them.
                var suit=new CrewSuit(game,1);
                var carried=ledger.Held(game.FreightPeer);
                for(int i=0;i<30;i++)
                {
                    suit.Show(new(.35f,.02f,-5.1f+i*.03f),Quaternion.Euler(0,0,0),6,Vector3.forward*.9f,false,false,1f/30);
                    typeof(CrewSuit).GetMethod("Haul",Instance).Invoke(suit,new object[]{carried});
                    yield return Frames(1);
                }
                // The pilot's own gloves travel with the camera.
                var own=game.eyes.GetComponentsInChildren<MeshRenderer>();
                foreach(var part in own) part.enabled=false;
                yield return Shot("cell-crew",new(1.75f,1.35f,-3.6f),new(.45f,.85f,-4.2f),46);
                foreach(var part in own) part.enabled=true;
                suit.Dispose();
            }
            held=ledger.Held(game.FreightPeer);
            ledger.Fit(held.Id,held.Revision,game.FreightPeer,CellPlace.Bay,game.FreightPeer,0);
            yield return Frames(40);
            if(Only.Length>0 && Wanted("cell-probe")) yield return CellProbe(spare);
        }

        // Swap a cell with the real keys, and log every prompt and cue.
        static IEnumerator CellProbe(FuelCell spare)
        {
            var ledger=game.Cells.Ledger;
            void Log(string text) => Debug.Log($"LOOK probe {text} | {game.Prompt} | {string.Join(" ",System.Linq.Enumerable.Select(ledger.All,c=>$"{c.Id}:{c.Place}{c.Slot}:{c.Percent}"))}");
            game.Cells.Cued+=(cue,at)=>Debug.Log($"LOOK cue {cue} at {at:F2} t={Time.time:F2}");
            Vector3 Bay(int i) => game.Trike.Root.TransformPoint(i==0?-.18f:.18f,.594f,-.02f);
            var bay=Bay(0);
            Board(new(-.25f,.05f,bay.z),270,30);
            yield return Frames(10);
            Look(bay);
            yield return Frames(2);
            Log("aim fitted");
            Save("cell-probe-aim");
            yield return Tap(Key.E);
            for(int i=0;i<32;i++) { yield return Frames(1); if(i%3==0) Save("cell-probe-out"+i); }
            for(int i=0;i<30;i++) { yield return Frames(1); if(i is 2 or 6 or 11 or 29) Save("cell-probe-hand"+i); }
            Log("released");
            Board(new(0,.05f,-7.2f),180,52);
            yield return Frames(20);
            Log("aim ramp sill");
            Board(new(-.1f,.05f,-6.3f),180,50);
            yield return Frames(20);
            Log("aim floor");
            yield return Tap(Key.E);
            for(int i=0;i<20;i++) { yield return Frames(1); if(i is 3 or 8 or 12) Save("cell-probe-lower"+i); }
            Log("set down");
            Save("cell-probe-floor");
            Board(new(.9f,.05f,-6.5f),0,0);
            yield return Frames(4);
            for(int i=0;i<3;i++) { Look(ledger.Find(spare.Id).Position); yield return Frames(1); }
            Log("aim spare");
            yield return Tap(Key.E);
            for(int i=0;i<30;i++) { yield return Frames(1); if(i is 2 or 6 or 12) Save("cell-probe-lift"+i); }
            Log("spare in hand");
            Board(new(-.25f,.05f,bay.z),270,30);
            yield return Frames(4);
            Look(bay);
            yield return Frames(2);
            Log("aim empty");
            yield return Tap(Key.E);
            for(int i=0;i<40;i++) { yield return Frames(1); if(i%4==0) Save("cell-probe-in"+i); }
            Log("fitted");
            // Exchange it for a docked cell without setting anything down.
            var third=ledger.At(CellPlace.Dock,game.FreightPeer,0);
            ledger.Take(third.Id,third.Revision,game.FreightPeer);
            yield return Frames(60);
            Log("aim occupied");
            yield return Tap(Key.E);
            for(int i=0;i<90;i++) { yield return Frames(1); if(i%6==0) Save("cell-probe-swap"+i); }
            Log("swapped");
            third=ledger.Held(game.FreightPeer);
            ledger.Fit(third.Id,third.Revision,game.FreightPeer,CellPlace.Dock,game.FreightPeer,0);
            yield return Frames(30);
            Board(new(-1.15f,.05f,game.Hull.Garage.Cells.z),270,20);
            yield return Frames(10);
            Look(game.Hull.Garage.Cells+Vector3.back*.2f);
            yield return Frames(2);
            Log("aim dock 1");
            double before=ledger.At(CellPlace.Dock,game.FreightPeer,0)?.Charge??0;
            yield return Frames(90);
            Log($"docked cell gained {(ledger.At(CellPlace.Dock,game.FreightPeer,0)?.Charge??0)-before:F3} kWh in 3 s");
            Log($"mass {game.Mass.Kilograms:F0} trike {game.Mass.TrikeKg:F0} cells {game.Mass.CellKg:F0}");
        }

        // A dead trike out on open ground and somebody walking back to it.
        static IEnumerator Rescue(Vector3 start,float sunward)
        {
            if(!Wanted("cell-carry-out") && !Wanted("cell-rescue")) yield break;
            Time.captureDeltaTime=1f/30;
            var ledger=game.Cells.Ledger;
            var root=game.Trike.Root;
            var berth=(root.position,root.rotation);
            Place(start,sunward+140);
            yield return Frames(4);
            var ahead=game.transform.forward;
            start-=ahead*4;
            Place(start,sunward+140);
            root.SetPositionAndRotation(Ground(start+ahead*13),Quaternion.LookRotation(Vector3.Cross(Vector3.up,ahead)));
            for(int i=0;i<2;i++) ledger.At(CellPlace.Bay,game.FreightPeer,i).Charge=i*.2;
            Press(Key.W,Key.LeftShift);
            yield return Frames(30);
            var from=game.transform.position;
            yield return Frames(15);
            Debug.Log($"LOOK free pace {2*(game.transform.position-from).magnitude:F2} m/s");
            Press();
            Place(start,sunward+140);
            var spare=ledger.At(CellPlace.Dock,game.FreightPeer,1)??ledger.At(CellPlace.Dock,game.FreightPeer,0);
            ledger.Take(spare.Id,spare.Revision,game.FreightPeer);
            Face(sunward+140,3);
            Press(Key.W,Key.LeftShift);
            yield return Frames(30);
            from=game.transform.position;
            yield return Frames(15);
            Debug.Log($"LOOK carry pace {2*(game.transform.position-from).magnitude:F2} m/s | {game.Prompt}");
            Press(Key.W);
            yield return Frames(5);
            Press();
            yield return Hold("cell-carry-out");
            Place(root.position-ahead*1.15f,sunward+140);
            yield return Frames(3);
            for(int i=0;i<3;i++) { Look(Ground(root.position-ahead*.75f+root.forward*-.9f)); yield return Frames(1); }
            Debug.Log("LOOK aim ground | "+game.Prompt);
            yield return Tap(Key.E);
            yield return Frames(20);
            var down=ledger.Find(spare.Id);
            Debug.Log($"LOOK ground {down.Place} at {down.East:F1},{down.North:F1} height {down.Position.y:F2} | {game.Prompt}");
            Place(start,sunward+140);
            yield return Frames(4);
            var middle=root.position-ahead*.35f;
            yield return Shot("cell-rescue",Ground(root.position-ahead*2.5f-root.forward*.4f)+Vector3.up*1.05f,middle+Vector3.up*.40f-root.forward*.25f,46);
            Place(root.position-ahead*1.15f,sunward+140);
            yield return Frames(3);
            ledger.Take(down.Id,down.Revision,game.FreightPeer);
            yield return Frames(20);
            for(int i=0;i<3;i++) { Look(root.TransformPoint(.18f,.594f,-.02f)); yield return Frames(1); }
            Debug.Log("LOOK aim dead bay | "+game.Prompt);
            root.SetPositionAndRotation(berth.position,berth.rotation);
            down=ledger.Held(game.FreightPeer);
            ledger.Fit(down.Id,down.Revision,game.FreightPeer,CellPlace.Dock,game.FreightPeer,ledger.FreeSlot(game.FreightPeer));
            yield return Frames(20);
        }

        // Land in daylight on each world, walk a stride of ground and look back.
        static IEnumerator Prints()
        {
            double R=OceanWorld.Radius;
            var random=new System.Random(4);
            foreach(int world in new[]{3,1,2,0})
            {
                OceanWorld.World=world;
                int land=0, bare=0, painted=0;
                (double east,double north,float deck,Vector3 up) site=default;
                bool found=false;
                for(int i=0;i<60000 && (land<3000 || !found);i++)
                {
                    double east=(random.NextDouble()-.5)*.6*R, north=(random.NextDouble()-.5)*2*Math.PI*R;
                    if(!OceanWorld.TryLand(east,north,out float deck,out var up) || deck<2) continue;
                    var ground=Habitat.Sample(east,north,deck,up);
                    land++;
                    if(ground.Rock>.55f) painted++;
                    if((float)typeof(Habitat).GetField("Bedrock",Instance).GetValue(ground)>.55f) bare++;
                    if(found || up.y<.996f || ground.Rock>.3f || ground.Grass>.25f ||
                        SolarSystem.Surface(world,east/R,north/R,deck,BinarySystem.Time).Direction.y<.35f) continue;
                    site=(east,north,deck,up);
                    found=true;
                }
                Debug.Log(FormattableString.Invariant($"LOOK prints {OceanWorld.Name(world)} painted rock {100f*painted/land:F0}% of land, bedrock {100f*bare/land:F0}%, site {found}"));
                if(!found) { Debug.LogError("LOOK FAILED no walkable site"); continue; }
                game.Local.ManualEntry(site.east/R,site.north/R,site.deck+3,Vector3.zero);
                typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
                game.StopTurn(Quaternion.identity);
                yield return Frames(20);
                if(!game.GearDown) yield return Tap(Key.L);
                for(int i=0;i<900 && game.Hovering;i++) { if(i==60) Press(Key.C); yield return Frames(1); }
                Press();
                yield return Frames(60);
                var light=game.weather.transform.InverseTransformDirection(-RenderSettings.sun.transform.forward);
                float toward=Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg;
                Place(new Vector3(-15,0,-4),toward+115);
                yield return Frames(20);
                Press(Key.W);
                yield return Frames(80);
                Press();
                yield return Frames(20);
                var body=game.transform;
                var back=body.position-body.forward*1.6f;
                var tracks=game.GetComponent<Footprints>();
                Debug.Log($"LOOK prints {OceanWorld.Name(world)} hovering {game.Hovering} count {(tracks?tracks.Count:0)}");
                string name=OceanWorld.Name(world).ToLowerInvariant();
                string only="prints-"+name;
                yield return Frames(30);
                game.enabled=false;
                var eye=back+body.right*.9f+Vector3.up*1.35f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(Ground(back-body.forward*.8f)-eye));
                game.eyes.fieldOfView=50;
                yield return Frames(75);
                Save(only);
                game.enabled=true;
            }
        }

        struct Lookout { public double Latitude, Angle, Epoch; public float Bearing; }

        // Search the planet for a place and an hour that suit a picture. The
        // sun stands at the asked height, so many degrees to the right of the view.
        // Every view has its own clock and its own luck, so it stays the same
        // whichever others are asked for.
        static Lookout Scout(string label,float low,float high,float aside,Func<double,double,float,bool> suits)
        {
            uint seed=2166136261;
            foreach(char c in label) seed=(seed^c)*16777619;
            var random=new System.Random((int)(seed&0x7fffffff));
            game.weather.Airflow.Seek(SkyClock,0,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            for(int i=0;i<8000000;i++)
            {
                var at=new Lookout { Latitude=(random.NextDouble()-.5)*1.1, Angle=(random.NextDouble()-.5)*2*Math.PI, Epoch=random.NextDouble()*SolarSystem.Period };
                var star=SolarSystem.Surface(OceanWorld.World,at.Latitude,at.Angle,0,at.Epoch);
                if(star.Direction.y<low || star.Direction.y>high || star.Visibility<.99f) continue;
                at.Bearing=Mathf.Atan2(star.Direction.x,star.Direction.z)-aside*Mathf.Deg2Rad;
                if(suits(at.Latitude,at.Angle,at.Bearing)) return at;
            }
            throw new InvalidOperationException("No such view on this planet.");
        }

        const float SkyClock=40800;

        // Whether the view looks so many degrees to the right of the wind aloft,
        // which sets what side a storm turns towards it.
        static bool Leeward(double latitude,double angle,float bearing,float degrees)
        {
            var up=OceanWorld.Point(latitude,angle)/(float)OceanWorld.Radius+Vector3.up;
            var north=new Vector3(0,(float)-Math.Sin(angle),(float)Math.Cos(angle));
            var wind=(Vector3)typeof(Squall).GetMethod("Flow",Static).Invoke(null,new object[]{ OceanWorld.World });
            float lee=Mathf.Atan2(Vector3.Dot(wind,Vector3.Cross(up,north)),Vector3.Dot(wind,north));
            return Mathf.Abs(Mathf.DeltaAngle(lee*Mathf.Rad2Deg+degrees,bearing*Mathf.Rad2Deg))<24;
        }

        static (double latitude,double angle) Along(double latitude,double angle,float bearing,double metres) =>
            (latitude+metres*Math.Sin(bearing)/OceanWorld.Radius,
             angle+metres*Math.Cos(bearing)/(OceanWorld.Radius*Math.Cos(latitude)));

        static float Height(double latitude,double angle) =>
            OceanWorld.Height(latitude*OceanWorld.Radius,angle*OceanWorld.Radius);

        static bool Sees(double latitude,double angle,float bearing,Func<float,bool> ground,params double[] metres)
        {
            foreach(double d in metres)
            {
                var p=Along(latitude,angle,bearing,d);
                if(!ground(Height(p.latitude,p.angle))) return false;
            }
            return true;
        }

        // The forecast around a place, out to so many metres.
        static bool Forecast(double latitude,double angle,float reach,Func<Squall.FrontReading,bool> suits)
        {
            for(int ring=0;ring<=3;ring++)
            for(int i=0;i<(ring==0?1:6);i++)
            {
                var p=Along(latitude,angle,i*Mathf.PI/3+ring,reach*ring/3);
                if(!suits(game.weather.Airflow.Front(p.latitude,p.angle))) return false;
            }
            return true;
        }

        // A test front ends when its ship flies out of it. Let go of
        // the panel and leave its front standing on the horizon.
        static void Raise(Lookout at,WeatherPreset storm,float distance)
        {
            var panel=game.weather.DebugPanel;
            var p=Along(at.Latitude,at.Angle,at.Bearing,distance);
            typeof(WeatherDebug).GetMethod("Follow",Instance).Invoke(panel,new object[]{ new CrewWeather { World=OceanWorld.World, Preset=storm, Start=game.weather.Airflow.Seconds,
                East=p.latitude*OceanWorld.Radius, North=p.angle*OceanWorld.Radius, Direction=Vector2.up } });
            object Read(string name) => typeof(WeatherDebug).GetField(name,Instance).GetValue(panel);
            var site=(Vector3)Read("site");
            Shader.SetGlobalVector("_TestSite",new Vector4(site.x,site.y,site.z,OceanWorld.World+1));
            Shader.SetGlobalVector("_TestFront",(Vector4)Read("profile"));
            typeof(WeatherDebug).GetProperty("Selected").SetValue(panel,WeatherPreset.Live);
        }

        // Stand somewhere else with the clock of the weather still running.
        static IEnumerator Sky(string label,Lookout at,double altitude,float up,float pitch,float fov,float turn=0,
            WeatherPreset storm=WeatherPreset.Live,float distance=0,float speed=0)
        {
            if(!Wanted(label) && label!=sizing) yield break;
            game.enabled=false;
            BinarySystem.Reset(at.Epoch);
            game.Local.ManualEntry(at.Latitude,at.Angle,altitude,Vector3.zero);
            game.weather.Airflow.Seek(SkyClock,(float)altitude,OceanWorld.Point(at.Latitude,at.Angle));
            if(storm!=WeatherPreset.Live) Raise(at,storm,distance);
            float heading=at.Bearing+turn*Mathf.Deg2Rad, rise=pitch*Mathf.Deg2Rad;
            var forward=new Vector3(Mathf.Sin(heading)*Mathf.Cos(rise),Mathf.Sin(rise),Mathf.Cos(heading)*Mathf.Cos(rise));
            var level=Quaternion.Inverse(game.Rotation);
            var ahead=new Vector3(Mathf.Sin(heading),0,Mathf.Cos(heading))*(up<20 ? 45 : 0);
            game.eyes.transform.SetPositionAndRotation(level*(ahead+Vector3.up*up),level*Quaternion.LookRotation(forward));
            game.eyes.fieldOfView=fov;
            for(int i=0;i<90;i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
            var air=game.weather.Airflow;
            Debug.Log(FormattableString.Invariant($"LOOK {label} at {at.Latitude:F4},{at.Angle:F4} ground {Height(at.Latitude,at.Angle):F1} sun {SolarSystem.Observe(game).Direction} seconds {air.Seconds:F0} bearing {at.Bearing*Mathf.Rad2Deg:F0} storm {air.Storm:F2} cover {air.Coverage:F2} rain {air.Rain:F2} base {air.CloudBase:F0} top {air.CloudTop:F0}"));
            if(speed>0)
            {
                // Fly on at so many metres a second and take the picture under way.
                for(int i=0;i<80;i++)
                {
                    var p=Along(at.Latitude,at.Angle,heading,speed*i/60);
                    game.Local.ManualEntry(p.latitude,p.angle,altitude,Vector3.zero);
                    game.weather.Simulate(game,1f/60);
                    yield return Frames(1);
                }
                Save(label);
                Debug.Log($"LOOK {label} at {speed} m/s");
                yield break;
            }
            Agree(label);
            yield return Hold(label);
            if(label=="storm-sea")
            {
                // The image has to survive a jump aside and an ordinary turn.
                var beside=Along(at.Latitude,at.Angle,heading+Mathf.PI/2,60);
                game.Local.ManualEntry(beside.latitude,beside.angle,altitude,Vector3.zero);
                game.weather.Simulate(game,1f/60);
                yield return Frames(2);
                Save("storm-sea-step");
                for(int i=0;i<30;i++)
                {
                    game.eyes.transform.rotation=Quaternion.AngleAxis(1.2f,level*Vector3.up)*game.eyes.transform.rotation;
                    yield return Frames(1);
                }
                Save("storm-sea-turn");
            }
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_SHARED")=="0") yield return Cost(label);
        }

        // The same frame with and without its clouds, in turns, so the clock of
        // the GPU drifts under both alike. The weather pages are kept turning.
        static IEnumerator Cost(string label)
        {
            var clouds=typeof(Weather).GetField("clouds",Instance).GetValue(game.weather);
            var turn=clouds.GetType().GetMethod("Simulate");
            var air=new object[]{ game.weather.Airflow };
            var times=new[]{ new System.Collections.Generic.List<double>(),new System.Collections.Generic.List<double>() };
            var timing=new FrameTiming[1];
            var passes=new[]{ UnityEngine.Profiling.Recorder.Get("Cloud march"),UnityEngine.Profiling.Recorder.Get("Cloud gather") };
            var spent=new double[2];
            int read=0;
            foreach(var pass in passes) pass.enabled=true;
            for(int round=0;round<16;round++)
            {
                bool on=round%2==0;
                for(int i=0;i<40;i++)
                {
                    turn.Invoke(clouds,air);
                    if(!on) Shader.SetGlobalVector("_CloudSpan",Vector4.zero);
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(i>15 && FrameTimingManager.GetLatestTimings(1,timing)>0) times[on ? 0 : 1].Add(timing[0].gpuFrameTime);
                    if(!on || i<=15 || passes[0].gpuElapsedNanoseconds<=0) continue;
                    for(int k=0;k<2;k++) spent[k]+=passes[k].gpuElapsedNanoseconds*1e-6;
                    read++;
                }
            }
            foreach(var list in times) list.Sort();
            double Part(int k,double share) => times[k][(int)(times[k].Count*share)];
            Debug.Log(FormattableString.Invariant($"LOOK {label} clouds cost median {Part(0,.5)-Part(1,.5):F2} ms, tenth {Part(0,.1)-Part(1,.1):F2} ms, of {Part(0,.5):F2} ms, march {spent[0]/Math.Max(1,read):F2} ms and gather {spent[1]/Math.Max(1,read):F2} ms over {read} frames"));
            foreach(var pass in passes) pass.enabled=false;
        }

        // The clouds are drawn from a map that the GPU fills. Compare it with the
        // forecast, so that rain keeps falling out of cloud and gaps stay dry.
        static void Agree(string label)
        {
            if(!OceanWorld.HasAir(OceanWorld.World)) return;
            var map=(RenderTexture)Shader.GetGlobalTexture("_CloudMap");
            var request=AsyncGPUReadback.Request(map,0,0,map.width,0,map.height,0,1);
            request.WaitForCompletion();
            var texels=request.GetData<Unity.Mathematics.half4>();
            Vector3 centre=Shader.GetGlobalVector("_CloudCentre"), east=Shader.GetGlobalVector("_CloudEast"), north=Shader.GetGlobalVector("_CloudNorth");
            float span=Shader.GetGlobalVector("_CloudSpan").x, cover=0, storm=0;
            var up=(centre/(float)OceanWorld.Radius+Vector3.up).normalized;
            int n=0;
            for(int y=8;y<map.height;y+=21)
            for(int x=8;x<map.width;x+=21,n++)
            {
                float a=((x+.5f)/map.width*2-1)*span, b=((y+.5f)/map.height*2-1)*span;
                var normal=(up+(east*a+north*b)/(float)OceanWorld.Radius).normalized;
                var front=game.weather.Airflow.Front(Math.Asin(normal.x),Math.Atan2(normal.z,normal.y));
                var texel=texels[y*map.width+x];
                cover+=Mathf.Abs(Mathf.SmoothStep(0,1,Mathf.InverseLerp(.36f,.66f,texel.x))-front.Coverage);
                storm+=Mathf.Abs(texel.y-front.Storm);
            }
            Debug.Log(FormattableString.Invariant($"LOOK {label} map and forecast differ by {cover/n:F4} in cover and {storm/n:F4} in storm over {n} places"));
            if(cover/n>.03f || storm/n>.01f) Debug.LogError("LOOK The drawn weather is not the forecast.");
        }

        static IEnumerator Skies()
        {
            const float Clear=.44f;
            bool Quiet(double a,double b,float reach) => Forecast(a,b,reach,f=>f.Storm<Clear);
            bool Level(double a,double b) => Mathf.Abs(Height(a+2e-5,b)-Height(a-2e-5,b))<4 && Mathf.Abs(Height(a,b+2e-5)-Height(a,b-2e-5))<4;
            bool OpenSea(double a,double b,float bearing) => Leeward(a,b,bearing,115) &&
                Sees(a,b,bearing,h=>h<0,0,45,260,700,2000,4000,7000,11000,16000) &&
                Forecast(a,b,45000,f=>f.Storm<.30f);
            if(Wanted("storm-sea"))
            {
                var at=Scout("storm-sea",.45f,.62f,105,OpenSea);
                yield return Sky("storm-sea",at,3,9,11,44,0,WeatherPreset.Squall,34000);
            }
            if(Wanted("storm-dusk"))
            {
                var at=Scout("storm-dusk",.075f,.12f,105,OpenSea);
                yield return Sky("storm-dusk",at,3,19,11,44,0,WeatherPreset.Downburst,34000);
            }
            if(Wanted("storm-front"))
            {
                var at=Scout("storm-front",.35f,.7f,95,(a,b,c)=>Leeward(a,b,c,180) && Height(a,b) is >4 and <40 && Level(a,b) && Sees(a,b,c,h=>h>1,200,700,2000) && Quiet(a,b,40000));
                yield return Sky("storm-front",at,Height(at.Latitude,at.Angle)+3,9,14,62,0,WeatherPreset.Squall,16500);
            }
            if(Wanted("fair-cumulus"))
            {
                var at=Scout("fair-cumulus",.45f,.75f,120,(a,b,c)=>Height(a,b) is >1 and <60 && Level(a,b) && Forecast(a,b,18000,f=>f.Storm is >.04f and <.40f));
                yield return Sky("fair-cumulus",at,Height(at.Latitude,at.Angle)+3,14,15,62);
            }
            if(Wanted("overcast"))
            {
                var at=Scout("overcast",.4f,.75f,60,(a,b,c)=>Height(a,b)>3 && Level(a,b) && Sees(a,b,c,h=>h>1,200,700) && Forecast(a,b,6000,f=>f.Storm is >.34f and <.72f));
                yield return Sky("overcast",at,Height(at.Latitude,at.Angle)+3,16,18,62);
            }
            if(Wanted("above-clouds"))
            {
                var at=Scout("above-clouds",.25f,.42f,75,(a,b,c)=>Forecast(a,b,16000,f=>f.Storm is >.10f and <.50f));
                yield return Sky("above-clouds",at,4300,30,-7,58);
            }
            if(Wanted("in-cloud") || Wanted("cloud-flight"))
            {
                var at=Scout("in-cloud",.25f,.5f,75,(a,b,c)=>Forecast(a,b,9000,f=>f.Storm is >.18f and <.50f) && game.weather.Airflow.Front(a,b).Coverage>.9f);
                float deck=game.weather.Airflow.Front(at.Latitude,at.Angle).CloudBase;
                yield return Sky("in-cloud",at,deck+260,30,4,58);
                yield return Sky("cloud-flight",at,deck+900,30,-3,58,0,WeatherPreset.Live,0,1100);
            }
            if(Wanted("orbit-clouds"))
            {
                var at=Scout("orbit-clouds",.35f,.6f,70,(a,b,c)=>Quiet(a,b,50000));
                yield return Sky("orbit-clouds",at,170000,30,-24,58);
            }
        }

        // The mirrored dome from both sides, into the light, beside the ship,
        // and the chest at the bottom of the wearer's own view.
        static IEnumerator Bubble(Vector3 start,Vector3 light,float sunward)
        {
            var body=game.transform;
            if(Wanted("helmet-front") || Wanted("helmet-side") || Wanted("helmet-sun"))
            {
                Place(start,sunward+38);
                yield return Frames(40);
                var head=body.position+Vector3.up*1.56f;
                yield return Shot("helmet-front",head+body.forward*1.02f-body.right*.12f+Vector3.up*.10f,head-Vector3.up*.02f,30,true);
                yield return Shot("helmet-side",head+body.right*1.0f+body.forward*.16f+Vector3.up*.02f,head-Vector3.up*.04f,30,true);
                // Stand where the highlight falls on the upper brow.
                var level=new Vector3(light.x,0,light.z).normalized;
                yield return Shot("helmet-sun",head+(level*.62f+body.forward*.5f).normalized*.72f+Vector3.up*.16f,head+Vector3.up*.03f,30,true);
                Helmet(false);
            }
            if(Wanted("helmet-ship"))
            {
                // Face the hull from a few metres off, and look over its shoulder.
                var away=new Vector3(Mathf.Sign(start.x),0,0);
                Place(new Vector3(start.x*.62f,0,-1),away.x>0?-90:90);
                yield return Frames(40);
                var head=body.position+Vector3.up*1.56f;
                yield return Shot("helmet-ship",head-away*.98f+Vector3.forward*.52f+Vector3.up*.05f,head-Vector3.up*.03f,30,true);
                Helmet(false);
            }
            if(Wanted("helmet-cost"))
            {
                // Alternate frames with one face each and frames with none, so
                // drift in the load on the machine cancels out. A large picture
                // first keeps the GPU busy while the face is encoded. Without
                // it the idle gap between the two would be counted as work.
                Place(start,sunward+38);
                yield return Frames(40);
                game.enabled=false;
                Helmet(true);
                var chest=body.position+Vector3.up*1.18f;
                var eye=chest+body.forward*2.05f-body.right*.7f+Vector3.up*.2f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(chest-eye));
                game.eyes.fieldOfView=48;
                var mirror=game.GetComponent("HelmetMirror");
                var due=mirror.GetType().GetField("due",Instance);
                var drawn=mirror.GetType().GetProperty("Drawn",Instance);
                yield return Frames(60);
                int faces=(int)drawn.GetValue(mirror);
                double began=Time.realtimeSinceStartupAsDouble;
                yield return Frames(300);
                double rate=((int)drawn.GetValue(mirror)-faces)/(Time.realtimeSinceStartupAsDouble-began);
                var ballast=new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest
                    {destination=new RenderTexture(2880,1620,24,RenderTextureFormat.RGB111110Float)};
                var gpu=new System.Collections.Generic.List<double>[]{new(),new()};
                var cpu=new System.Collections.Generic.List<double>[]{new(),new()};
                var timing=new FrameTiming[1];
                for(int round=0;round<30;round++)
                for(int i=0;i<30;i++)
                {
                    due.SetValue(mirror,round%2==0?-100f:1f);
                    RenderPipeline.SubmitRenderRequest(game.eyes,ballast);
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(i<8 || FrameTimingManager.GetLatestTimings(1,timing)==0) continue;
                    gpu[round%2].Add(timing[0].gpuFrameTime);
                    cpu[round%2].Add(timing[0].cpuMainThreadFrameTime);
                }
                static double Middle(System.Collections.Generic.List<double> list)
                {
                    list.Sort();
                    return list.GetRange(list.Count/10,list.Count*7/10).Average();
                }
                double face=Middle(gpu[1])-Middle(gpu[0]), main=Middle(cpu[1])-Middle(cpu[0]);
                Debug.Log(FormattableString.Invariant($"LOOK helmet-cost face gpu {face:F2} cpu {main:F2} ms over {Middle(gpu[0]):F1}, {rate:F1} faces a second, {face*rate/60:F2} ms a frame at 60 fps"));
                ballast.destination.Release();
                UnityEngine.Object.Destroy(ballast.destination);
                game.enabled=true;
                Helmet(false);
            }
            if(Wanted("helmet-look-down"))
            {
                Place(start,sunward+75);
                Face(sunward+75,72);
                yield return Frames(120);
                yield return Exhale("helmet-look-down");
                Face(sunward+75,0);
            }
        }

        // One walking adult of a species, lit from the front, close up and
        // from behind. The herd that streams in depends on the world.
        static IEnumerator Specimen(int species,Vector3 spot,Vector3 light)
        {
            var pose=new FaunaContact{Species=species,Id=7,Scale=1,Speed=1.1f,Phase=1.1f,Alarm=.2f,
                Travel=Vector2.up,Normal=Vector3.up};
            string name=pose.Name.ToLowerInvariant();
            if(!Array.Exists(new[]{"","-near","-face","-feet","-backlit"},v=>Wanted(name+v))) yield break;
            pose.Position=Ground(spot);
            var flank=new Vector3(light.x,0,light.z).normalized;
            pose.Forward=Quaternion.Euler(0,70,0)*flank;
            var build=FaunaModels.Build(species);
            int feet=2*build.Feet.Length;
            var facing=Quaternion.LookRotation(pose.Forward);
            for(int i=0;i<feet;i++)
            {
                var sole=FaunaModels.Foot(pose,i);
                float rise=Mathf.Clamp(Ground(pose.Position+facing*new Vector3(sole.x,0,sole.z)).y-pose.Position.y,-.16f,.16f);
                if(i<4) pose.Soles[i]=rise; else pose.RearSoles[i-4]=rise;
            }
            var models=new FaunaModels();
            IEnumerator Stand()
            {
                while(true)
                {
                    models.Draw(pose,true,1.7f);
                    models.Flush();
                    yield return null;
                }
            }
            var stand=game.StartCoroutine(Stand());
            // Frame the body by its ribs and the face by its skull.
            Vector3 chest=build.Chest,skull=build.Head;
            var middle=pose.Position+Vector3.up*(.35f+.42f*chest.y);
            float back=species is 2 or 3?1.22f:1;
            yield return Shot(name,middle+(flank*2.9f+pose.Forward*1.5f+Vector3.up*.75f)*back,middle+Vector3.up*(species==2?.35f:0),50);
            yield return Shot(name+"-near",middle+flank*.95f+pose.Forward*1.9f+Vector3.up*(skull.y-.55f),pose.Position+pose.Forward*(skull.z*.62f)+Vector3.up*skull.y*.86f,46);
            var toHead=pose.Position+pose.Forward*(skull.z+.04f)+Vector3.up*(skull.y-.02f);
            yield return Shot(name+"-face",toHead+flank*.66f+pose.Forward*.54f+Vector3.up*.10f,toHead,38);
            yield return Shot(name+"-feet",pose.Position+flank*.95f+pose.Forward*1.15f+Vector3.up*.42f,pose.Position+pose.Forward*.45f+Vector3.up*.16f,40);
            yield return Shot(name+"-backlit",middle-flank*2.6f+pose.Forward*1.6f+Vector3.up*.3f,middle+Vector3.up*.2f,50);
            game.StopCoroutine(stand);
            models.Dispose();
        }

        // One sculpted animal run through a motion in front of a still camera.
        // Saves ten frames, label-0 to label-9, and measures how far each loaded
        // hoof strays from where it landed.
        static IEnumerator Motion(int species,string label,Vector3 spot,Vector3 light,float span,Func<float,FaunaContact,FaunaContact> direct,float lead=2.4f)
        {
            if(species>0) label=FaunaModels.Build(species).Name.ToLowerInvariant()+"-"+label;
            if(!Wanted(label)) yield break;
            const float step=1f/60;
            var build=FaunaModels.Build(species);
            var flank=new Vector3(light.x,0,light.z).normalized;
            var along=Quaternion.Euler(0,90,0)*flank;
            var middle=Ground(spot);
            var models=new FaunaModels();
            var pose=new FaunaContact{Species=species,Id=7,Scale=1,Normal=Vector3.up,Up=Vector3.up,Travel=Vector2.up,Forward=along,Position=middle};
            float clock=20;
            var probe=direct(0,pose);
            pose.Position=middle-along*(probe.Speed*(lead+span*.5f));
            game.enabled=false;
            Time.timeScale=1;
            int feet=2*build.Feet.Length;
            string[] names=feet==6?new[]{"frontHoofL","frontHoofR","middleHoofL","middleHoofR","rearHoofL","rearHoofR"}:
                new[]{"frontHoofL","frontHoofR","rearHoofL","rearHoofR"};
            var anchors=new Vector3[6];
            var down=new bool[6];
            float slip=0,worst=0;
            var lips=Vector3.zero;
            int total=Mathf.CeilToInt((lead+span)/step),saved=0;
            for(int k=0;k<total;k++)
            {
                float t=k*step-lead;
                float pace=pose.Speed;
                pose=direct(t,pose);
                bool steady=pose.Speed==pace;
                pose.Forward=Quaternion.Euler(0,pose.TurnRate*step*Mathf.Rad2Deg,0)*pose.Forward;
                pose.Position+=pose.Forward*pose.Speed*step;
                pose.Position.y=Ground(pose.Position).y;
                pose.AdvanceStride(step);
                clock+=step;
                var facing=Quaternion.LookRotation(pose.Forward);
                for(int i=0;i<feet;i++)
                {
                    var spotted=FaunaModels.Foot(pose,i);
                    float sole=Mathf.Clamp(Ground(pose.Position+facing*new Vector3(spotted.x,0,spotted.z)).y-pose.Position.y,-.16f,.16f);
                    if(i<4) pose.Soles[i]=sole; else pose.RearSoles[i-4]=sole;
                }
                models.Draw(pose,true,clock);
                models.Flush();
                if(t>=0 && !pose.Dead && pose.Rest==0)
                {
                    var rig=((FaunaRig[])typeof(FaunaModels).GetField("rigs",Instance).GetValue(models))[species];
                    var minds=rig.GetType().GetField("minds",Instance).GetValue(rig);
                    var mind=minds.GetType().GetProperty("Item").GetValue(minds,new object[]{7u});
                    var posed=mind.GetType().GetMethod("Posed",Instance);
                    for(int i=0;i<feet;i++)
                    {
                        var toe=FaunaModels.Foot(species,i)+Vector3.forward*.05f;
                        var hoof=pose.Position+facing*(Vector3)posed.Invoke(mind,new object[]{names[i],toe});
                        // Only the field locks a foot through a change of speed.
                        bool loaded=FaunaModels.Stance(pose,i)>.995f && pose.Speed>.01f && steady;
                        if(loaded && !down[i]) anchors[i]=hoof;
                        if(loaded) slip=Mathf.Max(slip,Vector2.Distance(new(hoof.x,hoof.z),new(anchors[i].x,anchors[i].z)));
                        down[i]=loaded;
                    }
                    foreach(var bone in rig.Skeleton)
                    {
                        if(bone.Name!="muzzle") continue;
                        var tip=bone.Pivot+build.Lip;
                        lips=(Vector3)posed.Invoke(mind,new object[]{"muzzle",tip});
                    }
                    worst=Mathf.Max(worst,(float)mind.GetType().GetField("excess",Instance).GetValue(mind));
                }
                game.eyes.transform.SetPositionAndRotation(middle+(flank*4.6f+Vector3.up*1.15f)*(species==2?1.2f:1),Quaternion.LookRotation(-flank*4.6f-Vector3.up*(species==2?.16f:.38f)));
                game.eyes.fieldOfView=40;
                yield return Frames(1);
                if(t>=span*saved/10 && saved<10) Save(label+"-"+saved++);
            }
            Debug.Log(FormattableString.Invariant($"LOOK {label} slip={slip*1000:F1} mm, overreach={worst*1000:F1} mm, lips {lips.y:F2} up {lips.z:F2} ahead"));
            models.Dispose();
            game.enabled=true;
        }

        // Walk up to the live herd and follow every visible hoof through the
        // calm, the alarm and the run. The field locks feet to terrain here.
        static IEnumerator HerdFeet()
        {
            if(!Wanted("herd")) yield break;
            var field=game.Fauna;
            var models=typeof(FaunaField).GetField("models",Instance).GetValue(field);
            var type=models.GetType();
            var stance=type.GetMethod("Stance",Static);
            var foot=type.GetMethod("Foot",new[]{typeof(int),typeof(int)});
            var rig=((Array)type.GetField("rigs",Instance).GetValue(models)).GetValue(0);
            var minds=(IDictionary)rig.GetType().GetField("minds",Instance).GetValue(rig);
            FaunaContact target=default;
            float best=float.MaxValue;
            for(int i=0;i<field.Count;i++)
            {
                float d=(field[i].Position-game.transform.position).sqrMagnitude;
                if(field[i].Species==0 && d<best) { best=d; target=field[i]; }
            }
            Place(target.Position+new Vector3(17,0,0),-90);
            var held=new System.Collections.Generic.Dictionary<(uint,int),Vector3>();
            var slips=new System.Collections.Generic.List<float>();
            float fastest=0,reach=0;
            string[] names={"frontHoofL","frontHoofR","middleHoofL","middleHoofR","rearHoofL","rearHoofR"};
            for(int k=0;k<900;k++)
            {
                if(k==300) Press(Key.W);
                if(k==520) Press();
                yield return Frames(1);
                if(k<60) continue;
                if(k%90==0) Save("herd-"+k/90);
                for(int i=0;i<field.Count;i++)
                {
                    var p=field[i];
                    if(p.Species!=0 || !minds.Contains(p.Id)) continue;
                    var mind=minds[p.Id];
                    if((float)mind.GetType().GetProperty("Seconds",Instance).GetValue(mind)<Time.time-.001f)
                    {
                        for(int j=0;j<6;j++) held.Remove((p.Id,j));
                        continue;
                    }
                    fastest=Mathf.Max(fastest,p.Speed);
                    reach=Mathf.Max(reach,(float)mind.GetType().GetField("excess",Instance).GetValue(mind));
                    var facing=Quaternion.LookRotation(Vector3.ProjectOnPlane(p.Forward,p.Normal),p.Normal);
                    for(int j=0;j<6;j++)
                    {
                        var toe=(Vector3)foot.Invoke(null,new object[]{0,j})+Vector3.forward*.05f;
                        var hoof=p.Position+facing*(p.Scale*(Vector3)mind.GetType().GetMethod("Posed",Instance).Invoke(mind,new object[]{names[j],toe}));
                        // A corrective step lifts the hoof. Only contact counts as a slide.
                        bool lifted=held.TryGetValue((p.Id,j),out var last) && Mathf.Abs(hoof.y-last.y)>.012f;
                        if((float)stance.Invoke(null,new object[]{p,j})>.96f && p.Rest<.02f && !lifted)
                        {
                            if(!held.TryGetValue((p.Id,j),out var at)) held[(p.Id,j)]=hoof;
                            else slips.Add(Vector3.Distance(at,hoof));
                        }
                        else held.Remove((p.Id,j));
                    }
                }
            }
            slips.Sort();
            float At(float q)=>slips.Count==0?0:slips[(int)((slips.Count-1)*q)]*1000;
            Debug.Log(FormattableString.Invariant($"LOOK herd {slips.Count} loaded samples, slip median {At(.5f):F1} p95 {At(.95f):F1} p99 {At(.99f):F1} max {At(1):F1} mm, fastest {fastest:F1} m/s, overreach {reach*1000:F0} mm"));
        }

        // Processor and graphics cost of a full herd in view at mixed distances.
        // The quickest frame is the one that other work on the machine disturbed least.
        static IEnumerator HerdCost(int kind,Vector3 spot,Vector3 light)
        {
            string label=kind==0?"cost":FaunaModels.Build(kind).Name.ToLowerInvariant()+"-cost";
            if(!Wanted(label)) yield break;
            var ground=Ground(spot);
            var away=-new Vector3(light.x,0,light.z).normalized;
            var across=Vector3.Cross(Vector3.up,away);
            game.enabled=false;
            Time.timeScale=1;
            game.eyes.transform.SetPositionAndRotation(ground+Vector3.up*1.6f,Quaternion.LookRotation(away+Vector3.down*.1f));
            game.eyes.fieldOfView=60;
            var models=new FaunaModels();
            models.Look(game.eyes);
            var herd=new FaunaContact[24];
            for(int i=0;i<herd.Length;i++)
            {
                var at=ground+away*(4+1.6f*i)+across*((i%4-1.5f)*(1.5f+.12f*i));
                at.y=ground.y;
                herd[i]=new FaunaContact{Species=i>=22?FaunaPopulation.Riftstalker:kind,Id=(uint)i+1,Scale=1,Speed=1.2f+i%3*1.4f,Phase=i,
                    Normal=Vector3.up,Travel=Vector2.up,Forward=Quaternion.Euler(0,i*47,0)*Vector3.forward,Position=at};
            }
            var timing=new FrameTiming[1];
            foreach(int count in new[]{0,24,0,24})
            {
                double gpu=0,cpu=0,least=double.MaxValue,quick=double.MaxValue; int n=0;
                var watch=new Stopwatch();
                for(int k=0;k<150;k++)
                {
                    watch.Restart();
                    for(int i=0;i<count;i++) models.Draw(in herd[i],i<8,30+k/60f);
                    models.Flush();
                    double spent=watch.Elapsed.TotalMilliseconds;
                    if(k>=50) (cpu,quick)=(cpu+spent,Math.Min(quick,spent));
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(k<50 || FrameTimingManager.GetLatestTimings(1,timing)==0 || !(timing[0].gpuFrameTime>0)) continue;
                    (gpu,least)=(gpu+timing[0].gpuFrameTime,Math.Min(least,timing[0].gpuFrameTime));
                    n++;
                }
                if(count>0) Save(label);
                Debug.Log(FormattableString.Invariant($"LOOK {label} {count} animals posed in {cpu/100:F2} ms, least {quick:F2}, frame gpu={gpu/Math.Max(1,n):F2} ms, least {least:F2}"));
            }
            models.Dispose();
            game.enabled=true;
        }

        static IEnumerator Motions(Vector3 spot,Vector3 light)
        {
            var moves=new[]{"walk","trot","bound","turn","graze","idle","rest","start","fall","stalk","pounce"};
            string Of(int species)=>species==0?"":FaunaModels.Build(species).Name.ToLowerInvariant()+"-";
            if(!Array.Exists(new[]{0,1,2,3,4},s=>Array.Exists(moves,m=>Wanted(Of(s)+m)))) yield break;
            // Keep the hoof reference plane above the parked hull and its surrounding plants.
            var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.position=spot=Ground(spot)+Vector3.up*7;
            floor.transform.localScale=Vector3.one*2;
            var ruled=new Texture2D(256,256);
            for(int x=0;x<256;x++) for(int y=0;y<256;y++)
                ruled.SetPixel(x,y,Color.white*(x<4 || y<4?.12f:((x>>7)+(y>>7)&1)==0?.34f:.40f)+Color.black);
            ruled.Apply();
            var paint=new Material(Shader.Find("Universal Render Pipeline/Lit")){mainTexture=ruled,mainTextureScale=Vector2.one*20};
            paint.SetFloat("_Smoothness",.1f);
            floor.GetComponent<Renderer>().sharedMaterial=paint;
            Physics.SyncTransforms();
            static FaunaContact Go(FaunaContact p,float speed,float turn=0) { p.Speed=speed; p.TurnRate=turn; return p; }
            foreach(int kind in new[]{0,1,2,3,4})
            {
                bool hunter=kind==4;
                yield return Motion(kind,"walk",spot,light,1.2f,(t,p)=>Go(p,1.15f));
                yield return Motion(kind,"trot",spot,light,.62f,(t,p)=>Go(p,2.3f));
                yield return Motion(kind,"bound",spot,light,.50f,(t,p)=>{ p.Alarm=1; p.Running=true; return Go(p,hunter?7.2f:4.2f); });
                yield return Motion(kind,"turn",spot,light,2,(t,p)=>Go(p,.9f,.95f),1.6f);
                yield return Motion(kind,"graze",spot,light,2.4f,(t,p)=>{ p.Graze=Mathf.Clamp01((t+2)*1.4f); p.Feeding=true; return p; },4);
                yield return Motion(kind,"idle",spot,light,9,(t,p)=>p,1);
                yield return Motion(kind,"rest",spot,light,4.4f,(t,p)=>{
                    p.Rest=Mathf.SmoothStep(0,1,t<2.6f?t/2.4f:1-(t-2.8f)/1.5f); return p; },1);
                yield return Motion(kind,"start",spot,light,1.5f,(t,p)=>{
                    p.Vigilance=hunter?0:Mathf.Clamp01((t-.1f)*4.2f); p.Attention=.8f; p.Alarm=Mathf.Clamp01((t-.6f)*4);
                    return Go(p,Mathf.Clamp((t-.75f)*7.2f,0,4.2f)); },1);
                yield return Motion(kind,"fall",spot,light,1.4f,(t,p)=>{
                    if(t<.1f) return p;
                    p.Dead=true; p.DeathTime=t-.1f; p.Impact=new Vector2(3,0); p.Clearance=float.PositiveInfinity; return p; },1);
                if(!hunter) continue;
                yield return Motion(kind,"stalk",spot,light,1.7f,(t,p)=>{ p.Vigilance=Mathf.Clamp01((t+2.2f)*2.5f); return Go(p,1.35f); });
                // The last strides of a chase, then one leap as the field times it.
                yield return Motion(kind,"pounce",spot,light,1.1f,(t,p)=>{
                    p.Alarm=1; p.Running=true; p.Pounce=t is >.25f and <.83f?Mathf.Sin(Mathf.PI*(t-.25f)/.58f):0; return Go(p,t<.83f?6.2f:Mathf.Max(0,6.2f-(t-.83f)*18)); },1);
            }
            // Later views can query ground before deferred destruction runs.
            floor.SetActive(false);
            UnityEngine.Object.Destroy(floor);
        }

        // The landing struts under load. Each run drives the real flight loop
        // and logs the pose with the shoe travel that the drawn legs reached.
        static readonly string[] gearViews={"gear-land","gear-tilt","gear-lift","gear-corner","gear-rate","gear-limit","gear-cargo","gear-rest","gear-world","gear-remote","gear-stroke","gear-edge","gear-release","gear-drive","gear-wreck","gear-rough","gear-ramp","gear-cost"};
        static void Set(object o,string name,object value)
        {
            if(o.GetType().GetField(name,Instance) is FieldInfo f) f.SetValue(o,value);
            else o.GetType().GetProperty(name,Instance).SetValue(o,value);
        }

        static LandingGear Legs => game.damage.skin.GetComponent<LandingGear>();
        static float Travel(int i) => (float)Get(((Array)Get(Legs,"legs")).GetValue(i),"travel");
        static double groundEast,groundNorth;
        static float deck;

        static void Drop(float above,float sink,Quaternion tilt,bool engine)
        {
            OceanWorld.TryLand(groundEast,groundNorth,out deck,out _);
            game.Local.ManualEntry(groundEast/OceanWorld.Radius,groundNorth/OceanWorld.Radius,deck+above,new Vector3(0,-sink,0));
            game.StopTurn(tilt);
            game.damage.Service();
            Set(game,"GearDown",true);
            Set(game,"EngineOn",engine);
            Set(game,"EngineSpool",engine?1f:0f);
            Set(game,"ThrustCut",false);
            Set(game,"Holding",false);
            // Bring the ground to the new pose before the first contact query.
            game.weather.Simulate(game,1e-4f);
            Physics.SyncTransforms();
        }

        // Signed gap from the lowest drawn vertex of each shoe to the ground.
        static float Gap(int i)
        {
            var shoe=Legs.Parts(i)[Kestrel.Active?0:4];
            var m=shoe.localToWorldMatrix;
            float gap=float.PositiveInfinity;
            var mesh=ShipDetail.PhysicalMesh(shoe.GetComponent<MeshFilter>());
            var points=mesh.vertices;
            // The original hull keeps its model axes, with Z up.
            float sole=float.PositiveInfinity;
            foreach(var point in points) sole=Mathf.Min(sole,shoe.TransformVector(point).y);
            sole+=.004f;
            foreach(var point in points)
            {
                if(shoe.TransformVector(point).y>sole) continue;
                var p=m.MultiplyPoint3x4(point);
                foreach(var hit in Physics.RaycastAll(p+Vector3.up,Vector3.down,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(hit.collider is MeshCollider) gap=Mathf.Min(gap,hit.distance-1);
            }
            return gap;
        }

        static void Log(string label,float t,bool gaps=false)
        {
            var f=game.Local;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            string line=FormattableString.Invariant($"LOOK {label} t={t:F3} deck={f.Position.y-deck:F4} vy={f.Velocity.y:F3} load={Get(f,"StrutLoad")??0f:F2} mm={Travel(0)*1000:F0},{Travel(1)*1000:F0},{Travel(2)*1000:F0},{Travel(3)*1000:F0} pitch={Mathf.DeltaAngle(0,game.Attitude.y):F2} bank={game.Bank:F2} air={(f.Active?1:0)} seat={Get(f,"Seated")}");
            if(gaps) line+=FormattableString.Invariant($" gap={Gap(0)*1000:F0},{Gap(1)*1000:F0},{Gap(2)*1000:F0},{Gap(3)*1000:F0}");
            Debug.Log(line);
        }

        static bool Touching => (bool?)Get(game.Local,"Sprung")??!game.Local.Active;

        // Fly with the given keys, by seconds since first contact. Report the
        // largest rise or drop that the vertical speed does not explain. The
        // deck is the world origin, so the crew would see it as a jolt.
        static IEnumerator Fly(string label,float seconds,Func<float,Key[]> hands,float every=1)
        {
            float touched=-1,jolt=0,at=0,next=0,slide=0;
            bool tumbled=false;
            float dt=Time.captureDeltaTime;
            for(float t=0;t<seconds;t+=dt)
            {
                Press(hands(touched<0?-1:t-touched));
                float y=game.Local.Position.y,v=game.Local.Velocity.y;
                yield return Frames(1);
                if(touched<0 && Touching) touched=t;
                float step=Mathf.Abs(game.Local.Position.y-y-.5f*(v+game.Local.Velocity.y)*dt);
                if(step>jolt) { jolt=step; at=t; }
                tumbled|=game.Local.Tumbling;
                if(touched>=0) slide=Mathf.Max(slide,new Vector2(game.Local.Velocity.x,game.Local.Velocity.z).magnitude);
                if(t>=next) { Log(label,t); next+=every; }
            }
            Press();
            Debug.Log(FormattableString.Invariant($"LOOK {label} RESULT jolt={jolt*1000:F1} mm at {at:F2} s, fastest slide={slide:F2} m/s, tumbled={tumbled} landed={!game.Hovering} hatch={game.steps.CanOpen} freight={game.FreightLanded} legs={game.damage.LegsIntact} speed={game.Local.Velocity.magnitude:F4}"));
        }

        static IEnumerator Still(string label,Vector3 eye,Vector3 target,float fov)
        {
            game.enabled=false;
            Time.timeScale=0;
            var home=game.eyes.transform;
            home.GetPositionAndRotation(out var p,out var r);
            float angle=game.eyes.fieldOfView;
            home.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            game.eyes.fieldOfView=fov;
            yield return Frames(14);
            Save(label);
            home.SetPositionAndRotation(p,r);
            game.eyes.fieldOfView=angle;
            Time.timeScale=1;
            game.enabled=true;
        }

        static IEnumerator Gear()
        {
            if(!Array.Exists(gearViews,v=>Only.Contains(v))) yield break;
            game.GetType().GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            deadline+=900;
            groundEast=game.Latitude*OceanWorld.Radius;
            groundNorth=game.SurfaceAngle*OceanWorld.Radius;
            float dt=1f/60;
            Time.captureDeltaTime=dt;
            for(int i=0;i<4;i++)
            {
                var foot=LandingGear.Feet[i];
                Debug.Log($"LOOK foot {i} {foot:F3}");
            }
            yield return Frames(150);
            Log("gear-parked",0,true);
            var rest=game.Rotation;
            var fore=LandingGear.Feet[1];
            var nearEye=new Vector3(6.4f,-1.25f,11.6f);
            var nearAt=new Vector3(2.35f,-1.35f,8.55f);

            if(Wanted("gear-land"))
            {
                // A pilot on the descent key all the way to touchdown.
                Drop(1.2f,.8f,rest,true);
                Press(Key.C);
                int shot=0;
                float t=0;
                yield return Frames(20);
                for(int i=0;i<330;i++,t+=dt)
                {
                    if(i%6==0 || i<60 && i%3==0) Log("gear-land",t,true);
                    if(i is 0 or 12 or 18 or 24 or 30 or 42 or 60 or 78 or 100 or 300)
                        yield return Still($"gear-land-{shot++:D2}",nearEye,nearAt,38);
                    yield return Frames(1);
                }
                Press();
            }
            if(Wanted("gear-tilt"))
            {
                // Rest part of the weight on the shoes, lean on one corner,
                // let go, then set the ship down.
                Drop(.35f,.5f,rest,true);
                Press(Key.C);
                for(int i=0;i<200;i++)
                {
                    yield return Frames(1);
                    if((float)(Get(game.Local,"StrutLoad")??1f)>.35f) break;
                }
                Press();
                yield return Frames(50);
                float t=0;
                int shot=0;
                for(int i=0;i<520;i++,t+=dt)
                {
                    if(i==10) Press(Key.E,Key.DownArrow);
                    if(i==130) Press();
                    if(i==260) Press(Key.C);
                    if(i%10==0) Log("gear-tilt",t,true);
                    if(i is 0 or 30 or 60 or 120 or 150 or 180 or 250 or 510)
                    {
                        yield return Still($"gear-tilt-near-{shot:D2}",nearEye,nearAt,38);
                        yield return Still($"gear-tilt-front-{shot++:D2}",new Vector3(1.2f,-1.2f,24),new Vector3(0,-.6f,8),36);
                    }
                    yield return Frames(1);
                }
                Press();
            }
            if(Wanted("gear-corner"))
            {
                // Come down banked and nose low onto the forward starboard leg.
                Drop(1.1f,0,Quaternion.Euler(3.2f,0,-4.5f)*rest,true);
                Press(Key.C);
                float t=0;
                int shot=0;
                for(int i=0;i<300;i++,t+=dt)
                {
                    if(i%3==0 && i<150 || i%20==0) Log("gear-corner",t,true);
                    if(i is 12 or 24 or 30 or 36 or 45 or 60 or 80 or 280)
                    {
                        yield return Still($"gear-corner-near-{shot:D2}",nearEye,nearAt,38);
                        yield return Still($"gear-corner-front-{shot++:D2}",new Vector3(1.2f,-1.2f,24),new Vector3(0,-.6f,8),36);
                    }
                    yield return Frames(1);
                }
                Press();
            }
            if(Wanted("gear-lift"))
            {
                Drop(.02f,0,rest,false);
                yield return Frames(400);
                Set(game,"EngineOn",true);
                Set(game,"EngineSpool",1f);
                Press(Key.Space);
                float t=0;
                int shot=0;
                for(int i=0;i<110;i++,t+=dt)
                {
                    if(i<48 && i%2==0 || i%10==0) Log("gear-lift",t,true);
                    if(i is 0 or 12 or 18 or 24 or 30 or 36 or 48 or 75)
                        yield return Still($"gear-lift-{shot++:D2}",nearEye,nearAt,38);
                    yield return Frames(1);
                }
                Press();
            }
            if(Wanted("gear-stroke"))
            {
                // Bench check of the whole stroke, well clear of the ground.
                Drop(6,0,rest,true);
                yield return Frames(3);
                game.enabled=false;
                Time.timeScale=0;
                var rig=(GearLeg[])Get(Legs,"struts");
                var home=game.eyes.transform;
                game.eyes.fieldOfView=30;
                int shot=0;
                foreach(float travel in new[]{.129f,.06f,0,-.08f,-.16f,-.237f})
                {
                    foreach(var leg in rig) leg.Pose(travel,0f,Vector3.up);
                    foreach(var (view,eye,target) in new[]{
                        ("fore",new Vector3(5.1f,-1.0f,11.2f),new Vector3(2.25f,-1.42f,8.4f)),
                        ("side",new Vector3(6.4f,-1.5f,7.7f),new Vector3(2.25f,-1.42f,8.45f)),
                        ("aft",new Vector3(7.2f,-1.1f,-13.2f),new Vector3(3.5f,-1.3f,-9.1f))})
                    {
                        home.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                        yield return Frames(14);
                        Save($"gear-stroke-{view}-{shot}");
                    }
                    shot++;
                }
                Time.timeScale=1;
                game.enabled=true;
            }
            if(Wanted("gear-world"))
                for(int world=0;world<OceanWorld.WorldCount;world++)
                {
                    OceanWorld.World=world;
                    var site=LandingSite.Find(7);
                    game.Local.Park(site);
                    game.StopTurn(site.Pose);
                    yield return Frames(300);
                    groundEast=site.East;
                    groundNorth=site.North;
                    Drop(.35f,1.35f,site.Pose,false);
                    float low=1,high=-1,seated=-1;
                    for(int i=0;i<540;i++)
                    {
                        yield return Frames(1);
                        float y=game.Local.Position.y-deck;
                        if(i<60) low=Mathf.Min(low,y);
                        else if(i<180) high=Mathf.Max(high,y);
                        if(seated<0 && (bool)(Get(game.Local,"Seated")??false)) seated=i*dt;
                    }
                    Log(FormattableString.Invariant($"gear-world {OceanWorld.Name(world)} g={Orbit.GravityAt(0):F2} lowest={low:F3} rebound={high:F3} seated={seated:F1}"),0,true);
                }
            if(Wanted("gear-remote"))
            {
                // A visitor's copy of another ship knows only its pose.
                Drop(.02f,0,rest,false);
                yield return Frames(300);
                var other=new CrewShip(game);
                double east=groundEast+30,north=groundNorth+14;
                OceanWorld.TryLand(east,north,out float level,out var normal);
                var inverse=Quaternion.Inverse(game.Rotation);
                int shot=0;
                foreach(var (sink,roll,dip) in new[]{(.4f,0f,0f),(.10f,0,0),(0,0,0),(-.12f,0,0),(-.02f,-2f,.5f),(-.02f,2f,-.5f)})
                {
                    var pose=inverse*Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.Euler(dip,40,roll);
                    var at=inverse*new Vector3(30,level+sink-game.Local.Position.y,14);
                    for(int i=0;i<30;i++) { other.Show(at,pose,true,0,0,dt); yield return Frames(1); }
                    var foot=at+pose*new Vector3(2.35f,-1.3f,8.5f);
                    yield return Still($"gear-remote-{shot++}",at+pose*new Vector3(1.2f,-1.1f,21),at+pose*new Vector3(0,-1,8),32);
                }
                other.Dispose();
            }
            if(Wanted("gear-cargo"))
            {
                Drop(.02f,0,rest,false);
                yield return Frames(500);
                Log("gear-cargo stowed",0);
                game.enabled=false;
                foreach(var (bike,freight) in new[]{(0f,0f),(310f,0f),(310f,100f),(310f,1500f),(0f,0f)})
                {
                    var mass=new ShipMass(Fleet.Active,WaterState.Full,bike,freight);
                    for(int i=0;i<400;i++)
                    {
                        game.Local.Tick(game,Vector3.zero,dt,game.Rotation,mass);
                        game.weather.Simulate(game,dt);
                        yield return Frames(1);
                    }
                    Log(FormattableString.Invariant($"gear-cargo {bike+freight:F0} kg"),0);
                }
                game.enabled=true;
            }
            if(Wanted("gear-edge"))
            {
                IEnumerator Settle(string label,int frames)
                {
                    double x=game.Latitude,z=game.SurfaceAngle;
                    bool skid=false;
                    float low=9;
                    for(int i=0;i<frames;i++)
                    {
                        yield return Frames(1);
                        skid|=game.Local.Tumbling;
                        low=Mathf.Min(low,game.Local.Position.y-deck);
                    }
                    Debug.Log(FormattableString.Invariant($"LOOK {label} moved {(game.Latitude-x)*OceanWorld.Radius:F2},{(game.SurfaceAngle-z)*OceanWorld.Radius:F2} m tumbled={skid} legs={game.damage.LegsIntact} integrity={game.damage.Integrity:F0} lowest={low:F3}"));
                    Log(label+" end",0,true);
                }
                // Residual drift is scrubbed off. A real slide still trips.
                foreach(float drift in new[]{.9f,3f})
                {
                    Drop(.30f,1,rest,false);
                    Set(game.Local,"Velocity",new Vector3(drift,-1,0));
                    yield return Settle($"gear-edge drift {drift:F1}",540);
                }
                // A leg lost on the ground drops its corner. Service lifts it.
                Drop(.02f,0,rest,false);
                yield return Settle("gear-edge parked",400);
                game.damage.Contact(LandingGear.Feet[1],Vector3.up,8,3);
                yield return Settle("gear-edge leg lost",400);
                yield return Still("gear-edge-lost",new Vector3(1.2f,-.9f,24),new Vector3(0,-.6f,8),36);
                game.damage.Service();
                yield return Settle("gear-edge leg restored",400);
                foreach(int leg in new[]{0,3})
                {
                    Drop(.45f,6.5f,rest,false);
                    yield return Settle("gear-edge crashed",400);
                    if(game.damage.LegIntact(leg)) game.damage.Contact(LandingGear.Feet[leg],Vector3.up,8,leg+2);
                    yield return Settle("gear-edge two legs down",400);
                    game.damage.Service();
                    float peak=-9,rise=0;
                    for(int i=0;i<500;i++)
                    {
                        yield return Frames(1);
                        peak=Mathf.Max(peak,game.Local.Position.y-deck);
                        rise=Mathf.Max(rise,game.Local.Velocity.y);
                    }
                    Debug.Log(FormattableString.Invariant($"LOOK gear-edge refit highest={peak:F3} fastest rise={rise:F2}"));
                    Log("gear-edge refit end",0,true);
                }
                // Steepest nearby ground that still takes all four shoes.
                double east=groundEast,north=groundNorth;
                float steep=0;
                var up=Vector3.up;
                for(int a=-40;a<=40;a++)
                for(int b=-40;b<=40;b++)
                {
                    double e=east+a*8,n=north+b*8;
                    if(!OceanWorld.TryLand(e,n,out float d,out var face) || d<3) continue;
                    float slope=Vector3.Angle(Vector3.up,face);
                    if(slope<=steep || slope>12) continue;
                    var pose=Quaternion.FromToRotation(Vector3.up,face);
                    float twist=0;
                    foreach(var foot in LandingGear.Feet)
                    {
                        var at=pose*foot;
                        if(!OceanWorld.TryLand(e+at.x,n+at.z,out float y,out _)) { twist=9; break; }
                        twist=Mathf.Max(twist,Mathf.Abs(y-d-at.y+LandingGear.Feet[0].y));
                    }
                    if(twist>.09f) continue;
                    steep=slope;
                    up=face;
                    groundEast=e;
                    groundNorth=n;
                }
                Drop(.35f,1.2f,Quaternion.FromToRotation(Vector3.up,up),false);
                yield return Settle(FormattableString.Invariant($"gear-edge slope {steep:F1}"),700);
                yield return Still("gear-edge-slope",new Vector3(15,-.2f,19),new Vector3(0,-1.1f,0),50);
                yield return Still("gear-edge-slope-near",nearEye,nearAt,38);
                groundEast=east;
                groundNorth=north;
            }
            if(Wanted("gear-rate"))
            {
                // One drop at four frame rates must trace the same curve.
                foreach(int rate in new[]{20,30,60,144})
                {
                    Time.captureDeltaTime=1f/rate;
                    Drop(.40f,1.2f,rest*Quaternion.Euler(1.2f,0,1.5f),false);
                    yield return null;
                    float t=1f/rate,next=0,low=1,high=-1,previous=0,jump=0;
                    float seated=-1;
                    for(;t<9;t+=1f/rate)
                    {
                        float y=game.Local.Position.y-deck;
                        if(t<1.2f && y<low) low=y;
                        if(t>1f && t<3 && y>high) high=y;
                        jump=Mathf.Max(jump,Mathf.Abs(game.Local.Velocity.y-previous)*rate);
                        previous=game.Local.Velocity.y;
                        if(seated<0 && (bool)Get(game.Local,"Seated")) seated=t;
                        if(t>=next-.0001f && next<3) { Log($"gear-rate-{rate}",t); next+=.25f; }
                        if(rate==60 && Mathf.Abs(t-.5f)<.009f)
                        {
                            Time.timeScale=0;
                            var held=game.Local.Position;
                            var speed=game.Local.Velocity;
                            yield return Frames(20);
                            Debug.Log($"LOOK gear-rate paused mid stroke for 20 frames, unchanged {held==game.Local.Position && speed==game.Local.Velocity}");
                            Time.timeScale=1;
                        }
                        yield return Frames(1);
                    }
                    Debug.Log(FormattableString.Invariant($"LOOK gear-rate-{rate} lowest={low:F4} rebound={high:F4} peak={jump:F1} seated={seated:F2}"));
                    Log($"gear-rate-{rate} end",t,true);
                }
                Time.captureDeltaTime=dt;
            }
            if(Wanted("gear-limit"))
                foreach(float speed in new[]{1f,2f,2.5f,2.7f,2.9f,4f,5.5f,5.8f,6f,6.5f,9f})
                {
                    Drop(.45f,speed,rest,false);
                    float low=1,travel=1;
                    int hits=0;
                    bool skid=false;
                    for(int i=0;i<500;i++)
                    {
                        yield return Frames(1);
                        low=Mathf.Min(low,game.Local.Position.y-deck);
                        for(int leg=0;leg<4;leg++) travel=Mathf.Min(travel,Travel(leg));
                        skid|=game.Local.Tumbling;
                        hits=game.Local.ImpactCount;
                    }
                    Debug.Log(FormattableString.Invariant($"LOOK gear-limit {speed:F1} m/s contact={game.Local.ContactSpeed:F2} legs={game.damage.LegsIntact} integrity={game.damage.Integrity:F0} tumbled={skid} impacts={hits} lowest={low:F3} travel={travel:F3}"));
                    Log("gear-limit end",0,true);
                }
            if(Wanted("gear-rest"))
            {
                Drop(.02f,0,rest,false);
                yield return Frames(500);
                var p=game.Local.Position;
                var q=game.Rotation;
                bool still=true;
                for(int i=0;i<600;i++)
                {
                    yield return Frames(1);
                    still&=p==game.Local.Position && q.Equals(game.Rotation) && game.Local.Velocity==Vector3.zero;
                }
                Debug.Log($"LOOK gear-rest bit-identical for 600 frames: {still}");
                Time.timeScale=0;
                yield return Frames(5);
                Time.timeScale=1;
                // Different ground under each shoe.
                double east=groundEast,north=groundNorth;
                for(int trial=0;trial<6;trial++)
                {
                    float a=trial*61*Mathf.Deg2Rad;
                    groundEast=east+22*Mathf.Cos(a);
                    groundNorth=north+22*Mathf.Sin(a);
                    if(!OceanWorld.TryLand(groundEast,groundNorth,out _,out var normal)) continue;
                    var pose=Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.Euler(0,trial*61,0);
                    Drop(.35f,1,pose,false);
                    for(int i=0;i<540;i++) yield return Frames(1);
                    Log($"gear-rest {trial} slope {Vector3.Angle(Vector3.up,normal):F1}",0,true);
                    yield return Still($"gear-rest-{trial}",new Vector3(14,-.4f,17),new Vector3(0,-1.1f,0),50);
                    yield return Still($"gear-rest-near-{trial}",nearEye,nearAt,38);
                    if(trial==2) yield return Still("gear-rest-shoe",new Vector3(4.2f,-1.7f,10.2f),new Vector3(2.35f,-2.1f,8.7f),34);
                }
                groundEast=east;
                groundNorth=north;
            }
            // The descent key let go at, or soon after, first contact.
            if(Wanted("gear-release"))
                foreach(var boost in new[]{false,true})
                foreach(float hold in new[]{0f,.2f,.6f})
                {
                    Drop(.45f,.8f,rest,true);
                    yield return Fly(FormattableString.Invariant($"gear-release boost {boost} hold {hold:F1}"),9,
                        t=>t>=hold ? Array.Empty<Key>() : boost ? new[]{Key.C,Key.LeftShift} : new[]{Key.C},3);
                }
            // Drives and steering with the shoes loaded.
            if(Wanted("gear-drive"))
                foreach(var (name,held) in new[]{("C+W",new[]{Key.C,Key.W}),("W",new[]{Key.W}),("C+D",new[]{Key.C,Key.D}),
                    ("C+W+Shift",new[]{Key.C,Key.W,Key.LeftShift}),("C+E",new[]{Key.C,Key.E}),("Space",new[]{Key.Space}),("H",new[]{Key.H})})
                {
                    Drop(.35f,.8f,rest,true);
                    bool raised=false;
                    yield return Fly("gear-drive "+name,9,t=>{
                        if(t>=0 && !raised) { raised=true; if(name=="H") Set(game,"Holding",true); }
                        return t<0 ? new[]{Key.C} : name!="H" && t<3 ? held : Array.Empty<Key>(); });
                }
            if(Wanted("gear-wreck"))
            {
                // Lose a leg deep in the stroke, on the rebound and at rest.
                foreach(float when in new[]{.1f,.35f,.6f,5f})
                {
                    Drop(.35f,1.2f,rest,true);
                    bool cut=false;
                    yield return Fly(FormattableString.Invariant($"gear-wreck leg lost {when:F2} s after contact"),9,t=>{
                        if(!cut && t>when) { cut=true; game.damage.Contact(LandingGear.Feet[1],Vector3.up,8,3); }
                        return new[]{Key.C}; });
                    Log("gear-wreck end",0,true);
                    game.damage.Service();
                    yield return Fly("gear-wreck refit",5,t=>Array.Empty<Key>(),5);
                }
            }
            if(Wanted("gear-rough"))
            {
                // The most twisted ground nearby, where the keel can bear.
                double east=groundEast,north=groundNorth;
                var found=new System.Collections.Generic.List<(float twist,double e,double n,Quaternion pose)>();
                for(int a=-60;a<=60;a+=2)
                for(int b=-60;b<=60;b+=2)
                for(int turn=0;turn<180;turn+=60)
                {
                    double e=east+a*9,n=north+b*9;
                    if(!OceanWorld.TryLand(e,n,out float d,out var face) || d<3 || face.y<.93f) continue;
                    var pose=Quaternion.FromToRotation(Vector3.up,face)*Quaternion.Euler(0,turn,0);
                    float twist=0;
                    bool dry=true;
                    for(int i=0;i<4;i++)
                    {
                        var at=pose*LandingGear.Feet[i];
                        dry&=OceanWorld.TryLand(e+at.x,n+at.z,out float y,out _);
                        twist+=(i is 0 or 3?1:-1)*(y-d-at.y);
                    }
                    if(dry) found.Add((Mathf.Abs(twist),e,n,pose));
                }
                found.Sort((x,y)=>y.twist.CompareTo(x.twist));
                int done=0;
                foreach(var (twist,e,n,pose) in found)
                {
                    if(Math.Abs(e-groundEast)+Math.Abs(n-groundNorth)<30) continue;
                    if(done++==5) break;
                    groundEast=e;
                    groundNorth=n;
                    Drop(.8f,1,pose,true);
                    yield return Frames(1);
                    yield return Fly(FormattableString.Invariant($"gear-rough {done} twist {twist:F2}"),12,t=>new[]{Key.C},3);
                    Log("gear-rough end",0,true);
                }
                groundEast=east;
                groundNorth=north;
            }
            if(Wanted("gear-ramp") && game.CargoRamp!=null)
            {
                // Ask for the stern gate at the earliest moment, then load it.
                void Toe(string label)
                {
                    var ramp=game.CargoRamp;
                    var tip=ramp.Root.TransformPoint(ramp.Tip);
                    float gap=float.PositiveInfinity;
                    foreach(var hit in Physics.RaycastAll(tip+Vector3.up*2,Vector3.down,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        if(hit.collider is MeshCollider) gap=Mathf.Min(gap,hit.distance-2);
                    Debug.Log(FormattableString.Invariant($"LOOK gear-ramp {label} open={ramp.Progress:F2} slope={ramp.SlopeDegrees:F2} toe gap={gap*1000:F0} mm"));
                }
                game.GetType().GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Walking});
                Drop(.35f,1,rest,false);
                bool asked=false;
                for(int i=0;i<900;i++)
                {
                    yield return Frames(1);
                    if(!asked && game.FreightLanded && (asked=game.ToggleCargoRamp())) Log("gear-ramp requested",i*dt);
                    if(i is 60 or 120 or 180 or 899) Toe(FormattableString.Invariant($"t={i*dt:F1}"));
                }
                yield return Still("gear-ramp",new Vector3(6,-.8f,-29),new Vector3(0,-1.4f,-23),44);
                foreach(float freight in new[]{1810f,5000f,0f})
                {
                    var mass=new ShipMass(Fleet.Active,WaterState.Full,0f,freight);
                    game.enabled=false;
                    for(int i=0;i<400;i++)
                    {
                        game.Local.Tick(game,Vector3.zero,dt,game.Rotation,mass);
                        game.weather.Simulate(game,dt);
                        game.CargoRamp.Tick(game,dt,true);
                        yield return Frames(1);
                    }
                    Log(FormattableString.Invariant($"gear-ramp {freight:F0} kg"),0);
                    Toe(FormattableString.Invariant($"{freight:F0} kg"));
                }
                game.enabled=true;
                game.ToggleCargoRamp();
                yield return Frames(400);
                game.GetType().GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            }
            if(Wanted("gear-cost"))
            {
                Drop(2,.5f,rest,true);
                yield return Frames(5);
                var support=Get(Get(game.Local,"hull"),"support");
                var fit=(Func<int,Vector3>)support.GetType().GetMethod("Rest",Instance).CreateDelegate(typeof(Func<int,Vector3>),support);
                for(int pass=0;pass<4;pass++)
                {
                    var clock=Stopwatch.StartNew();
                    Vector3 up=default;
                    for(int i=0;i<300;i++) up=fit(15);
                    Debug.Log(FormattableString.Invariant($"LOOK gear-cost fit {clock.Elapsed.TotalMilliseconds/300:F3} ms, up {up.x:F5} {up.z:F5}"));
                }
            }
            Log("gear end",0,true);
        }

        // The open engineering door from both sides, lit and unlit. Its leaves
        // stand between two room images, so a gap shows here first.
        static IEnumerator EngineDoor()
        {
            if(!Array.Exists(new[]{"door-day","door-dark","door-night","forward-day","forward-dark","forward-night","rail","bench","panel"},Wanted)) yield break;
            if(!game.Bay.Door.Open) game.Bay.Door.Toggle();
            yield return Frames(90);
            yield return Shot("door-day",new(0,1.62f,-4.2f),new(0,1.2f,-8.6f),60);
            yield return Shot("forward-day",new(.3f,1.62f,-8.7f),new(-.3f,1.1f,-5),64);
            yield return Shot("rail",new(-.35f,1.35f,-6.6f),new(-1.5f,.75f,-7.3f),52);
            yield return Shot("bench",new(-.62f,1.25f,-7.0f),new(-1.2f,.62f,-7.35f),40);
            yield return Shot("panel",new(.25f,1.55f,-6.9f),new(1.25f,1.1f,-5.6f),46);
            foreach(string circuit in new[]{"Cabin","Deck","Galley"}) game.systems.Toggle(circuit);
            yield return Frames(150);
            yield return Shot("door-dark",new(0,1.62f,-4.2f),new(0,1.2f,-8.6f),60);
            yield return Shot("forward-dark",new(.3f,1.62f,-8.7f),new(-.3f,1.1f,-5),64);
            if(Wanted("door-night") || Wanted("forward-night"))
            {
                double noon=BinarySystem.Time, night=noon;
                while(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,night).Direction.y>-.4f)
                    if((night+=SolarSystem.Period/2000)>noon+SolarSystem.Period) throw new InvalidOperationException("The sun never sets on this site.");
                BinarySystem.Reset(night);
                yield return Frames(300);
                yield return Shot("door-night",new(0,1.62f,-4.2f),new(0,1.2f,-8.6f),60);
                yield return Shot("forward-night",new(.3f,1.62f,-8.7f),new(-.3f,1.1f,-5),64);
                BinarySystem.Reset(noon);
            }
            foreach(string circuit in new[]{"Cabin","Deck","Galley"}) game.systems.Toggle(circuit);
            game.Bay.Door.Toggle();
            yield return Frames(150);
        }

        static bool HasRegisteredView(string names)
        {
            var requested=names.Split(',');
            return typeof(LookViews).GetMethods(Static).Any(method=>
                method.GetCustomAttribute<LookViewAttribute>() is { } view && requested.Contains(view.Name));
        }

        static IEnumerator Added(Vector3 spot,Vector3 light)
        {
            foreach(var method in typeof(LookViews).GetMethods(Static))
                if(method.GetCustomAttribute<LookViewAttribute>() is { } view && Only.Length>0 && Wanted(view.Name))
                {
                    // Each view begins on Vesper, wherever the last one ended.
                    if(OceanWorld.World!=0)
                    {
                        Call(game,"MoveSite",1u);
                        // Frozen cameras stop the terrain stream. Publish Vesper's floor before sampling it.
                        game.enabled=true;
                        yield return new WaitForSeconds(3);
                    }
                    yield return method.Invoke(null,new object[]{spot,light});
                }
        }

        static IEnumerator Run()
        {
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            keys=InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            InputSystem.AddDevice<Mouse>().MakeCurrent();
            InputSystem.Update();
            UnityEngine.Random.InitState(271828);
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            Time.captureDeltaTime=1f/30;
            SetResolution();
            yield return Frames(30);
            if(Requested==Wished && Only.Split(',').Any(RecordedUplands) && ReliefMap.Revision!=1)
                throw new InvalidOperationException("Run shot-154, shot-156 and outside-cost separately from new terrain views, or specify relief: for a comparison.");
            var sky=Enum.Parse<WeatherPreset>(Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK_WEATHER")??"Clear");
            if(!game.weather.DebugPanel.Set(game,sky)) throw new InvalidOperationException(sky+" weather unavailable");
            game.GetComponent<Instruments>().enabled=false;
            yield return Frames(60);
            if(PlayerViews.Series(Only))
            {
                yield return Frames(PlayerViews.Turning);
                game.eyes.GetComponent<CameraResponse>().Snap();
            }
            Debug.Log($"LOOK {SystemInfo.graphicsDeviceName} sun={RenderSettings.sun?.transform.forward} world={OceanWorld.World}");
            var light=-RenderSettings.sun.transform.forward;
            float sunward=Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg;
            if(Wished!=Only) { Strip(game.suit,Outfit.None); Strip(game.pilot,Outfit.None); }

            if(Only is "power-shelter-clips" or "printer-tip")
            {
                var low=FlightSettings.Parse(game.Settings.Write());
                low.Choose("Low");
                low.size=1;
                low.music=0;
                low.Revision++;
                game.Settings=low;
                PictureOptions.Forced=true;
                yield return Frames(3);
                PictureOptions.Forced=false;
                Debug.Log($"LOOK {Only} {low.preset} on {SystemInfo.graphicsDeviceName} {game.eyes.pixelWidth}x{game.eyes.pixelHeight}");
            }

            // Registered names take precedence over legacy families such as "swift".
            if(HasRegisteredView(Only))
            {
                yield return Gear();
                yield return NamedViews(light,sunward);
                yield break;
            }

            if(Only.StartsWith("title"))
            {
                yield return Title();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only=="controls" || Only=="controls-shift" || Only=="hotbar")
            {
                yield return Only=="hotbar"?Hotbar():Controls();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only.StartsWith("contacts",StringComparison.Ordinal))
            {
                yield return Contacts();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only=="almanac" || Only=="almanac-ask" || Only=="chat")
            {
                yield return Only=="almanac-ask"?AskAlmanac(light):Only=="almanac"?ReadAlmanac(light):Chat(light);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only.StartsWith("prints"))
            {
                yield return Prints();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only=="mirror-sea")
            {
                yield return MirrorSea();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Lands beside deposits on every world.
            if(Only.StartsWith("ore",StringComparison.Ordinal))
            {
                yield return Ores();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Clouds gather over many frames. Stand still, as behind the pause menu,
            // and any error in reading the last frame back piles up into ripples.
            if(Only=="weave")
            {
                Place(new Vector3(15,0,-4),sunward+140);
                yield return Frames(20);
                game.enabled=false;
                var watch=Ground(new Vector3(15,0,-4))+Vector3.up*1.7f;
                game.eyes.transform.SetPositionAndRotation(watch,Quaternion.LookRotation(new Vector3(-light.x,.30f,-light.z)));
                game.eyes.fieldOfView=60;
                yield return Frames(30);
                // A sky still compiling is drawn in plain teal.
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                Time.timeScale=0;
                yield return Frames(40);
                Save("weave-start");
                yield return Frames(600);
                Save("weave-still");
                Debug.Log("LOOK weave "+view.position.size+" camera "+game.eyes.pixelWidth+"x"+game.eyes.pixelHeight);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // It wanders over the planet at the size of that window.
            if(Only.StartsWith("march"))
            {
                yield return Marched();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Typical minutes and the moments of the score, with every voice in them.
            if(Only.StartsWith("minutes"))
            {
                yield return Minutes();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only=="panel")
            {
                Place(new Vector3(-10.5f,0,3),200);
                yield return Frames(60);
                yield return Panels();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // A model that no pilot flies yet, in the place of the ship that landed.
            if(Only.StartsWith("turnstone",StringComparison.Ordinal))
            {
                yield return TurnstoneViews.Run(game,Only,(label,eye,target,fov)=>Photograph(label,eye,target,fov,true),Frames,DuskEpoch);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only.StartsWith("heron",StringComparison.Ordinal))
            {
                yield return Only switch
                {
                    "heron-jog"=>HeronJog(),
                    "heron-sea"=>HeronSea(),
                    "heron-table"=>HeronTable(),
                    _=>HeronViews.Run()
                };
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only.StartsWith("swift",StringComparison.Ordinal))
            {
                yield return Van();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // The hauler has its own rooms, and its last views are in the air.
            if(Only.StartsWith("dray",StringComparison.Ordinal))
            {
                yield return Hauler();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // A berth in the dunes for the menu.
            if(Only.StartsWith("menu-",StringComparison.Ordinal))
            {
                yield return Menu();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Nor is this. It leaves the site for space and does not come back.
            if(Only.StartsWith("size",StringComparison.Ordinal))
            {
                yield return Sizes();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }
            if(Only.StartsWith("hour",StringComparison.Ordinal) || Only.StartsWith("trip",StringComparison.Ordinal))
            {
                yield return Only[0]=='h'?Hours():Trips();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }
            if(Only.Split(',')[0] is "orbit" or "orbit-climb" or "orbit-warp")
            {
                yield return Orbital();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Outside in orbit, on the line. The ship never comes back down.
            if(Only.StartsWith("tether",StringComparison.Ordinal))
            {
                yield return Tethered();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Other worlds through the windscreen.
            if(Only.StartsWith("visor",StringComparison.Ordinal))
            {
                yield return Visor();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Shores lie on every world and far from the landing site.
            if(Only.StartsWith("shore",StringComparison.Ordinal))
            {
                yield return Shores();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // The shore is somewhere else too, and the sun has to be low over it.
            if(Only=="pack-ice" || Only.StartsWith("wade",StringComparison.Ordinal))
            {
                yield return Only=="pack-ice" ? CrossIce() : Shore();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only=="surf" || Only.StartsWith("surf/",StringComparison.Ordinal))
            {
                yield return Surf();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Planets from low orbit to a dot, each judged by a single frame.
            if(Only is "far" or "away")
            {
                yield return Only=="far" ? Far() : Away();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only.StartsWith("blowout",StringComparison.Ordinal))
            {
                yield return Blowouts();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only.StartsWith("doors",StringComparison.Ordinal))
            {
                yield return Doorways();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // The navigation screen through a whole flight.
            if(Only.StartsWith("nav",StringComparison.Ordinal))
            {
                yield return Navigation();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Seen against felt ground. It leaves the site for Rime.
            if(Only.StartsWith("ground",StringComparison.Ordinal))
            {
                yield return GroundChecks();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only.StartsWith("wreck",StringComparison.Ordinal))
            {
                yield return Wrecks();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only.StartsWith("drives",StringComparison.Ordinal))
            {
                yield return Drives();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }
            // Neither does this. It flies past the clouds at the size of that window.
            if(Only=="helm-valley" || Only.StartsWith("holes",StringComparison.Ordinal))
            {
                yield return Holes();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }
            // Flies into the ground again and again, so it runs alone too.
            if(Only.StartsWith("crash",StringComparison.Ordinal))
            {
                deadline+=2400;
                yield return CrashChecks.Visit(game,Only,Still);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Shadows are followed on the planet below a climb.
            if(Only.StartsWith("shade",StringComparison.Ordinal))
            {
                yield return Shades();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Flights over the ground of every world, so they run alone.
            if(Only.StartsWith("swim",StringComparison.Ordinal))
            {
                yield return Swimming();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // The sea against the ship floats it far from the site.
            if(Only.StartsWith("dry",StringComparison.Ordinal))
            {
                Helmet(false);
                deadline+=900;
                yield return DryChecks.Run(game,Only,Frames,Save);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }
            // Water from the air, over places of its own.
            if(Only.StartsWith("seabed",StringComparison.Ordinal))
            {
                yield return Seabeds();
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Crowds fill the site with people, so they run alone.
            if(Only.StartsWith("crowd",StringComparison.Ordinal))
            {
                Helmet(false);
                yield return CrowdChecks.Run(game,Only,light,Frames,Save);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // The ship moves away from what it leaves behind, so this runs alone.
            if(Only.StartsWith("left-",StringComparison.Ordinal))
            {
                Helmet(false);
                yield return LeftViews.Run(game,Hold,Frames,Press,Place,Look);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Snow goes to the cold end of Rime, so it runs alone.
            if(Only.StartsWith("snow",StringComparison.Ordinal))
            {
                Helmet(false);
                yield return SnowChecks.Run(game,Only,Frames,Save);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // The man without his suit, in every place he can be.
            if(Only.StartsWith("body",StringComparison.Ordinal))
            {
                deadline+=2400;
                yield return Bodies(sunward);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }
            // Robots on sand in low sun, without anything else of a home.
            if(Only.StartsWith("robo-",StringComparison.Ordinal) || Only=="robo")
            {
                Helmet(false);
                deadline+=2400;
                var camp=Vector3.zero;
                float way=0;
                yield return Dunes(-44000,40000,.15f,22,(at,heading)=>(camp,way)=(at,heading));
                yield return Camp(new Vector3(34,0,30),way);
                var low=-RenderSettings.sun.transform.forward;
                yield return RobotLooks.Run(game,Only,game.transform.position,Mathf.Atan2(low.x,low.z)*Mathf.Rad2Deg,Frames,Save,
                    seconds=>BinarySystem.Reset(BinarySystem.Time+seconds));
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // The rover drives away from the ship, so it runs alone.
            if(Only.StartsWith("rover",StringComparison.Ordinal))
            {
                Helmet(false);
                yield return RoverViews.Run(game,Only,(label,eye,target,fov)=>Photograph(label,eye,target,fov),Frames,Save);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // The rain is swept past the ship, so it runs alone.
            if(Only.StartsWith("cabin-rain",StringComparison.Ordinal))
            {
                yield return CabinRainChecks.Run(game,Only,Frames,Save);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Tracks, crushed plants and the ship's own marks move the ship to other ground, so they run alone.
            if(Only.StartsWith("rut",StringComparison.Ordinal) || Only.StartsWith("crush",StringComparison.Ordinal) || Only.StartsWith("dent",StringComparison.Ordinal))
            {
                Helmet(false);
                if(Only.StartsWith("dent",StringComparison.Ordinal)) deadline+=2400;
                yield return RutChecks.Run(game,Only,(label,eye,target,fov)=>Photograph(label,eye,target,fov),Frames);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Walks in out of the rain and waits for a glove on the visor.
            if(Only.StartsWith("wipe",StringComparison.Ordinal) || Only.StartsWith("touch",StringComparison.Ordinal))
            {
                Helmet(false);
                yield return HomeViews.Wipes(game,Only,Save,Frames,Press,Face,Place);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            // Homes need ground of their own and change the hour.
            if(Only.StartsWith("home",StringComparison.Ordinal) || Only.StartsWith("power",StringComparison.Ordinal))
            {
                Helmet(false);
                if(Only is "home-hour-robert" or "home-hour-oil") deadline+=1800;
                if(Only=="power-sleeves") yield return RimHold(default,default);
                HomeViews.resizeBoard=Resize;
                HomeViews.grabBoard=Grab;
                (HomeViews.screen,HomeViews.keepsake,HomeViews.folder)=(GameViewTarget,Save,Folder);
                yield return HomeViews.Run(game,Only,(label,eye,target,fov)=>Photograph(label,eye,target,fov),Settle,Frames,Press,Face,Place,
                    seconds=>BinarySystem.Reset(BinarySystem.Time+seconds),DuskEpoch);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            if(Only is "doors" or "turn" or "sight" or "washroom" or "shade" or "film")
            {
                yield return Only=="film" ? DoorFilm.Visit(game,Folder,GameViewTarget,DuskEpoch) : InsideViews.Visit(game,Folder,GameViewTarget,Only);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            yield return Gear();
            // Cuts the landing site open, so it also runs alone.
            if(Only.StartsWith("dig",StringComparison.Ordinal))
            {
                static bool Pick(string label) => Only=="dig" || Only.StartsWith("dig-trial") || Only.StartsWith("dig-wreck") || Wanted(label);
                yield return Only.StartsWith("dig-break") ? GroundBreaks.Visit(game,Only,Still) :
                    Only.StartsWith("dig-wreck") ? GroundWrecks.Visit(game,Only,Still) :
                    DigViews.Visit(game,Only,(label,eye,target,fov)=>Pick(label)?Photograph(label,eye,target,fov):Frames(1),Place);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }
            // Another world, so it also runs alone.
            if(Only.Contains("cinder"))
            {
                yield return MoonViews.Run(game,Wanted,(label,eye,target,fov)=>Shot(label,eye,target,fov),Frames);
                Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
                EditorApplication.Exit(failed?1:0);
                yield break;
            }

            yield return NamedViews(light,sunward);
        }

        static IEnumerator NamedViews(Vector3 light,float sunward)
        {
            yield return Hold("cabin");
            foreach(int percent in new[]{88,70})
            {
                // What RenderScale does to the picture when the GPU falls behind.
                if(!Wanted("cabin-"+percent)) continue;
                var pipeline=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                RenderScale.Apply(pipeline,percent/100f);
                yield return Hold("cabin-"+percent);
                RenderScale.Apply(pipeline,1);
            }
            if(Fleet.Active==ShipType.Dray)
            {
                yield return Shot("hold",new(-.9f,1.62f,4.1f),new(.2f,.95f,-6),62);
                yield return Shot("hold-near",new(.35f,1.15f,-6.2f),new(-1.2f,.65f,-3.9f),48);
            }
            if(Fleet.Active==ShipType.Dray) yield return Trike();
            yield return Marks("sounds");
            yield return Breach();
            if(Wanted("mirror")) yield return Mirror();
            if(Array.Exists(Only.Split(','),s=>s.StartsWith("machinery",StringComparison.Ordinal))) yield return Machinery();
            yield return EngineDoor();
            yield return Shot("engine",new(0,1.60f,-5.75f),new(.25f,1.0f,-8.6f),66);
            yield return Shot("engine-port",new(.45f,1.55f,-6.0f),new(-1.2f,1.0f,-7.8f),60);
            if(Wanted("springs")) Springs();
            if(Fleet.Active==ShipType.Dray) yield return Ride(light);
            if(Fleet.Active==ShipType.Dray) yield return Cells();
            // Look along the sunlit flank from just outside the hatch.
            float lit=light.x>0 ? 1 : -1;
            yield return Shot("hull",new(lit*11,2.6f,3.5f),new(lit*3,1.4f,-2.5f),42);
            yield return Shot("hull-near",new(lit*6.6f,2.3f,-7.4f),new(lit*4.4f,1.7f,-9.6f),40);
            if(Wanted("quarter") && PlayerViews.Find("quarter",lit,out var quarter))
            {
                yield return Frames(PlayerViews.Turning);
                var lens=game.eyes.GetComponent<CameraResponse>();
                lens.Snap();
                yield return Shot("quarter",quarter.eye,quarter.target,quarter.fov);
                Debug.Log("LOOK quarter "+PlayerViews.State(game));
                lens.Release();
            }
            yield return Shot("salon",new(0,1.62f,6.2f),new(.35f,1.05f,-1),62);
            yield return Shot("hatch",new(lit*6.9f,.35f,-2.2f),new(lit*4.5f,.75f,-4.6f),46);

            var start=new Vector3(lit*15,0,-4);
            yield return Striding(start,sunward+140);
            Place(start,sunward+140);
            Press();
            yield return Frames(20);
            Press(Key.W);
            yield return Frames(70);
            Press();
            yield return Frames(20);
            var body=game.transform;
            var ahead=body.forward;
            yield return Hold("foot");
            yield return Chart(start,sunward);
            if(Wanted("layer") && game.Fauna.Count>0)
            {
                // Face the nearest animal, then turn back for the views below.
                float yaw=body.eulerAngles.y;
                int near=0;
                for(int i=1;i<game.Fauna.Count;i++)
                    if((game.Fauna[i].Position-body.position).sqrMagnitude<(game.Fauna[near].Position-body.position).sqrMagnitude) near=i;
                var way=game.Fauna[near].Position-body.position;
                Face(Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg,4);
                yield return Marks("layer");
                Face(yaw,0);
                yield return Frames(4);
            }
            foreach(var (label,seconds,work) in new[]{("breath-rest",30f,0f),("breath-run",30f,1f)})
            {
                if(!Wanted(label)) continue;
                FoulAir.Set(game,true);
                yield return Frames(20);
                var prior=Exert(seconds,work);
                yield return Hold(label);
                // Later views must not be seen through this fog.
                var visor=typeof(Expedition).GetProperty("Visor",Instance).GetValue(game);
                visor.GetType().GetField("Lungs",Instance).SetValue(visor,prior);
                FoulAir.Set(game,false);
            }
            if(Wanted("tracks") || Wanted("track-near"))
            {
                // Stay outside the body so its shadow does not cover the trail.
                var behind=body.position-ahead*1.5f;
                yield return Shot("tracks",behind+body.right*.9f+Vector3.up*1.35f,Ground(behind-ahead*.7f),50);
                var tracks=game.GetComponent<Footprints>();
                Debug.Log("LOOK prints "+(tracks?tracks.Count:0));
                yield return Shot("track-near",behind+body.right*.35f+Vector3.up*.62f,Ground(behind-ahead*.15f),46);
            }
            var chest=body.position+Vector3.up*1.18f;
            var side=body.right;
            yield return Shot("suit",chest+ahead*1.9f+side*1.05f+Vector3.up*.25f,chest-Vector3.up*.02f,48,true);
            yield return Shot("helmet",chest+ahead*.95f+side*.38f+Vector3.up*.52f,chest+Vector3.up*.44f,38,true);
            yield return Shot("suit-back",chest-ahead*1.7f+side*.9f+Vector3.up*.3f,chest+Vector3.up*.1f,44,true);
            if(Wanted("suit-elbow"))
            {
                // Crouched, the arms bend at the elbow.
                Press(Key.LeftCtrl);
                yield return Frames(60);
                var low=body.position+Vector3.up*.82f;
                yield return Shot("suit-elbow",low-ahead*.75f+side*1.35f+Vector3.up*.3f,low+ahead*.1f+Vector3.up*.05f,44,true);
                Press();
                yield return Frames(40);
            }
            yield return Shot("land",body.position+Vector3.up*1.7f,body.position+Vector3.up*1.5f-ahead*4,60);
            // Straight into the light, where haze and translucency matter.
            var glare=new Vector3(light.x,0,light.z).normalized;
            yield return Shot("backlit",body.position+Vector3.up*1.7f,body.position+Vector3.up*2.1f+glare*4,60);
            yield return Shot("sky",body.position+Vector3.up*1.7f,body.position+Vector3.up*3.2f+body.right*4,64);
            yield return Shot("tree",body.position+Vector3.up*1.7f,body.position+Vector3.up*3.4f-ahead*6-side*5,34);
            yield return Shot("plants",body.position+Vector3.up*.75f,Ground(body.position-ahead*3)+Vector3.up*.2f,46);
            yield return Greenery(body.position,side,light);
            FaunaContact? nearest=null;
            for(int i=0;i<game.Fauna.Count;i++)
            {
                var animal=game.Fauna[i];
                if(!animal.Dead && (nearest==null || (animal.Position-body.position).sqrMagnitude<(nearest.Value.Position-body.position).sqrMagnitude)) nearest=animal;
            }
            if(nearest is FaunaContact pose)
            {
                // Animals are only drawn while the game runs. Stand beside one
                // with the clock stopped, before it can react.
                Debug.Log($"LOOK animal {pose.Name} at {pose.Position:F1} scale {pose.Scale:F2}");
                var flank=Vector3.Cross(Vector3.up,pose.Forward).normalized;
                if(Vector3.Dot(flank,light)<0) flank=-flank;
                Time.captureDeltaTime=0;
                foreach(var (label,feet,target) in new[]{
                    ("animal",pose.Position+(flank*2.6f+pose.Forward*1.5f)*pose.Scale,pose.Position+Vector3.up*pose.Scale*.7f),
                    ("animal-near",pose.Position+(flank*1.0f+pose.Forward*1.9f)*pose.Scale,
                        pose.Position+(pose.Forward*.75f+Vector3.up*.85f)*pose.Scale)})
                {
                    if(!Wanted(label)) continue;
                    Time.timeScale=0;
                    Place(feet,0);
                    var look=Quaternion.LookRotation(target-(game.transform.position+Vector3.up*1.62f)).eulerAngles;
                    Face(look.y,Mathf.DeltaAngle(0,look.x));
                    yield return Hold(label);
                }
                Time.timeScale=1;
            }
            else Debug.Log("LOOK no animals nearby");
            if(Fleet.Active==ShipType.Dray) yield return Rescue(start,sunward);
            yield return Wearer(start,sunward);
            yield return Bubble(start,light,sunward);
            yield return Visor(start,sunward);
            yield return Shoal();
            // Air and cloud need distance. Raise the camera over the site, then
            // turn the shared clock back to a low sun.
            Time.captureDeltaTime=1f/30;
            var across=Vector3.Cross(Vector3.up,glare);
            yield return Shot("vista",new(0,38,0),new Vector3(0,35.5f,0)+glare*40+across*22,50);
            yield return Shot("vista-away",new(0,38,0),new Vector3(0,35.5f,0)-glare*40+across*22,50);
            if(Wanted("clouds") || Wanted("clouds-side"))
            {
                // Carry the ship above the deck, so its own air is that thin.
                var altitude=typeof(ProximityFlight).GetField("altitudeMetres",Instance);
                var parked=altitude.GetValue(game.Local);
                altitude.SetValue(game.Local,Convert.ChangeType(3300,altitude.FieldType));
                game.enabled=false;
                for(int i=0;i<40;i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
                yield return Shot("clouds",glare*-30+across*11+Vector3.up*9,new Vector3(0,3,0)+across*4,50);
                yield return Shot("clouds-side",glare*30+across*14+Vector3.up*8,Vector3.up*2-across*2,50);
                altitude.SetValue(game.Local,parked);
                game.enabled=true;
                yield return Frames(20);
            }
            if(Wanted("sea") || Wanted("sea-window") || Wanted("sea-low") || Wanted("sea-under"))
            {
                // Afloat over deep water. The canopy, the open
                // air and the water itself each show the surface another way.
                game.Local.ManualEntry(0,DryChecks.SeaStation(),2,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                yield return Frames(240);
                yield return Shot("sea-window",new(0,1.7f,5),new(3,.2f,20),62);
                yield return Shot("sea",new(12,3.2f,-8),new(2,-.5f,14),58);
                yield return Shot("sea-low",new(9,1.1f,6),new(30,-.4f,24),58);
                yield return Shot("sea-under",new(9,-3.2f,6),new(2,-1.5f,14),58);
                game.Local.Park(LandingSite.Current);
                game.StopTurn(LandingSite.Current.Pose);
                yield return Frames(60);
            }
            if(Wanted("dusk") || Wanted("dusk-ship"))
            {
                BinarySystem.Reset(BinarySystem.Time+DuskEpoch());
                yield return Frames(20);
                light=-RenderSettings.sun.transform.forward;
                glare=new Vector3(light.x,0,light.z).normalized;
                across=Vector3.Cross(Vector3.up,glare);
                Debug.Log($"LOOK dusk sun={light}");
                yield return Shot("dusk",new(0,24,0),new Vector3(0,25,0)+glare*40+across*12,56);
                yield return Shot("dusk-ship",-glare*21+across*9+Vector3.up*3.4f,Vector3.up*2.4f+across*2,52);
            }
            yield return Motions(body.position+ahead*5,light);
            yield return HerdFeet();
            for(int kind=0;kind<4;kind++) yield return HerdCost(kind,body.position+ahead*5,light);
            // Open ground, with no shrub between the animal and the lens.
            foreach(var species in new[]{0,1,2,3,FaunaPopulation.Riftstalker}) yield return Specimen(species,new(lit*8,0,7),light);
            // ManualEntry can leave the ground outside the loaded area.
            yield return Skies();
            yield return Desert();
            yield return Added(body.position+ahead*5,light);
            // names.py knows the words of a name, only the run knows whether a view took it.
            foreach(string name in Only.Split(',',StringSplitOptions.RemoveEmptyEntries))
                if(!answered.Contains(name)) Debug.LogError($"LOOK FAILED no view answers to '{name}' aboard {Fleet.Active}");
            Debug.Log(failed?"LOOK FAIL":"LOOK PASS");
            EditorApplication.Exit(failed?1:0);
        }
    }
}
