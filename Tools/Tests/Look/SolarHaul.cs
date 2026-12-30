using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("solar-haul")]
        static IEnumerator SolarHaul(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.Settings.music=0;
            Place(new Vector3(5,0,-16),-32);
            yield return Frames(60);
            if(!game.ToggleCargoRamp(true)) throw new InvalidOperationException("Ramp unavailable");
            yield return Frames(260);
            var cargo=game.Cargo;
            var crane=cargo.Crane;
            if(!cargo.TryPutSolar()) throw new InvalidOperationException("Transfer occupied");
            var eye=cargo.Solar.Foot+cargo.Solar.Pose.rotation*ShipCargo.ArrayLift.Ring;
            crane.Settle(new CranePose { At=new Vector2(0,DrayCrane.Least.y),Drop=DrayCrane.Seat-eye.y });
            Fresh();
            game.enabled=false;
            game.eyes.fieldOfView=49;
            var from=new Vector3(3.9f,.48f,-15.2f);
            var target=new Vector3(0,.78f,-10.5f);
            var prior=AudioListener.volume;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"solar-film.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"solar-audio.txt")));
            File.WriteAllText(Path.Combine(Folder,"solar-rate.txt"),AudioSettings.outputSampleRate.ToString());
            if(!AudioRenderer.Start()) throw new InvalidOperationException("Audio unavailable");
            AudioListener.volume=game.Settings.volume;
            try
            {
                for(int i=-36;i<156;i++)
                {
                    if(i==8)
                    {
                        if(!cargo.Hoist(ShipCargo.ArraySerial,true)) throw new InvalidOperationException("Missed eye");
                        game.sounds.Cargo(true);
                    }
                    if(i>=8) crane.Push=i<66 ? Vector3.up : Vector3.forward;
                    cargo.Tick(game,1f/30);
                    var look=target+Vector3.forward*Mathf.SmoothStep(0,1.5f,(i-60)/96f);
                    game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(look-from));
                    yield return Frames(1);
                    int count=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var buffer=new NativeArray<float>(2*count,Allocator.Temp);
                    if(count>0 && AudioRenderer.Render(buffer) && i>=0)
                        foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    if(i<0) continue;
                    if(i==62) Save("solar-haul");
                    Grab(image);
                    var jpg=image.EncodeToJPG(92);
                    film.Write(jpg,0,jpg.Length);
                }
            }
            finally
            {
                AudioRenderer.Stop();
                AudioListener.volume=prior;
                UnityEngine.Object.Destroy(image);
                game.enabled=true;
            }
        }
    }
}
