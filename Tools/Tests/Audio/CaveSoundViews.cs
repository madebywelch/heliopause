using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    // Copy beside CaveViews.cs on the Studio for the walk. The two streams
    // are concatenated JPEGs at 30 fps and interleaved stereo signed PCM16.
    public static partial class LookViews
    {
        [LookView("cave-sound")]
        static IEnumerator CaveSound(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            CaveQuiet();
            var tube=CaveOf(1,out _);
            yield return CaveArrive(tube,false);
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var image=new Texture2D(960,540,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"walk.mjpg"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"walk.pcm")));
            using var trace=new StreamWriter(Path.Combine(Folder,"walk.txt"));
            trace.WriteLine(AudioSettings.outputSampleRate);
            float master=AudioListener.volume;
            if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio renderer");
            AudioListener.volume=game.Settings.volume;
            try
            {
                for(int f=-60;f<330;f++)
                {
                    float d=Mathf.Lerp(-6,tube.length-11,f/329f);
                    float bob=.035f*Mathf.Cos(f*Mathf.PI/6);
                    var p=d<0 ? CaveTurf(tube,d,0,1.62f+bob) : CaveIn(tube,d,0,1.62f+bob);
                    var q=CaveIn(tube,d+4,0,Mathf.Lerp(1.45f,3.6f,Mathf.InverseLerp(17,24,d)));
                    var eye=Place(p.x,p.z,(float)p.y);
                    game.transform.position=eye-up*1.62f;
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(Place(q.x,q.z,(float)q.y)-eye,up));
                    game.eyes.fieldOfView=72;
                    CaveTick();
                    string step="";
                    if(f>=0 && f%12==0 && Physics.Raycast(eye,-up,out var hit,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        step=game.Feet.boots.Play(hit,f%24==0,.43f)?.name;
                    yield return Frames(1);
                    int count=AudioRenderer.GetSampleCountForCaptureFrame();
                    using(var buffer=new NativeArray<float>(2*count,Allocator.Temp))
                    {
                        if(count==0 || !AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing audio");
                        if(f>=0) foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    }
                    if(f<0) continue;
                    var place=game.weather.Surroundings;
                    var room=game.eyes.GetComponent<AudioReverbFilter>();
                    trace.WriteLine($"{f} {d:F1} {place.Cave:F2} {place.Hall:F2} {game.weather.StormSound.Exposure:F2} {(room && room.enabled ? room.decayTime : 0):F2} {step}");
                    Grab(image);
                    var jpg=image.EncodeToJPG(85);
                    film.Write(jpg,0,jpg.Length);
                }
            }
            finally
            {
                AudioRenderer.Stop();
                AudioListener.volume=master;
                UnityEngine.Object.Destroy(image);
                game.enabled=true;
            }
        }
    }
}
