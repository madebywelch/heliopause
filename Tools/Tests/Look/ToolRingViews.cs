using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public static partial class LookViews
    {
        static IEnumerator ReadyRing(Vector3 spot,Vector3 light)
        {
            game.enabled=true;
            game.Settings=new FlightSettings { music=0, hud=true };
            yield return Home();
            game.Wear(Outfit.Field);
            game.Pack.Reset();
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            float yaw=Mathf.Atan2(-light.x,-light.z)*Mathf.Rad2Deg+40;
            Place(spot-Quaternion.Euler(0,yaw,0)*Vector3.forward*5,yaw);
            Face(yaw,14);
            yield return Frames(60);
        }

        [LookView("tool-modes")]
        static IEnumerator ToolModes(Vector3 spot,Vector3 light)
        {
            yield return ReadyRing(spot,light);
            yield return Tap(Key.Digit7);
            yield return Frames(40);
            var pad=InputSystem.AddDevice<Gamepad>();
            try
            {
                foreach(bool foam in new[]{false,true})
                {
                    if(foam)
                    {
                        game.Pack.Store.Slots[5]=ItemStack.Of(Tool.Foam);
                        game.Pack.Store.Revision++;
                    }
                    string belt=foam?"with-foam":"no-foam";
                    if((game.BeltTool(Tool.Foam)>=0)!=foam) throw new InvalidOperationException(belt);
                    Press(Key.Backquote);
                    yield return Frames(4);
                    Press(Key.Backquote,Key.E);
                    yield return Frames(3);
                    CheckRing(false,-1);
                    Save("keyboard-"+belt);
                    Press();
                    yield return Frames(4);

                    var down=new GamepadState().WithButton(GamepadButton.DpadDown);
                    double deadline=Time.realtimeSinceStartupAsDouble+3;
                    do
                    {
                        InputSystem.QueueStateEvent(pad,down);
                        InputSystem.Update();
                        yield return Frames(1);
                    } while(!game.Hands.ToolRing && Time.realtimeSinceStartupAsDouble<deadline);
                    down.rightStick=foam?Vector2.left:Vector2.right;
                    InputSystem.QueueStateEvent(pad,down.WithButton(GamepadButton.West));
                    InputSystem.Update();
                    yield return Frames(5);
                    CheckRing(true,foam?2:1);
                    Save("pad-"+belt);
                    InputSystem.QueueStateEvent(pad,new GamepadState());
                    InputSystem.Update();
                    yield return Frames(5);
                }
                InputSystem.QueueStateEvent(pad,new GamepadState().WithButton(GamepadButton.LeftShoulder));
                InputSystem.Update();
                yield return Frames(2);
                InputSystem.QueueStateEvent(pad,new GamepadState());
                InputSystem.Update();
                yield return Frames(4);
                if(game.Pack.Held!=Tool.Foam) throw new InvalidOperationException("L1 did not draw foam from the belt");
            }
            finally { InputSystem.RemoveDevice(pad); }

            void CheckRing(bool controller,int choice)
            {
                var hands=game.Hands;
                if(!hands.ToolRing || hands.OnPad!=controller || hands.Candidate!=choice ||
                    hands.Held(Act.Use) || hands.Covering || game.Pack.Held!=Tool.Grip)
                    throw new InvalidOperationException($"Ring open={hands.ToolRing} pad={hands.OnPad} choice={hands.Candidate} held={game.Pack.Held}");
            }
        }

        [LookView("tool-ring")]
        static IEnumerator ToolRing(Vector3 spot,Vector3 light)
        {
            yield return ReadyRing(spot,light);
            game.Pack.Store.Add(Tool.Foam,5);
            yield return Tap(Key.Digit8);
            yield return Frames(30);

            void Check(bool ok,string stage)
            {
                string state=$"LOOK tool-ring {stage} held={game.Pack.Held} open={game.Hands.ToolRing} choice={game.Hands.Candidate} message={game.Message}";
                if(!ok) throw new InvalidOperationException(state);
                Debug.Log(state);
            }
            void Move(Vector2 delta,bool click,params Key[] down)
            {
                var mouse=new MouseState { delta=delta };
                InputSystem.QueueStateEvent(Mouse.current,click?mouse.WithButton(MouseButton.Left):mouse);
                Press(down);
            }
            Check(game.Build.Active,"builder");
            var homes=game.Home.Ledger.Sites;
            int before=homes.Count;
            Move(Vector2.up*90,true,Key.Backquote,Key.Z);
            yield return Frames(1);
            Check(game.Hands.ToolRing && !game.Build.Active,"work stopped");
            Move(default,true,Key.Backquote,Key.Escape);
            yield return Frames(1);
            Move(default,true);
            yield return Frames(1);
            Check(!game.Hands.Held(Act.Place) && !game.Paused && game.Pack.Held==Tool.Builder,"escape");
            Move(default,false,Key.Backquote);
            yield return Frames(1);
            Press();
            yield return Frames(2);
            Check(homes.Count==before && game.Pack.Held==Tool.Builder && game.Message!="Nothing to take back","centre and no edits");
            Move(default,true,Key.Backquote,Key.E);
            yield return Frames(1);
            Check(game.Hands.ToolRing && !game.Hands.Held(Act.Use),"E leaves the ring open");
            Move(default,true);
            yield return Frames(15);
            Check(game.Pack.Held==Tool.Builder && !game.Hands.Held(Act.Place) && homes.Count==before && !game.Hands.Covering,"no draw or build");
            Move(default,false);
            yield return Frames(2);
            game.Pack.Store.Slots[1]=ItemStack.Of(Tool.Monocular);
            game.Pack.Store.Revision++;
            yield return Tap(Key.Digit2);
            void Zoom(params Key[] down)
            {
                InputSystem.QueueStateEvent(Mouse.current,new MouseState().WithButton(MouseButton.Right));
                Press(down);
            }
            Zoom();
            yield return Frames(3);
            Check(game.Pack.Scoped,"zoom before switching");
            float hopper=game.Cutter.Hopper;
            Zoom(Key.Digit7);
            yield return Frames(1);
            Zoom();
            yield return Frames(3);
            Check(game.Cutter.Ready && !game.Hands.Held(Act.Pour) && game.Cutter.Doing==GroundTool.Work.None &&
                game.Cutter.Hopper==hopper,"zoom cannot pour");
            Move(default,false);
            yield return Frames(2);
            yield return Tap(Key.R);
            yield return Frames(30);
            Check(game.Cutter.Levels,"level selected");
            Save("tool-level");
            var awake=Heliopause.Hands.Awake;
            try
            {
                Heliopause.Hands.Awake=()=>false;
                Move(default,true,Key.X);
                yield return Frames(2);
            }
            finally { Heliopause.Hands.Awake=awake; }
            yield return Frames(3);
            Check(!game.Hands.Held(Act.Dig) && !game.Hands.Held(Act.TakeDown),"focus cannot restart work");
            Move(default,false);
            yield return Frames(2);
            Move(default,true,Key.Digit8,Key.X);
            yield return Frames(1);
            Move(default,true,Key.X);
            yield return Frames(5);
            Check(game.Pack.Held==Tool.Builder && !game.Hands.Held(Act.Place) && !game.Hands.Held(Act.TakeDown)
                && homes.Count==before,"dig cannot place or dismantle");
            Move(default,false);
            yield return Frames(100);

            const int fps=30;
            Time.captureDeltaTime=1f/fps;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var movie=File.Create(Path.Combine(Folder,"tools.mjpeg"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"tools.pcm")));
            float master=AudioListener.volume, peak=0;
            if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio");
            AudioListener.volume=game.Settings.volume;
            try
            {
                for(int f=0;f<5*fps;f++)
                {
                    int step=f%65;
                    if(f<65 && step>=18 && step<47)
                        Move(step==23?Vector2.up*90:default,false,Key.Backquote);
                    else if(f==112) Press(Key.Digit8);
                    else Press();
                    yield return Frames(1);
                    if(f==36) Save("tool-ring");
                    if(f==57) Check(game.Pack.Function==Tool.Mover,"dig");
                    if(f==122) Check(game.Pack.Held==Tool.Builder,"build");
                    if(f==47 || f==112)
                        foreach(var shot in OneShots.Recent)
                            if(shot.clip && shot.until>Time.unscaledTime)
                                Debug.Log($"LOOK tools {f} {shot.clip.name} gain={shot.gain} volume={shot.source.volume} master={AudioListener.volume}");
                    int n=AudioRenderer.GetSampleCountForCaptureFrame();
                    using(var buffer=new NativeArray<float>(2*n,Allocator.Temp))
                    {
                        if(n==0 || !AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing audio");
                        foreach(float sample in buffer)
                        {
                            peak=Mathf.Max(peak,Mathf.Abs(sample));
                            sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                        }
                    }
                    var rt=GameViewTarget();
                    var prior=RenderTexture.active;
                    var copy=RenderTexture.GetTemporary(image.width,image.height,0,RenderTextureFormat.ARGB32);
                    if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(rt,copy,new Vector2(1,-1),Vector2.up);
                    else Graphics.Blit(rt,copy);
                    RenderTexture.active=copy;
                    image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);
                    RenderTexture.active=prior;
                    RenderTexture.ReleaseTemporary(copy);
                    movie.Write(image.EncodeToJPG(90));
                }
                Check(peak>.001f,$"audio {AudioSettings.outputSampleRate}Hz peak={peak}");
            }
            finally
            {
                AudioRenderer.Stop();
                AudioListener.volume=master;
                UnityEngine.Object.Destroy(image);
            }
            var pad=InputSystem.AddDevice<Gamepad>();
            void Push(GamepadState state)
            {
                InputSystem.QueueStateEvent(pad,state);
                InputSystem.Update();
            }
            try
            {
                var held=new GamepadState().WithButton(GamepadButton.DpadDown);
                double deadline=Time.realtimeSinceStartupAsDouble+3;
                do
                {
                    Push(held);
                    yield return Frames(1);
                } while(!game.Hands.ToolRing && Time.realtimeSinceStartupAsDouble<deadline);
                Debug.Log($"LOOK tools pad={game.Hands.OnPad} context={game.Hands.Context} charge={game.Hands.Charge} down={pad.dpad.down.isPressed} covering={game.Hands.Covering}");
                Check(game.Hands.ToolRing,"held down");
                held.leftTrigger=1;
                held.rightStick=Vector2.right;
                Push(held);
                yield return Frames(1);
                Push(new GamepadState {rightStick=Vector2.right});
                yield return Frames(1);
                Check(game.Pack.Function==Tool.Detector && game.Message!="Nothing to take back","scan and no L2 undo");
                Push(default);
                yield return Frames(1);
                InputSystem.RemoveDevice(pad);
                InputSystem.Update();
                yield return Frames(2);
                game.SetPaused(false);
                yield return Frames(2);
                InputSystem.AddDevice(pad);
                var zoom=new GamepadState { leftTrigger=1 };
                Push(zoom);
                yield return Frames(1);
                Push(zoom);
                yield return Frames(2);
                Check(game.Hands.OnPad && !game.Hands.Held(Act.Inspect),"reconnected trigger stays idle");
                Push(default);
                yield return Frames(2);
                Push(zoom);
                yield return Frames(2);
                Check(game.Hands.Held(Act.Inspect),"fresh trigger works");
                Push(default);
                yield return Frames(2);
                var pack=game.Pack;
                pack.Stow();
                Array.Clear(pack.Store.Slots,0,Inventory.BeltSize);
                pack.Store.Slots[6]=ItemStack.Of(Tool.Grip);
                pack.Store.Slots[6].Level=true;
                pack.Store.Revision++;
                yield return Frames(2);
                var directions=new[]{ Vector2.up,Vector2.right,Vector2.left };
                void Mode(int i,string device)
                {
                    var stack=pack.Store.Slots[6];
                    bool ready=Heliopause.Hands.ModeAt(i) switch
                    {
                        GripMode.Dig=>game.Cutter.Ready && game.Cutter.Levels,
                        GripMode.Scan=>pack.ScannerEquipped,
                        GripMode.Look=>pack.Equipped,
                        _=>false
                    };
                    Check(pack.Holding(6) && stack.Mode==Heliopause.Hands.ModeAt(i) && stack.Level && ready &&
                        !game.Hands.Held(Act.Place) && !game.Hands.Held(Act.Dig) && !pack.Scoped,
                        $"{device} grip {Heliopause.Hands.ModeAt(i)} actual={stack.Mode} level={stack.Level}");
                }
                for(int i=0;i<directions.Length;i++)
                {
                    Move(directions[i]*90,true,Key.Backquote);
                    yield return Frames(1);
                    Move(default,true);
                    yield return Frames(4);
                    Mode(i,"mouse");
                    Move(default,false);
                    yield return Frames(2);
                }
                for(int i=0;i<directions.Length;i++)
                {
                    var down=new GamepadState().WithButton(GamepadButton.DpadDown);
                    deadline=Time.realtimeSinceStartupAsDouble+3;
                    do
                    {
                        Push(down);
                        yield return Frames(1);
                    } while(!game.Hands.ToolRing && Time.realtimeSinceStartupAsDouble<deadline);
                    down.rightStick=directions[i];
                    down.leftTrigger=1;
                    Push(down);
                    yield return Frames(1);
                    Push(new GamepadState { rightStick=directions[i],leftTrigger=1 });
                    yield return Frames(4);
                    Mode(i,"pad");
                    Check(!game.Hands.Held(Act.Pour) && !game.Hands.Held(Act.Inspect),"held L2 stays idle");
                    Push(default);
                    yield return Frames(2);
                }
                Push(new GamepadState().WithButton(GamepadButton.DpadDown));
                yield return Frames(1);
                Push(default);
                yield return Frames(1);
                Check(game.Hands.Covering && !game.Hands.ToolRing,"tap for More");
            }
            finally { InputSystem.RemoveDevice(pad); }
        }
    }
}
