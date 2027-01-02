using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("shaft-layers")]
        static IEnumerator ShaftLayers(Vector3 spot,Vector3 light)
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
            var site=tool.ShaftFeet;
            float prior=Time.captureDeltaTime, volume=AudioListener.volume;
            Time.captureDeltaTime=1f/24;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            try
            {
                foreach(var (name,profile) in new[]{("A1",GroundTool.Profile.Today),
                    ("B1",GroundTool.Profile.Basalt),("C1",GroundTool.Profile.Deep)})
                {
                    Place(spot,yaw);
                    tool.FreshShaft(profile);
                    yield return Frames(60);
                    Place(start,yaw);
                    Face(yaw,85);
                    yield return Frames(48);
                    double top=tool.ShaftFeet.y;
                    Debug.Log($"LOOK shaft {name} start {tool.ShaftFeet} audio {AudioSettings.outputSampleRate}");
                    string path=Path.Combine(Folder,name);
                    using var film=File.Create(path+".mjpeg.txt");
                    using var sound=new BinaryWriter(File.Create(path+".pcm.txt"));
                    using var log=new StreamWriter(path+".csv");
                    log.WriteLine("frame,feetDepth,layer,metresPerSecond,work");
                    if(!AudioRenderer.Start()) throw new InvalidOperationException("Missing audio renderer");
                    AudioListener.volume=game.Settings.volume;
                    try
                    {
                        for(int frame=0;frame<240;frame++)
                        {
                            Face(yaw,85);
                            Squeeze(MouseButton.Left);
                            Press();
                            yield return Frames(1);
                            int n=AudioRenderer.GetSampleCountForCaptureFrame();
                            using var samples=new NativeArray<float>(2*n,Allocator.Temp);
                            if(n==0 || !AudioRenderer.Render(samples)) throw new InvalidOperationException("Missing audio");
                            foreach(float s in samples) sound.Write((short)Mathf.Clamp(s*32767,-32768,32767));
                            Grab(image);
                            film.Write(image.EncodeToJPG(91));
                            log.WriteLine(FormattableString.Invariant($"{frame},{top-tool.ShaftFeet.y:F3},{tool.FaceLayer},{tool.CutSpeed:F3},{tool.Doing}"));
                        }
                    }
                    finally
                    {
                        Squeeze(null);
                        Press();
                        AudioRenderer.Stop();
                    }
                    yield return Frames(48);
                    yield return Until("shaft settled",()=>GroundJudge.Idle && DugGround.Idle,600);
                }
                Place(spot,yaw);
                tool.ShaftChecks(site);
            }
            finally
            {
                AudioListener.volume=volume;
                Time.captureDeltaTime=prior;
                UnityEngine.Object.Destroy(image);
            }
        }
    }
}
