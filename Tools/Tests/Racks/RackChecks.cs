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
            if(string.IsNullOrEmpty(output)) return;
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
            motor.enabled=false;
            game.transform.SetPositionAndRotation(new(1.737f,.05f,-3.65f),Quaternion.Euler(0,180,0));
            motor.enabled=true;
            var camera=game.eyes;
            camera.fieldOfView=55;
            var eye=camera.transform;
            eye.localRotation=Quaternion.Euler(20,0,0);
            var rack=game.Rack;
            var jobs=new Shipment[3];
            void Load(int capacity)
            {
                Check(game.Freight.Restore(jobs,1200,capacity),"Apply cargo to "+capacity+" rack(s)");
                rack.Tick(game,.5f);
                game.Tools.Tick(.5f);
                Physics.SyncTransforms();
            }

            bool Aim(int slot,Vector3 origin,out int offered,out FreightAction action)
            {
                var ray=new Ray(origin,FreightRack.Center(slot)-origin);
                return rack.Aim(game,ray,out offered,out action,out _);
            }

            Vector3 here=eye.position;
            Load(1);
            Check(Aim(0,here,out var selected,out _) && selected==-1,"Empty cradle gives no action");
            Check(!Aim(1,here,out _,out _),"Kestrel has no second slot");
            Check(!Aim(0,new(1.5f,1.6f,-5.85f),out _,out _),"Solid bulkhead blocks aim");
            var screen=new GameObject("Line of sight test");
            screen.transform.position=(here+FreightRack.Center(0))*.5f;
            screen.AddComponent<BoxCollider>().size=new(.5f,.5f,.01f);
            Physics.SyncTransforms();
            Check(!Aim(0,here,out _,out _),"Solid object blocks interaction inside the lobby");
            screen.SetActive(false);
            Object.Destroy(screen);
            Check(!FreightRack.WithinReach(new(1.7f,1.62f,-5.6f),0) &&
                !FreightRack.WithinReach(new(1.7f,1.62f,-1.2f),0) &&
                !FreightRack.WithinReach(new(2.75f,1.62f,-4.1f),0) &&
                !FreightRack.WithinReach(here,-1) && !FreightRack.WithinReach(here,3),
                "Remote validation rejects wrong side, distant, outside and invalid slots");
            var frame=game.weather.transform.Find("Hatch freight rack");
            float LockOffset(int i) => Mathf.Abs(frame.Find($"Cradle {i+1}/Locking dog").localPosition.x);
            Check(LockOffset(0)>.23f,"Open dogs clear the case");
            yield return null;
            Capture(camera,"Kestrel-open");
            for(int i=0;i<3;i++)
            {
                var job=jobs[i]=CourierManifest.Offer(0,1+i,(FreightKind)i);
                job.Id=(i+1).ToString("x32");
                job.Slot=i;
                job.Stage=FreightStage.Secured;
                job.LoadedOnce=true;
            }
            jobs[1].Condition=.59f;
            Load(3);
            Check(frame.GetComponentInChildren<Light>(),"Entry wash");
            Check(frame.Find("Cradle 3"),"Sounder hardware present");
            for(int i=0;i<3;i++)
            {
                Check(Aim(i,here,out selected,out var action) && selected==i && action==FreightAction.Release,
                    $"One unique release target for rack {i+1}");
                Check(Mathf.Abs(LockOffset(i)-.19f)<.001f,$"Rack {i+1} clamps reinforced edge");
                var crate=frame.Find("Cradle "+(i+1)).Find("Transit case");
                var bounds=crate.GetComponent<MeshFilter>().sharedMesh.bounds;
                Check(crate.gameObject.activeInHierarchy && (bounds.size-FreightCase.Size).magnitude<.001f &&
                    (crate.position-FreightRack.Center(i)).sqrMagnitude<.00001f,
                    $"Case envelope fits in rack {i+1} at {crate.position:F3}, {bounds.size:F4}");
                Check(crate.Find("Scored corner pads").gameObject.activeSelf==(i==1) &&
                    Mathf.Approximately(crate.Find("Shock witness").localScale.x,jobs[i].Condition),
                    $"Case {i+1} shows independent condition");
            }
            var boundsLeft=frame.Find("Cradle 2").GetComponent<Collider>().bounds;
            var boundsRight=frame.Find("Cradle 3").GetComponent<Collider>().bounds;
            var upper=frame.Find("Cradle 1").GetComponent<Collider>().bounds;
            Check(!boundsLeft.Intersects(boundsRight) && boundsLeft.max.y<.927f &&
                upper.min.y>.965f && upper.max.y<1.623f && upper.max.z< -4.92f,
                "Slots clear each other, rail, coat hooks and entry mat");
            yield return null;
            Capture(camera,"Sounder-loaded");
            jobs[1].Carrier=game.FreightPeer;
            jobs[1].Stage=FreightStage.Carried;
            Load(3);
            Check(game.Tools.Carrying && !frame.Find("Cradle 2").Find("Transit case").gameObject.activeSelf,
                "Released case moves from shelf to hand");
            Check(Aim(1,here,out selected,out var secure) && selected==1 && secure==FreightAction.Secure &&
                Aim(0,here,out selected,out _) && selected==-1,
                "Carried load can be secured only in its assigned slot");
            Check(LockOffset(1)>.23f && LockOffset(0)<.2f && LockOffset(2)<.2f,
                "Unloading one slot keeps adjoining dogs in place");
            yield return null;
            Capture(camera,"Carrying");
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
            eye.localRotation=Quaternion.Euler(20,0,0);
            jobs[1]=jobs[2]=null;
            Load(1);
            Check(!game.Tools.Carrying && !Aim(1,here,out _,out _) && !Aim(2,here,out _,out _),
                "Returning to Kestrel removes guest freight and extra slots");
            yield return null;
            Capture(camera,"Kestrel-loaded");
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
            var crate=game.weather.transform.Find("Hatch freight rack/Cradle 1/Transit case");
            Check(crate && crate.GetComponent<MeshFilter>().sharedMesh &&
                crate.GetComponent<MeshRenderer>().sharedMaterial,"Shared cargo hardware survives scene reload");
            SessionState.SetBool(Running,false);
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }
    }
}
