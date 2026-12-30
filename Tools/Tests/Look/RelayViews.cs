using System;
using System.Collections;
using System.IO;
using UnityEngine;
using Unity.Collections;
using UnityEditor.Media;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        // HELIOPAUSE_SHIP=Kestrel HELIOPAUSE_LOOK_SIZE=1280x720
        // HELIOPAUSE_RELAY_FILM=1 records the same hand controls with sound.
        [LookView("relay-release")]
        static IEnumerator RelayRelease(Vector3 spot,Vector3 light)
        {
            deadline+=1200;
            game.GetComponent<Instruments>().enabled=true;
            Helmet(false);
            Lit(48,121);
            yield return Out(new Vector3(14,3,-10));
            yield return Turn(()=>new Vector3(1,-3,3),45);
            Expect(game.Manifest.Box(game.FreightPeer,true),"satellite in hand");
            yield return Frames(35);
            Note("satellite in hand");
            Time.captureDeltaTime=1f/24;
            int before=game.Satellites.Count;
            bool movie=Environment.GetEnvironmentVariable("HELIOPAUSE_RELAY_FILM")=="1";
            using var film=movie?new MediaEncoder(Path.Combine(Folder,"relay.mp4"),
                new VideoTrackAttributes { width=1280,height=720,frameRate=new MediaRational(24),includeAlpha=false },
                new AudioTrackAttributes { sampleRate=new MediaRational(AudioSettings.outputSampleRate),channelCount=2 }):null;
            var image=movie?new Texture2D(1280,720,TextureFormat.RGBA32,false):null;
            float volume=AudioListener.volume;
            if(movie)
            {
                if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio renderer");
                AudioListener.volume=game.Settings.volume;
            }
            try
            {
                for(int i=0;i<168;i++)
                {
                    if(i is >=10 and <34 or >=40 and <64 or >=70 and <81) Press(Key.L);
                    else if(i is >=90 and <106) Press(Key.G);
                    else Press();
                    yield return Frames(1);
                    if(i is 34 or 65 or 85 or 105)
                    {
                        var hands=game.RelayHands;
                        Log($"satellite {i} left {hands?.Left} right {hands?.Right} tilt {hands?.Tilt} {hands?.Power} {hands?.Action} {hands?.Prediction}");
                    }
                    if(!movie)
                    {
                        if(i==86) Save("satellite-in-hand");
                        continue;
                    }
                    int samples=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var buffer=new NativeArray<float>(2*samples,Allocator.Temp);
                    if(!AudioRenderer.Render(buffer) || !film.AddSamples(buffer)) throw new InvalidOperationException("Missing sound");
                    var prior=RenderTexture.active;
                    var copy=RenderTexture.GetTemporary(image.width,image.height,0,RenderTextureFormat.ARGB32);
                    if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(GameViewTarget(),copy,new Vector2(1,-1),Vector2.up);
                    else Graphics.Blit(GameViewTarget(),copy);
                    RenderTexture.active=copy;
                    image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);
                    RenderTexture.active=prior;
                    RenderTexture.ReleaseTemporary(copy);
                    if(!film.AddFrame(image)) throw new InvalidOperationException("Missing video frame");
                }
            }
            finally
            {
                if(movie) AudioRenderer.Stop();
                AudioListener.volume=volume;
                if(image) UnityEngine.Object.Destroy(image);
            }
            Expect(game.Manifest.CarriedBy(game.FreightPeer)==null && game.Satellites.Count==before+1,"released once");
            var satellite=game.Satellites[before];
            var record=JsonUtility.FromJson<SatelliteRecord>(JsonUtility.ToJson(satellite.Capture()));
            var restored=new Heliopause.Satellite(record);
            Expect(record.Valid && restored.Open && !restored.Lost && restored.Panels==satellite.Panels &&
                restored.Normal==satellite.Normal && restored.Path.RelativeVelocity.Equals(satellite.Path.RelativeVelocity),"satellite save round trip");
            Log($"satellite {record.Id} released, restored {record.Charge} J at {restored.Path.Altitude:F1} m");
        }
    }
}
