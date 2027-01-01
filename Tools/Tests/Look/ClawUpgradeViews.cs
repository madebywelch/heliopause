using System;
using Tool=Heliopause.Inventory.Tool;
using System.Collections;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        static IEnumerator AimClawAtIron(Vector3 spot,Instruments hud,Action<float,float> aimed)
        {
            var (flat,yaw)=ClawLight();
            Place(spot,0);
            yield return Frames(60);
            yield return TakeMultiTool();
            SetMode(HeldTools.ClawMode.Dig);
            if(!hud.StarterRock(out var bed)) throw new InvalidOperationException("No iron mark");
            var eye=game.eyes.transform;
            Place(bed-flat*Vector3.forward*3,yaw);
            yield return Frames(120);
            bool ready=false;
            float pitch=0;
            for(int i=0;i<12 && !ready;i++)
            {
                var way=Quaternion.Euler(0,i*30,0)*flat*Vector3.forward;
                Place(bed-way*3,0);
                yield return Frames(25);
                if(!game.weather.Islands.VisibleIron(eye.position,bed,6,out var face)) continue;
                var ray=face-eye.position;
                if(ray.magnitude<1.65f || ray.magnitude>5) continue;
                yaw=Mathf.Atan2(ray.x,ray.z)*Mathf.Rad2Deg;
                pitch=-Mathf.Asin(ray.normalized.y)*Mathf.Rad2Deg;
                Face(yaw,pitch);
                yield return Frames(24);
                ready=game.Cutter.Mining.Aimed;
                Debug.Log($"LOOK pace {game.Pack.HeldFit} iron {face:F3} from {eye.position:F3} aimed {ready}");
            }
            if(!ready) throw new InvalidOperationException("No clear iron");
            aimed(yaw,pitch);
        }

        [LookView("claw-progress")]
        static IEnumerator ClawProgress(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Pack.Reset();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            var prior=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/30;
            var cutter=game.Cutter;
            var store=game.Pack.Store;
            IEnumerator Hold(bool down,int frames)
            {
                Squeeze(down?MouseButton.Left:null);
                Press();
                yield return Frames(frames);
            }
            IEnumerator Cut(string name,Func<float> progress)
            {
                yield return Hold(true,6);
                float before=progress();
                yield return Hold(false,3);
                float paused=progress();
                yield return Hold(true,2);
                float resumed=progress();
                Debug.Log($"LOOK {name} before {before:F3} paused {paused:F3} resumed {resumed:F3}");
                if(before<=0 || paused<before || resumed<=paused) throw new InvalidOperationException(name+" lost cut");
                for(int i=0;i<36 && progress()<.64f;i++) yield return Frames(1);
                if(progress()<.64f) throw new InvalidOperationException(name+" stopped");
                Save(name);
                yield return Hold(false,14);
            }
            float yaw=0,pitch=0;
            yield return AimClawAtIron(spot,hud,(y,p)=>{ yaw=y; pitch=p; });
            var rock=game.transform.position;
            foreach(var fit in new[]{ClawFit.Basic,ClawFit.Upgraded})
            {
                string name=fit.ToString().ToLowerInvariant();
                store.Slots[6].Charge=(int)fit;
                store.Revision++;
                Place(rock,yaw);
                Face(yaw,pitch);
                yield return Frames(50);
                if(game.Pack.HeldFit!=fit || !cutter.Mining.Aimed) throw new InvalidOperationException(name+" iron");
                yield return Cut(name+"-iron",()=>cutter.Mining.Progress);

                var (flat,heading)=ClawLight();
                Place(spot-flat*Vector3.forward*5+flat*Vector3.right*(fit==ClawFit.Basic?0:4),heading);
                Face(heading,32);
                yield return Frames(60);
                yield return Hold(true,12);
                if(cutter.Doing!=GroundTool.Work.Take || cutter.Mining.Active) throw new InvalidOperationException(name+" soil");
                Save(name+"-soil");
                yield return Hold(false,15);

                bool ready=false;
                foreach(var tree in UnityEngine.Object.FindObjectsByType<FloraTrunk>()
                    .Where(t=>t.shape.enabled && t.field.CanCut(t))
                    .OrderBy(t=>(t.transform.position-spot).sqrMagnitude).Take(12))
                {
                    if(!tree) continue;
                    var root=tree.transform.position;
                    Place(root-flat*Vector3.forward*2.3f,heading);
                    yield return Frames(18);
                    Look(root+Vector3.up*1.1f);
                    yield return Frames(15);
                    ready=cutter.TreePrompt?.Contains("Fell")==true;
                    if(ready) break;
                }
                if(!ready) throw new InvalidOperationException("No reachable trunk");
                yield return Cut(name+"-tree",()=>cutter.TreeProgress);
            }
            Time.captureDeltaTime=prior;
        }

        [LookView("claw-upgrade")]
        static IEnumerator ClawUpgrade(Vector3 spot,Vector3 light)
        {
            void Check(bool ok,string label)
            {
                if(!ok) throw new InvalidOperationException(label);
                Debug.Log("LOOK pace PASS "+label);
            }
            yield return Home();
            game.Settings.music=0;
            game.Pack.Reset();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=false;
            var (flat,yaw)=ClawLight();
            float pitch=0;
            yield return AimClawAtIron(spot,hud,(y,p)=>{ yaw=y; pitch=p; });
            var pack=game.Pack;
            var store=pack.Store;
            var goods=game.Goods;
            var index=Print.Row(Tool.Grip)-1;
            game.BeginQuests(null);
            Check(!goods.Knows(Print.Table[index]) && !goods.Begin(index),"no upgrade before lamp");
            store.Add(Tool.Lamp);
            Check(goods.Knows(Print.Table[index]),"upgrade after lamp");
            bool free=game.Home.Ledger.Creative;
            game.Home.Ledger.Creative=false;
            int steel=store.Holds(Tool.Steel);
            Check(goods.Begin(index) && store.Holds(Tool.Steel)==steel-1,"paid one steel");
            yield return Until("multi-tool upgrade",()=>goods.State.Finished,1200);
            game.Home.Ledger.Creative=free;
            float prior=Time.captureDeltaTime, volume=AudioListener.volume;
            Time.captureDeltaTime=1f/30;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"pace.mjpeg.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"pace.pcm.txt")));
            if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio");
            AudioListener.volume=game.Settings.volume;
            Debug.Log($"LOOK pace sample rate {AudioSettings.outputSampleRate}");
            try
            {
                var rock=game.transform.position;
                float rockYaw=yaw, rockPitch=pitch;
                for(int shot=0;shot<4;shot++)
                {
                    if(shot==2)
                    {
                        Check(goods.Take() && !goods.Knows(Print.Table[index]) && !goods.Begin(index),"upgrade disappears");
                        yaw=rockYaw;
                        pitch=rockPitch;
                        Place(rock,yaw);
                    }
                    bool ore=shot%2==0;
                    if(ore)
                    {
                        var fit=shot==0?ClawFit.Basic:ClawFit.Upgraded;
                        Check(pack.HeldFit==fit,"held "+fit);
                        var save=new JourneyRecord();
                        pack.Capture(save);
                        var restored=new Inventory();
                        restored.Restore(JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(save)));
                        Check(restored.At(6).Fit==fit && restored.At(6).Valid,"save "+fit);
                        save.Pack[6].Charge=0;
                        restored.Restore(JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(save)));
                        Check(restored.At(6).Fit==ClawFit.Original && restored.At(6).Item==Tool.Grip,"old claw");
                        using var bytes=new MemoryStream();
                        pack.CaptureGear(game).Write(new BinaryWriter(bytes));
                        bytes.Position=0;
                        Check(CrewGear.State.Read(new BinaryReader(bytes),out var friend) && friend.Fit==fit,"crew "+fit);
                        using var other=game.Tools.TakeClaw(game.transform);
                        other.Root.gameObject.SetActive(false);
                        other.Fit(friend.Fit);
                        Debug.Log($"LOOK pace {fit} crew {bytes.Length} bytes nose {other.Open} degrees");
                    }
                    else
                    {
                        (flat,yaw)=ClawLight();
                        pitch=36;
                        Place(spot-flat*Vector3.forward*5+flat*Vector3.right*(shot==1?0:3),yaw);
                    }
                    // The first bite removes the exposed piece. Allow time for
                    // the second pass to clear soil and catch the vein below.
                    int serial=game.Cutter.Mining.Serial;
                    for(int f=-60;f<90;f++)
                    {
                        Face(yaw,pitch);
                        bool hold=f>=18 && (ore?game.Cutter.Mining.Serial==serial && f<75:f<63);
                        Squeeze(hold?MouseButton.Left:null);
                        Press();
                        yield return Frames(1);
                        int n=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var samples=new NativeArray<float>(2*n,Allocator.Temp);
                        if(n>0) AudioRenderer.Render(samples);
                        if(f<0) continue;
                        foreach(float s in samples) sound.Write((short)Mathf.Clamp(s*32767,-32768,32767));
                        Grab(image);
                        film.Write(image.EncodeToJPG(94));
                        if(f==12 && ore) Save("claw-"+pack.HeldFit);

                        if(f%10==0 || ore && hold)
                            Debug.Log($"LOOK pace {shot} {f} piece {game.Cutter.Mining.Serial} progress {game.Cutter.Mining.Progress:F2} fill {game.Cutter.Level*40:F2} speed {game.Cutter.CutSpeed:F3} {game.Cutter.Doing}");
                    }
                }
            }
            finally
            {
                Squeeze(null);
                Press();
                AudioRenderer.Stop();
                AudioListener.volume=volume;
                Time.captureDeltaTime=prior;
                UnityEngine.Object.Destroy(image);
            }
        }
    }
}
