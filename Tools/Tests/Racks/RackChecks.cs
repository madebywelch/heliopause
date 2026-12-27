using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public static class RackChecks
    {
        const string Running="Heliopause.RackTest";

        [InitializeOnLoadMethod]
        static void Install()
        {
            Application.logMessageReceived+=(message,stack,type)=>
            {
                if(!SessionState.GetBool(Running,false) ||
                    type is not (LogType.Error or LogType.Exception or LogType.Assert)) return;
                if(message.Contains("ArgumentOutOfRangeException") &&
                    stack.Contains("UnityEditor.Search.SearchDatabase") &&
                    stack.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup") &&
                    !stack.Contains("Heliopause.")) return;
                Check(false,message+"\n"+stack);
            };
            EditorApplication.playModeStateChanged+=state=>
            {
                if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running,false)) return;
                var game=Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(Exercise(game));
            };
        }

        public static void Start()
        {
            SessionState.SetBool(Running,true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            ShaderUtil.allowAsyncCompilation=false;
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
                QualitySettings.realtimeReflectionProbes=false;
            EditorApplication.EnterPlaymode();
        }

        static void Check(bool ok,string label)
        {
            Debug.Log((ok?"PASS ":"FAIL ")+label);
            if(ok) return;
            SessionState.SetBool(Running,false);
            EditorApplication.Exit(1);
        }

        static void Capture(Camera camera,string name)
        {
            string output=System.Environment.GetEnvironmentVariable("HELIOPAUSE_CAPTURES");
            if(string.IsNullOrEmpty(output) || SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            const int w=1440,h=900;
            var previous=(camera.targetTexture,RenderTexture.active);
            var target=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var pixels=new Texture2D(w,h,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;
                camera.Render();
                RenderTexture.active=target;
                pixels.ReadPixels(new Rect(0,0,w,h),0,0);
                pixels.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(output,name+".png"),pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=previous.targetTexture;
                RenderTexture.active=previous.active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
        }

        static IEnumerator Exercise(Expedition game)
        {
            yield return null;
            yield return null;
            Check(game.Model && game.Model.IsSounder==Sounder.Active,"Selected hull installed");
            // Freeze walking, then present each pose for one render frame
            // so GPU Resident Drawer sees moving jaws before manual readback.
            game.enabled=false;
            var motor=game.GetComponent<CharacterController>();
            bool sounder=Sounder.Active;
            int capacity=sounder?3:1;
            var camera=game.eyes;
            var eye=camera.transform;
            camera.fieldOfView=57;
            var rack=game.Rack;
            var jobs=new Shipment[capacity];
            void Load()
            {
                Check(game.Freight.Restore(jobs,1200,capacity),"Apply cargo to "+capacity+" rack(s)");
                rack.Tick(game,.5f);
                game.Tools.Tick(.5f);
                Physics.SyncTransforms();
            }
            void Stand(Vector3 feet,Vector3 target)
            {
                motor.enabled=false;
                Vector3 look=target-feet;
                look.y=0;
                game.transform.SetPositionAndRotation(feet,Quaternion.LookRotation(look));
                motor.enabled=true;
                eye.LookAt(target);
                game.Tools.Tick(.5f);
                Physics.SyncTransforms();
            }
            void Approach(int i)
            {
                var to=FreightRack.Center(i);
                Stand(sounder?new Vector3(0,.055f,to.z):new Vector3(1.737f,.055f,-3.65f),to);
            }
            bool Aim(int slot,out int offered,out FreightAction action)
            {
                var ray=new Ray(eye.position,FreightRack.Center(slot)-eye.position);
                return rack.Aim(game,ray,out offered,out action,out _);
            }
            Transform Slot(int i)=>rack.Interior.Find("Cradle "+(i+1));
            float LockOffset(int i)=>Mathf.Abs(Slot(i).Find("Locking dog").localPosition.x);

            Load();
            Approach(0);
            Check(Aim(0,out int selected,out _) && selected==-1,"Empty cradle gives no action");
            Check((bool)Slot(1)==sounder,"Correct number of carriers for hull");
            Check(!FreightRack.WithinReach(new(1.7f,1.62f,-5.6f),0,false) &&
                !FreightRack.WithinReach(new(2.75f,1.62f,-4.1f),0,false) &&
                !FreightRack.WithinReach(new(1.7f,1.62f,-13.45f),1,true) &&
                !FreightRack.WithinReach(new(0,1.62f,-17.65f),2,true) &&
                !FreightRack.WithinReach(new(0,1.62f,-9.24f),0,true) &&
                !FreightRack.WithinReach(eye.position,-1) && !FreightRack.WithinReach(eye.position,capacity),
                "Reject reach from behind pallet, engineering, closed gates or invalid slots");
            var screen=new GameObject("Line of sight test");
            screen.transform.position=(eye.position+FreightRack.Center(0))*.5f;
            screen.AddComponent<BoxCollider>().size=new(.25f,.5f,.25f);
            Physics.SyncTransforms();
            Check(!Aim(0,out _,out _),"Solid object blocks interaction");
            screen.SetActive(false);
            Object.Destroy(screen);
            float open=LockOffset(0);
            Check(open>.23f,"Open dogs clear the case");
            yield return null;
            Capture(camera,"Open");

            for(int i=0;i<capacity;i++)
            {
                var job=jobs[i]=CourierManifest.Offer(0,1+i,(FreightKind)i);
                job.Id=(i+1).ToString("x32");
                job.Slot=i;
                job.Stage=FreightStage.Secured;
                job.LoadedOnce=true;
                if(i==1) job.Condition=.59f;
            }
            Check(game.Freight.Restore(jobs,1200,capacity),"Accept consignment");
            rack.Tick(game,.115f);
            Check(LockOffset(0)<open && LockOffset(0)>.19f,"Clamps travel before locking");
            rack.Tick(game,.115f);
            Physics.SyncTransforms();
            for(int i=0;i<capacity;i++)
            {
                Approach(i);
                Check(Aim(i,out selected,out var action) && selected==i && action==FreightAction.Release,
                    $"One unique release target for rack {i+1}");
                Check(Mathf.Abs(LockOffset(i)-.19f)<.001f,$"Rack {i+1} clamps reinforced edge");
                var crate=Slot(i).Find("Transit case");
                var bounds=crate.GetComponent<MeshFilter>().sharedMesh.bounds;
                Check(crate.gameObject.activeInHierarchy && (bounds.size-FreightCase.Size).magnitude<.001f &&
                    (crate.position-FreightRack.Center(i)).sqrMagnitude<.00001f,
                    $"Case envelope fits in rack {i+1} at {crate.position:F3}, {bounds.size:F4}");
                Check(crate.Find("Scored corner pads").gameObject.activeSelf==(i==1) &&
                    Mathf.Approximately(crate.Find("Shock witness").localScale.x,jobs[i].Condition),
                    $"Case {i+1} shows independent condition");
                yield return null;
                Capture(camera,"Pallet-"+(i+1));
            }
            if(sounder)
            {
                Check(!game.weather.transform.Find("Hatch freight rack"),"No Sounder cases left at side hatch");
                Stand(new(0,.054f,-9.79f),new(0,1,-14.8f));
                yield return null;
                Capture(camera,"Hold");
                var lamps=rack.Interior.GetComponentsInChildren<Light>();
                Material Finish(string name)
                {
                    var span=rack.Interior.Find("Hold span").GetComponent<Renderer>();
                    return System.Array.Find(span.sharedMaterials,m=>m.name==name);
                }
                var lens=Finish("Cargo diffuser");
                var deck=Finish("Deck marker");
                bool Lit(Material m)=>m.GetColor("_EmissionColor").maxColorComponent>0;
                void Switch(string circuit)
                {
                    game.systems.Toggle(circuit);
                    rack.Tick(game,.5f);
                }
                Check(lamps.Length>0 && Lit(lens) && Lit(deck),"Cargo lights powered");
                Switch("Cabin");
                Check(!Lit(lens) && Lit(deck) && System.Array.TrueForAll(lamps,l=>!l.enabled),
                    "A dark cabin retains independent deck markers");
                Switch("Deck");
                Check(!Lit(deck),"Isolated deck circuit turns off markers");
                Switch("Deck");
                Switch("Cabin");
                Check(Lit(lens) && Lit(deck) && System.Array.TrueForAll(lamps,l=>l.enabled),
                    "Cargo lighting restored");
                Stand(new(0,.054f,-16.96f),new(0,1,-11.7f));
                yield return null;
                Capture(camera,"Forward");
                motor.enabled=false;
                // Both vehicles stand to port of the middle, so that the cells on
                // either side can be reached. The way past them is to starboard.
                foreach(float lane in new[]{.55f,.60f,.65f})
                {
                    var sole=new Vector3(lane,.37f,-9.76f);
                    Check(!Physics.CapsuleCast(sole,sole+Vector3.up*1.16f,.286f,Vector3.back,7.10f),
                        $"Walkable aisle at x={sole.x:F2}");
                }
                for(float z=-9.65f;z> -17.3f;z-=.20f)
                {
                    bool floor=Physics.Raycast(new(0,1,z),Vector3.down,out var heel,1.1f);
                    if(!floor || Mathf.Abs(heel.point.y-.02f)>.001f) Check(false,$"No floor contact at z={z}");
                }
                Check(true,"Continuous walking surface at 20 cm samples");
                motor.enabled=true;
            }
            else
            {
                var upper=Slot(0).GetComponent<Collider>().bounds;
                Check(upper.min.y>.965f && upper.max.y<1.623f && upper.max.z< -4.92f,
                    "Kestrel shelf clears the handrail, coat hooks and mat");
            }
            int carried=sounder?1:0;
            jobs[carried].Carrier=game.FreightPeer;
            jobs[carried].Stage=FreightStage.Carried;
            Load();
            Approach(carried);
            Check(game.Tools.Carrying && !Slot(carried).Find("Transit case").gameObject.activeSelf,
                "Released case moves from shelf to hand");
            Check(Aim(carried,out selected,out var secure) && selected==carried && secure==FreightAction.Secure,
                "Carried load can be secured in its assigned slot");
            yield return null;
            Capture(camera,"Carrying");
            if(sounder)
            {
                Approach(0);
                Check(Aim(0,out selected,out _) && selected==-1,"Refuse lock at wrong cradle");
                Check(LockOffset(1)>.23f && LockOffset(0)<.2f && LockOffset(2)<.2f,
                    "Unloading one slot keeps adjoining dogs in place");
            }
            var grip=eye.Find("Hand instruments");
            var wrist=System.Array.Find(game.suit.GetComponentsInChildren<Transform>(true),
                t=>t.name=="RightGlove pivot");
            Check(grip && wrist,"Right glove anchored");
            float Gap() => Vector3.Distance(wrist.position,grip.TransformPoint(.034f,-.009f,-.1f));
            game.Feet.Reset();
            // A locomotion update resets the arm. Repeat the same solve that
            // runs in LateUpdate before a camera ever sees that pose.
            foreach(float pitch in new[]{-84,-22,-5,0,55,85})
            {
                eye.localRotation=Quaternion.Euler(pitch,0,0);
                game.Tools.Tick(.5f);
                if(pitch==-5) { yield return null; Capture(camera,"Cuff"); }
                Check(Gap()<.005f,$"Sleeve gap {Gap():F4} m at pitch {pitch}");
            }

            // Isolate the stair pose from wall avoidance. The boot solver can
            // drop the hips 24 cm below the capsule while the eye stays level.
            Stand(new(0,50,0),new(0,51.62f,1));
            var rest=game.suit.localPosition;
            var glove=grip.Find("Right grip").GetComponent<MeshRenderer>();
            foreach(float pitch in new[]{-84,-22,0,10,30,55,85})
            {
                eye.localRotation=Quaternion.Euler(pitch,0,0);
                float closest=float.PositiveInfinity,worst=0;
                for(int i=0;i<=48;i++)
                {
                    game.suit.localPosition=rest-Vector3.up*(.24f-Mathf.Abs(24-i)*.01f);
                    game.Tools.Tick(1f/60);
                    closest=Mathf.Min(closest,grip.localPosition.z);
                    worst=Mathf.Max(worst,Gap());
                }
                Check(game.Tools.Carrying && glove.enabled && closest>.20f && worst<.005f,
                    $"Carried case on stairs at pitch {pitch}, minimum depth {closest:F3} m, worst cuff gap {worst:F4} m");
            }
            game.enabled=true;
            SceneManager.sceneLoaded+=Reload;
            SceneManager.LoadScene(game.gameObject.scene.buildIndex);
        }

        static void Reload(Scene scene,LoadSceneMode mode)
        {
            SceneManager.sceneLoaded-=Reload;
            var owner=Object.FindAnyObjectByType<Expedition>();
            owner.StartCoroutine(AfterReload(owner));
        }

        static IEnumerator AfterReload(Expedition game)
        {
            yield return null;
            yield return null;
            game.Rack.Tick(game,.5f);
            var crate=game.Rack.Interior.Find("Cradle 1/Transit case");
            Check(crate && crate.GetComponent<MeshFilter>().sharedMesh &&
                crate.GetComponent<MeshRenderer>().sharedMaterial,"Shared cargo hardware survives scene reload");
            SessionState.SetBool(Running,false);
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }
    }
}
