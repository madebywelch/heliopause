using System;
using System.Collections;
using System.IO;
using UnityEngine;
using Unity.Collections;
using UnityEditor.Media;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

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
            var sun=SolarSystem.At(game.Path.BarycentricPosition,game.Path.Epoch).PlanetDirection;
            var away=Quaternion.Inverse(game.Rotation)*game.Path.Local(-sun);
            var aim=Vector3.RotateTowards(away,Vector3.down,19*Mathf.Deg2Rad,0);
            yield return Turn(()=>game.eyes.transform.position+aim,110);
            bool recover=Environment.GetEnvironmentVariable("HELIOPAUSE_RELAY_CATCH")=="1";
            if(!recover) Expect(game.Manifest.Box(game.FreightPeer,true),"satellite in hand");
            yield return Frames(35);
            Note(recover?"satellite recovery":"satellite in hand");
            yield return FilmRelay(recover:recover,checkPointing:true);
        }

        static IEnumerator FilmRelay(Gamepad pad=null,bool recover=false,bool checkPointing=false)
        {
            Time.captureDeltaTime=1f/24;
            int before=game.Satellites.Count;
            if(recover)
            {
                var path=game.Path;
                var eye=game.eyes.transform;
                var point=path.RelativePosition+path.Inertial(game.Rotation*(eye.position+eye.forward));
                var motion=path.RelativeVelocity+path.Inertial(game.Rotation*game.Walk.Velocity);
                var body=new Heliopause.Satellite(new SatelliteRecord {
                    Id=37, Home=9, World=path.World, Epoch=path.Epoch, Position=point,
                    Velocity=motion+path.Inertial(game.Rotation*eye.right*2), Charge=18000,
                    Open=true, GasUsed=Heliopause.Satellite.Tank, Spin=120, SpinStart=path.Epoch, Normal=path.PlanetFrame(game.Rotation*(-eye.forward))
                });
                game.Satellites.Add(body);
                Press(Key.G);
                yield return Frames(1);
                Expect(body.Spin==120 && game.RelayHands==null,"fast pass cannot be caught");
                body.Path.Moor(point,motion);
                Press();
                yield return Frames(2);
            }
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
                for(int i=0;i<300;i++)
                {
                    bool leaf=i is >=10 and <34 or >=40 and <64;
                    bool push=i is >=90 and <92;
                    if(recover && i<70)
                    {
                        if(i==40) Press(Key.G);
                        else Press();
                    }
                    else if(pad!=null)
                    {
                        var state=new GamepadState();
                        if(leaf) state=state.WithButton(GamepadButton.LeftStick);
                        if(push) state=state.WithButton(GamepadButton.RightStick);
                        InputSystem.QueueStateEvent(pad,state);
                        InputSystem.Update();
                    }
                    else if(leaf) Press(Key.L);
                    else if(push) Press(Key.G);
                    else Press();
                    yield return Frames(1);
                    if(recover && i==34) Expect(game.Satellites[before].Spin==120,"proximity leaves spin alone");
                    if(recover && i==65) Expect(game.RelayHands?.Caught==game.Satellites[before] &&
                        game.RelayHands.Caught.Spin==0,"deliberate catch steadies the same body");
                    if(i is 34 or 65 or 85 or 105)
                    {
                        var hands=game.RelayHands;
                        Log($"satellite {i} left {hands?.Left} right {hands?.Right} {hands?.Power} {hands?.Action} {hands?.Prediction}");
                    }
                    if(!movie)
                    {
                        if(i==86) Save("satellite-in-hand");
                        continue;
                    }
                    int samples=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var buffer=new NativeArray<float>(2*samples,Allocator.Temp);
                    if(!AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing sound");
                    // The suit recording peaks at -32 dB. Lift only the exported mix.
                    var mix=buffer;
                    for(int j=0;j<mix.Length;j++) mix[j]=Mathf.Clamp(mix[j]*16,-1,1);
                    if(!film.AddSamples(buffer)) throw new InvalidOperationException("Missing soundtrack");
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
                restored.Capture().GasUsed==record.GasUsed && restored.Spin==satellite.Spin &&
                restored.Normal==satellite.Normal && restored.Path.RelativeVelocity.Equals(satellite.Path.RelativeVelocity),"satellite save round trip");
            if(recover)
            {
                Expect(game.RelayHands==null && record.Id==37 && record.Home==9 && record.Spin==0 &&
                    record.Charge is >17000 and <19000 && record.Panels.z==0 && record.GasUsed==Heliopause.Satellite.Tank,"catch preserves battery and empty tank");
                record.BrokenLeaf=true;
                Expect(new Heliopause.Satellite(record).PanelFraction==.5,"one surviving leaf gives half power");
                record.BrokenRight=true;
                var broken=new Heliopause.Satellite(record);
                broken.Advance(record.Epoch+1,1);
                Expect(broken.BrokenLeaf && broken.BrokenRight && Math.Abs(broken.Charge-record.Charge+12)<.001,"broken circuit draws radio load only");
                yield break;
            }
            if(!checkPointing) yield break;
            var struck=record;
            struck.Spin=360;
            struck.SpinStart=struck.Epoch;
            struck.SpinAxis=struck.Across;
            struck.GasUsed=0;
            var tumble=new Heliopause.Satellite(struck);
            tumble.Advance(record.Epoch+60,60);
            Expect(tumble.Capture().GasUsed==Heliopause.Satellite.Tank && tumble.Spin is >140 and <142,
                "hard impact exhausts the tank");
            restored.Advance(record.Epoch+60,60);
            Expect(restored.Spin==0 && restored.Capture().GasUsed>0 &&
                Vector3.Angle(restored.Normal,SolarSystem.At(restored.Path.BarycentricPosition,restored.Path.Epoch).PlanetDirection)<2 &&
                restored.Path.RelativeVelocity.Equals(tumble.Path.RelativeVelocity) &&
                restored.Path.RelativePosition.Equals(tumble.Path.RelativePosition),"pointing without changing orbit");
            Log($"satellite {record.Id} released, spent {record.GasUsed} g, spin {record.Spin}, restored {record.Charge} J at {restored.Path.Altitude:F1} m");
        }
    }
}
