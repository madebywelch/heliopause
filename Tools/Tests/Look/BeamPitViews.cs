using System;
using System.Collections;
using System.IO;
using Mode=Heliopause.HeldTools.ClawMode;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("claw-pit")]
        static IEnumerator ClawPit(Vector3 spot,Vector3 light) => OpenPit(spot,false);

        [LookView("lamp-pit")]
        static IEnumerator LampPit(Vector3 spot,Vector3 light) => OpenPit(spot,true);

        [LookView("claw-flood")]
        static IEnumerator ClawFlood(Vector3 spot,Vector3 light) => OpenPit(spot,false,true);

        static IEnumerator OpenPit(Vector3 spot,bool lamp,bool flood=false)
        {
            yield return Home();
            Resize(1920,1080);
            game.Pack.Reset();
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            var (flat,yaw)=ClawLight();
            Place(spot-flat*Vector3.forward*5,yaw);
            yield return Frames(60);
            if(lamp)
            {
                game.Pack.Store.Slots[0]=ItemStack.Of(Inventory.Tool.Lamp);
                game.Pack.Store.Revision++;
                yield return Grip(Inventory.Tool.Lamp);
            }
            else yield return TakeMultiTool();

            // Cut an open shaft and stand on its floor, as in the mining run.
            for(int t=0;t<400000;t+=120)
            {
                float height=SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+t).Direction.y;
                if(flood?height>-.22f:height<=.3f) continue;
                BinarySystem.Advance(t);
                break;
            }
            GroundWrecks.game=game;
            double x=GroundWrecks.East+38,z=GroundWrecks.North-30;
            float turf=OceanWorld.IntactHeight(x,z);
            // A shallow shaft keeps the rim in sight from the floor.
            int cuts=flood?2:5;
            for(int i=0;i<cuts;i++) GroundWrecks.Dig(x,turf-i,z,2f);
            for(int i=0;i<900;i++) { yield return null; if(i>30 && DugGround.Idle) break; }
            Stand(GroundWrecks.Here(x,turf-cuts,z),0,0);
            yield return Frames(90);

            if(flood)
            {
                SetMode(Mode.Dig);
                Face(0,-10);
                yield return Frames(60);
                if(!game.Cutter.Lit || game.Sun.Direction.y>=0)
                    throw new InvalidOperationException("Expected the work light in a night cut");
                Save("claw-flood");
                yield break;
            }

            if(lamp)
            {
                Face(0,12);
                yield return Frames(60);
                if(!game.Pack.LampOn || !game.Cutter.Lit) throw new InvalidOperationException("Expected both lights in the pit");
                Save("lamp-pit-on");
                // Exercise the same switch as E without depending on editor input timing.
                if(!game.CanSwitchLamp) throw new InvalidOperationException("No switch prompt in the pit");
                game.Pack.SwitchLamp(game);
                yield return Frames(60);
                if(game.Pack.LampOn || game.Tools.Current!=Inventory.Tool.Lamp || !game.Cutter.Lit)
                    throw new InvalidOperationException("Expected the work light alone with the lamp in hand");
                Save("lamp-pit-off");
                yield break;
            }

            foreach(var mode in new[]{Mode.Scan,Mode.Look,Mode.Dig})
            {
                SetMode(mode);
                Face(0,12);
                yield return Frames(60);
                Save("claw-pit-"+mode.ToString().ToLowerInvariant());
            }
        }

        // Supply 0198.sav beside this file. Swift, seed 987735, terrain 2.
        [LookView("beam-pit")]
        static IEnumerator BeamPit(Vector3 spot,Vector3 light)
        {
            bool baseline=Environment.GetEnvironmentVariable("BEAM_BASELINE")=="1";
            var profile=Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(profile);
            File.Copy(Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SOURCE"),"Tools/Tests/Look/0198.sav"),
                Path.Combine(profile,"Journey.sav"));
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",profile);
            typeof(Journey).GetField("store",Static).SetValue(null,null);
            Set(game,"TestFlight",false);
            if(Journey.Seed!=987735 || !Journey.Resume(game)) throw new InvalidOperationException("Cannot resume 0198");
            Resize(1728,1084);
            Helmet(false);
            game.enabled=true;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            float prior=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/30;
            yield return Frames(180);
            yield return Grip(Inventory.Tool.Grip);
            var eye=game.eyes.transform;
            var at=new Vector3(.10128574f,-.0553714f,-9.019779f);
            var look=new Quaternion(-.2909489f,.5593872f,-.2038167f,-.7489283f);
            var relative=Quaternion.Inverse(game.Feet.Facing(0))*look;
            var motor=game.GetComponent<CharacterController>();
            for(int pass=0;pass<3;pass++)
            {
                Face(relative.eulerAngles.y,relative.eulerAngles.x);
                yield return Frames(12);
                motor.enabled=false;
                game.transform.position+=at-eye.position;
                motor.enabled=true;
                Physics.SyncTransforms();
            }
            yield return Frames(30);
            var tool=game.Cutter;
            Log($"0198 eye {eye.position:F4} delta {Vector3.Distance(eye.position,at):F4} angle {Quaternion.Angle(eye.rotation,look):F3} position {game.Local.Position:F4} free {tool.Free}");
            if(Vector3.Distance(eye.position,at)>.15f || Quaternion.Angle(eye.rotation,look)>2)
                Debug.LogWarning("0198 camera drifted from shot");
            int start=tool.Mining.Serial;
            float longest=0,worked=0;
            Vector3 piece=default;
            bool active=false;
            var image=new Texture2D(1280,804,TextureFormat.RGB24,false);
            using var film=baseline?null:File.Create(Path.Combine(Folder,"beam.mjpeg"));
            using var sound=baseline?null:new BinaryWriter(File.Create(Path.Combine(Folder,"beam.pcm")));
            float volume=AudioListener.volume;
            if(!baseline)
            {
                if(!AudioRenderer.Start()) throw new InvalidOperationException("No sound");
                AudioListener.volume=game.Settings.volume;
                Log($"beam sample rate {AudioSettings.outputSampleRate}");
            }
            try
            {
                for(int f=-12;f<750;f++)
                {
                    Squeeze(f<0?null:MouseButton.Left);
                    Press();
                    yield return Frames(1);
                    var m=tool.Mining;
                    if(m.Active)
                    {
                        if(!active || Vector3.Distance(piece,m.Point)>.14f) { piece=m.Point; worked=0; }
                        worked+=Time.deltaTime;
                        longest=Mathf.Max(longest,worked);
                    }
                    if(m.Active!=active || m.Active && m.Progress==0 || f%30==0)
                        Log($"beam {f/30f:F2}s {m.Ore} active {m.Active} spent {m.Spent} progress {m.Progress:F2} serial {m.Serial} hit {m.Point:F3} {tool.BeamProbe}");
                    active=m.Active;
                    if(!baseline && f<168)
                    {
                        int n=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var samples=new NativeArray<float>(2*n,Allocator.Temp);
                        if(n>0) AudioRenderer.Render(samples);
                        foreach(float s in samples) sound.Write((short)Mathf.Clamp(s*32767,-32768,32767));
                        Grab(image);
                        film.Write(image.EncodeToJPG(92));
                    }
                    if(!baseline && f==28) Save("beam");
                    if(!baseline && f==740) Save("beam-end");
                }
            }
            finally
            {
                Squeeze(null);
                Press();
                if(!baseline) AudioRenderer.Stop();
                AudioListener.volume=volume;
                Time.captureDeltaTime=prior;
                UnityEngine.Object.Destroy(image);
            }
            Log($"beam baseline {baseline} longest {longest:F3}s limit {2*tool.BeamBeat:F3}s pieces {tool.Mining.Serial-start} spent {tool.Mining.Spent}");
            if(baseline)
            {
                if(longest<=2*tool.BeamBeat) throw new InvalidOperationException("0198 did not reproduce");
                yield break;
            }
            bool passed=longest>0 && longest<=2*tool.BeamBeat && tool.Mining.Serial>start;
            yield return Frames(30);
            Strata.BeamPits(tool);
            if(!passed) throw new InvalidOperationException("0198 held beam failed");
        }
    }
}
