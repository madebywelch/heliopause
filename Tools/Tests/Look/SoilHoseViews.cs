using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("hose-heat")]
        static IEnumerator HoseHeat(Vector3 spot,Vector3 light) => RecordHose(spot,null);

        [LookView("hose-full")]
        static IEnumerator HoseFull(Vector3 spot,Vector3 light) => RecordHose(spot,new DigViews.FullHose());

        static IEnumerator RecordHose(Vector3 spot,DigViews.FullHose full)
        {
            deadline+=900;
            yield return Home();
            game.Settings.music=0;
            game.Pack.Reset();
            Helmet(false);
            game.GetComponent<Instruments>().enabled=false;
            var (flat,yaw)=ClawLight();
            var start=spot-flat*Vector3.forward*5;
            Place(start,yaw);
            yield return Frames(60);
            yield return TakeMultiTool();
            SetMode(HeldTools.ClawMode.Dig);
            var tool=game.Cutter;
            float prior=Time.captureDeltaTime, volume=AudioListener.volume;
            Time.captureDeltaTime=1f/24;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            try
            {
                string name=full==null?"heat":"spill";
                if(full!=null) tool.NearlyFull();
                Face(yaw,full==null?85:48);
                yield return Frames(48);
                float top=game.transform.position.y;
                Debug.Log($"LOOK shaft {name} start {top} audio {AudioSettings.outputSampleRate}");
                string path=Path.Combine(Folder,name);
                using var film=File.Create(path+".mjpeg.txt");
                using var sound=new BinaryWriter(File.Create(path+".pcm.txt"));
                using var log=new StreamWriter(path+".csv");
                log.WriteLine(full==null?"frame,feetDepth,glow,work":"frame,held,work,flow,grains");
                if(!AudioRenderer.Start()) throw new InvalidOperationException("Missing audio renderer");
                AudioListener.volume=game.Settings.volume;
                try
                {
                    for(int frame=0;frame<(full==null?312:234);frame++)
                    {
                        if(full==null) Face(yaw,85);
                        else if(frame<100) Face(yaw+Mathf.SmoothStep(0,44,frame/100f),48);
                        else
                        {
                            // The bottom can be beyond reach. Pour on the bank and dig into the mound.
                            float turn=Mathf.SmoothStep(0,1,(frame-100)/29f);
                            Face(yaw+44+80*turn,48-15*turn);
                        }
                        Squeeze(full==null?MouseButton.Left:full.Trigger(frame));
                        Press();
                        yield return Frames(1);
                        int n=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var samples=new NativeArray<float>(2*n,Allocator.Temp);
                        if(n==0 || !AudioRenderer.Render(samples)) throw new InvalidOperationException("Missing audio");
                        foreach(float s in samples) sound.Write((short)Mathf.Clamp(s*32767,-32768,32767));
                        Grab(image);
                        film.Write(image.EncodeToJPG(91));
                        if(full!=null) full.Observe(tool,frame,log);
                        else log.WriteLine(FormattableString.Invariant($"{frame},{top-game.transform.position.y:F3},{tool.HeatGlow:F3},{tool.Doing}"));
                    }
                    full?.Check();
                }
                finally
                {
                    Squeeze(null);
                    Press();
                    AudioRenderer.Stop();
                }
            }
            finally
            {
                AudioListener.volume=volume;
                Time.captureDeltaTime=prior;
                UnityEngine.Object.Destroy(image);
            }
        }

        [LookView("hose-descent")]
        static IEnumerator HoseDescent(Vector3 spot,Vector3 light)
        {
            yield return Home();
            game.Settings.music=0;
            game.Pack.Reset();
            Helmet(false);
            game.GetComponent<Instruments>().enabled=false;
            Vector3 start=default;
            float yaw=0;
            yield return DigViews.Approach(game,(p,a)=>{ start=p; yaw=a; });
            var forward=Quaternion.Euler(0,yaw,0)*Vector3.forward;
            var side=Vector3.Cross(Vector3.up,forward);
            Place(start+side*6,yaw);
            yield return Frames(120);
            game.Pack.Store.Clear();
            game.Pack.Store.Slots[6]=ItemStack.Of(Inventory.Tool.Grip);
            game.Pack.Store.Revision++;
            yield return Frames(10);
            yield return Grip(Inventory.Tool.Grip);
            SetMode(HeldTools.ClawMode.Dig);
            Face(yaw,62);
            yield return Frames(45);
            float prior=Time.captureDeltaTime, volume=AudioListener.volume;
            Time.captureDeltaTime=1f/24;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"descent.mjpeg.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"descent.pcm.txt")));
            if(!AudioRenderer.Start()) throw new InvalidOperationException("Missing audio renderer");
            AudioListener.volume=game.Settings.volume;
            try
            {
                for(int f=0;f<624;f++)
                {
                    if(f==96 || f==480)
                    {
                        Squeeze(null);
                        Press();
                        Place(f==96?start:start-side*6,yaw);
                        Face(yaw,f==96?24:32);
                        for(int j=0;j<36;j++)
                        {
                            if(f==96 && j<14 && j%2==0) Press(Key.RightBracket);
                            else if(f==480 && j==8) Press(Key.R);
                            else Press();
                            yield return Frames(1);
                            int skip=AudioRenderer.GetSampleCountForCaptureFrame();
                            using var discarded=new NativeArray<float>(2*skip,Allocator.Temp);
                            if(skip>0) AudioRenderer.Render(discarded);
                        }
                    }
                    float along=Vector3.Dot(game.transform.position-start,forward);
                    float turn=Mathf.SmoothStep(0,1,(f-298)/36f);
                    bool walk=f>=102 && f<290 && along<14.5f || f>=335 && f<480 && along>-.5f || f>=490;
                    bool dig=f is >=18 and <23 or >=40 and <76 or >=184 and <285 or >=494 and <606;
                    Face(yaw+(f>=480?0:180*turn),f<96?62:f<480?Mathf.Lerp(23,-16,turn):32);
                    Squeeze(dig?MouseButton.Left:null);
                    if(walk) Press(Key.W); else Press();
                    yield return Frames(1);
                    int count=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var samples=new NativeArray<float>(2*count,Allocator.Temp);
                    if(count==0 || !AudioRenderer.Render(samples)) throw new InvalidOperationException("Missing audio");
                    foreach(float sample in samples) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    Grab(image);
                    film.Write(image.EncodeToJPG(91));
                    if(f%24==0) Debug.Log($"LOOK hose {f} travel {along:F1} height {game.transform.position.y-start.y:F1} width {2*game.Cutter.Brush:F1} {game.Cutter.Doing}");
                    if(f==16) Save("hose-bite");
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
