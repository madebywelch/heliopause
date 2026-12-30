using System;
using System.Collections;
using System.IO;
using UnityEngine;
using math=Unity.Mathematics.math;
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
            foreach(float speed in new[]{.5f,2f})
            {
                var orbit=new Orbit(0,0,0);
                double low=orbit.Altitude;
                orbit.Thrust(Vector3.forward*speed);
                double rise=orbit.Apsides().high-low;
                Log($"relay prograde {speed} m/s at {low:F0} m raises far side {rise:F1} m");
                Expect(Math.Abs(rise/speed-4600)<200,"prograde orbit change");
            }
            foreach(float speed in new[]{.05f,2f,60f})
            {
                var orbit=new Orbit(0,0,0);
                var target=new Satellite(1,0,orbit,Vector3.back,true) { Across=Vector3.right, Panels=new(1,1,0) };
                SatelliteSuit SuitAt(float distance) => new(orbit,Quaternion.identity,
                    new Vector3(speed==2?.56f:0,-1,distance),Quaternion.identity,Vector3.forward*speed);
                float touch=speed==2?.143f-.44f:-.5f;
                var start=SuitAt(touch-speed*.02f);
                orbit.Advance(.04);
                Expect(target.Bump(start,SuitAt(touch+speed*.02f),out var reaction),"swept suit contact");
                var free=new Orbit(0,0,0);
                free.Advance(target.Path.Epoch-free.Epoch);
                var kick=target.Path.RelativeVelocity-free.RelativeVelocity;
                Log($"relay suit {speed} m/s kick {math.length(kick):F4} recoil {reaction.magnitude:F4} spin {target.Spin:F3}");
                Expect(!target.BrokenLeaf && !target.BrokenRight && math.length(20*kick+128*(Unity.Mathematics.double3)(Unity.Mathematics.float3)reaction)<.001 &&
                    (speed==2?target.Spin>0:target.Spin==0),"suit momentum and torque");
            }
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

        static IEnumerator FilmRelay(Gamepad pad=null,bool recover=false,bool checkPointing=false,bool folded=false,bool flight=false)
        {
            bool bump=checkPointing && !recover;
            Orbit coast=null;
            float departure=Suit.magnitude;
            int hit=-1;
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
                for(int i=0;i<(flight?480:300);i++)
                {
                    bool leaf=!folded && i is >=10 and <34 or >=40 and <64;
                    bool release=i==90;
                    if(recover && i<70)
                    {
                        if(i==40) Press(Key.G);
                        else if(i==67) Press(Key.L);
                        else Press();
                    }
                    else if(pad!=null)
                    {
                        var state=new GamepadState();
                        if(leaf) state=state.WithButton(GamepadButton.LeftStick);
                        if(release) state=state.WithButton(GamepadButton.RightStick);
                        InputSystem.QueueStateEvent(pad,state);
                        InputSystem.Update();
                    }
                    else if(leaf) Press(Key.L);
                    else if(release) Press(Key.G);
                    else if(flight)
                    {
                        if(i is >=114 and <158) Press(Key.S);
                        else if(i is >=158 and <190) Press(Key.LeftShift);
                        else if(i is 265 or 301 or 424) Press(Key.M);
                        else if(i is >=312 and <338 && hit<0) Press(Key.W);
                        else Press();
                    }
                    else if(bump && i is >=109 and <143) Press(Key.S);
                    else if(bump && i is >=143 and <166) Press(Key.LeftShift);
                    else if(bump && i is >=175 and <227) Press(Key.W);
                    else if(bump && i>=227) Press(Key.LeftShift);
                    else Press();
                    yield return Frames(1);
                    if(i==92) Expect(game.RelayHands==null && game.Satellites.Count==before+1,"one press lets go");
                    if(flight && i>=92)
                    {
                        var body=game.Satellites[before];
                        var at=Quaternion.Inverse(game.Rotation)*game.Path.Local(body.PositionNow-game.Path.RelativePosition);
                        var gap=Vector3.Distance(game.eyes.transform.position,at);
                        var sun=SolarSystem.At(body.Path.BarycentricPosition,body.Path.Epoch).PlanetDirection;
                        float angle=Vector3.Angle(body.Normal,sun);
                        if(i==92) coast=body.Path.Preview();
                        coast.Propagate(body.Path.Epoch-coast.Epoch,.5,body.Path.Epoch);
                        double kick=math.distance(coast.RelativeVelocity,body.Path.RelativeVelocity);
                        if(hit<0 && kick>.1) hit=i;
                        if(i is 107 or 260 or 423 || i==hit)
                            Log($"flight {i} range {Suit.magnitude:F2} gap {gap:F3} speed {Pace.magnitude:F3} angle {angle:F2} spin {body.Spin:F2} kick {kick:F4} gas {body.Capture().GasUsed:F3} apsides {body.Path.Apsides()} {game.CatchPrompt}");
                        if(i==107) Expect(body.Open && gap<.85f && Pace.magnitude<.05f && angle>10,"open without recoil");
                        if(i==260) Expect(gap>1 && Suit.magnitude<departure && kick<.001 && angle<2 && body.Spin==0 && body.NeedsGas,"sun tracking during return");
                        if(i==280)
                        {
                            Expect(game.Map.Open && game.Map.FocusedWorld==game.Path.World,"map before impact");
                            Save("orbit-before");
                        }
                    }
                    if(!flight && i is 92 or 107 or 165 or 205 or 226 or 250 or 291)
                    {
                        var body=game.Satellites[before];
                        var at=Quaternion.Inverse(game.Rotation)*game.Path.Local(body.PositionNow-game.Path.RelativePosition);
                        float gap=Vector3.Distance(game.eyes.transform.position,at);
                        Log($"relay {i} gap {gap:F3} suit {game.Walk.Velocity.magnitude:F3} spin {body.Spin:F3} spin epoch {body.SpinStart:F3} apsides {body.Path.Apsides()}");
                        if(i==107 && (recover || bump)) Expect(gap<.85f && game.Walk.Velocity.magnitude<.05f,"no release recoil");
                        if(i==92) coast=body.Path.Preview();
                        if(bump && i is 165 or 291)
                        {
                            // Sun tracking changes SpinStart even without a collision.
                            coast.Propagate(body.Path.Epoch-coast.Epoch,.5,body.Path.Epoch);
                            double kick=math.distance(coast.RelativeVelocity,body.Path.RelativeVelocity);
                            if(i==165) Expect(gap>1 && kick<.001,"jets clear the case");
                            else Expect(kick>.1 && !body.BrokenLeaf && !body.BrokenRight && gap>1,"suit sends intact case away");
                        }
                    }
                    if(recover && i==34) Expect(game.Satellites[before].Spin==120,"proximity leaves spin alone");
                    if(recover && i==65) Expect(game.RelayHands?.Caught==game.Satellites[before] &&
                        game.RelayHands.Caught.Spin==0 && !game.RelayHands.Caught.HasGas,"catch alone leaves tank empty");
                    if(recover && i==69)
                    {
                        var held=game.Satellites[before];
                        Expect(game.RelayHands?.Caught==held && held.Capture().GasUsed==0,"refill in hand");
                        var partialTank=held.Capture();
                        partialTank.GasUsed=7.5;
                        partialTank.BrokenLeaf=true;
                        var damaged=new Heliopause.Satellite(partialTank);
                        damaged.Refill();
                        partialTank.GasUsed=0;
                        Expect(damaged.Capture().Equals(partialTank),"top up changes only gas at the same epoch");
                    }
                    if(i is 34 or 65 or 85 or 105)
                    {
                        var hands=game.RelayHands;
                        Log($"satellite {i} left {hands?.Left} right {hands?.Right} {hands?.Power} {hands?.Action} {hands?.Prediction}");
                    }
                    if(!movie)
                    {
                        if(i==86 && Environment.GetEnvironmentVariable("HELIOPAUSE_RELAY_CHECK")==null) Save("satellite-in-hand");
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
            double error=math.distance(restored.Path.RelativeVelocity,satellite.Path.RelativeVelocity);
            Log($"relay JSON valid {record.Valid} open {restored.Open} lost {restored.Lost} panels {restored.Panels==satellite.Panels} normal {restored.Normal==satellite.Normal} velocity error {error:R} m/s");
            Expect(record.Valid && restored.Open==!folded && !restored.Lost && restored.Panels==satellite.Panels &&
                restored.Capture().GasUsed==record.GasUsed && restored.Spin==satellite.Spin &&
                restored.Normal==satellite.Normal && error<1e-9,"satellite save round trip");
            if(recover)
            {
                Expect(game.RelayHands==null && record.Id==37 && record.Home==9 && record.Spin==0 &&
                    record.Charge is >17000 and <19000 && record.Panels.z==0 && record.GasUsed<Heliopause.Satellite.Tank,"release preserves battery and refilled gas");
                record.BrokenLeaf=true;
                Expect(new Heliopause.Satellite(record).PanelFraction==.5,"one surviving leaf gives half power");
                record.BrokenRight=true;
                var broken=new Heliopause.Satellite(record);
                broken.Advance(record.Epoch+1,1);
                Expect(broken.BrokenLeaf && broken.BrokenRight && Math.Abs(broken.Charge-record.Charge+12)<.001,"broken circuit draws radio load only");
                yield break;
            }
            if(flight)
            {
                Expect(hit>=312 && !record.BrokenLeaf && !record.BrokenRight,"suit hit after clean retreat");
                Expect(game.Map.Open && game.Map.FocusedWorld==game.Path.World,"map after impact");
                Save("orbit-after");
                yield return Tap(Key.M);
                yield return Frames(2);
                // Match drift with the suit jets, aiming the pilot at the case.
                Vector3 Offset() => Quaternion.Inverse(game.Rotation)*game.Path.Local(satellite.PositionNow-game.Path.RelativePosition)
                    -game.eyes.transform.position;
                for(int i=0;i<120 && game.CatchPrompt?.Contains("Catch satellite")!=true;i++)
                {
                    var offset=Offset();
                    var change=Vector3.ClampMagnitude(offset.normalized*(offset.magnitude-.85f)*.55f,1);
                    yield return Turn(()=>game.eyes.transform.position+Offset(),1);
                    var local=Quaternion.Inverse(game.Walk.View)*(change+(Offset()-offset)*24);
                    var keys=new System.Collections.Generic.List<Key>();
                    if(Mathf.Abs(local.x)>.03f) keys.Add(local.x>0?Key.D:Key.A);
                    if(Mathf.Abs(local.y)>.03f) keys.Add(local.y>0?Key.Space:Key.LeftCtrl);
                    if(Mathf.Abs(local.z)>.03f) keys.Add(local.z>0?Key.W:Key.S);
                    Press(keys.ToArray());
                    yield return Frames(2);
                    if(i%30==0) Log($"flight pursuit {i} {offset} {local} {game.CatchPrompt}");
                }
                Log($"flight recovery {game.CatchPrompt}");
                yield return Tap(Key.G);
                Expect(game.RelayHands?.Caught==satellite && satellite.NeedsGas,"catch same case");
                yield return Tap(Key.L);
                Expect(!satellite.NeedsGas,"refilled in hand");
                yield return Tap(Key.G);
                Expect(game.RelayHands==null && game.Satellites.Count==before+1 && game.Satellites[before]==satellite &&
                    satellite.Open && !satellite.NeedsGas,"same satellite released full");
                Log($"flight after second release {satellite.Readout}");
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
