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
        [LookView("tool-ring")]
        static IEnumerator ToolRing(Vector3 spot,Vector3 light)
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
            yield return Tap(Key.Digit4);
            yield return Frames(30);

            var mode=ToolMode.Build;
            int selections=0;
            void Check(bool ok,string stage)
            {
                string state=$"LOOK tool-ring {stage} mode={mode} selections={selections} held={game.Pack.Held} open={game.Hands.ToolRing} choice={game.Hands.Candidate} message={game.Message}";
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
            Move(Vector2.up*90,false,Key.Backquote);
            yield return Frames(1);
            Check(!game.Hands.ToolRing && !game.Hands.ToolInput && game.Build.Active,"loose tools");
            Press();
            yield return Frames(2);
            bool Select(ToolMode next)
            {
                selections++;
                if(next==mode) return false;
                mode=next;
                return true;
            }
            game.ChangeToolMode=Select;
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
            Check(selections==0 && homes.Count==before && game.Pack.Held==Tool.Builder && game.Message!="Nothing to take back","centre and no edits");
            Move(Vector2.right*90,false,Key.Backquote);
            yield return Frames(1);
            game.ChangeToolMode=null;
            Press();
            yield return Frames(2);
            Check(selections==0 && !game.Hands.ToolRing && game.Pack.Held==Tool.Builder,"tool removed");
            yield return Tap(Key.Digit4);
            game.ChangeToolMode=Select;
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
                    if(f<130 && step>=18 && step<47)
                        Move(step==23?Vector2.up*(f<65?90:-90):default,false,Key.Backquote);
                    else Press();
                    yield return Frames(1);
                    if(f==36) Save("tool-ring");
                    if(f==57) Check(mode==ToolMode.Dig && selections==1 && game.Pack.Held==Tool.None,"dig");
                    if(f==122) Check(mode==ToolMode.Build && selections==2 && game.Pack.Held==Tool.None,"build");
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
                Check(mode==ToolMode.Scan && selections==3 && game.Message!="Nothing to take back","scan and no L2 undo");
                Push(default);
                yield return Frames(1);
                Push(new GamepadState().WithButton(GamepadButton.DpadDown));
                yield return Frames(1);
                Push(default);
                yield return Frames(1);
                Check(game.Hands.Covering && !game.Hands.ToolRing,"tap for More");
            }
            finally { game.ChangeToolMode=null; InputSystem.RemoveDevice(pad); }
        }
    }
}
