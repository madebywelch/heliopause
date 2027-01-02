using System;
using System.Collections;
using System.Linq;
using Unity.Collections;
using UnityEditor.Media;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // A walk out of Swift's cabin with its door shut behind, and the two clicks of a
    // finished quest. Each comes as a film with the sound of the game.
    public static partial class LookViews
    {
        [LookView("bunk-switches")]
        static IEnumerator BunkSwitches(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Swift required");
            game.enabled=true;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            SitMinute(Expedition.Station.Walking);
            yield return Frames(60);
            Board(new Vector3(-.27f,.05f,-2.23f),0,0);
            game.Feet.Reset();
            yield return Frames(45);
            var cabin=game.systems.Board.ControlPosition(TouchBoard.Room).Value;
            var bunk=game.systems.Board.ControlPosition("Reading").Value;
            // The eyes move as the head turns, so aim again once they are there.
            for(int i=0;i<3;i++) { Look(cabin); yield return Frames(8); }
            void Check(bool ok,string step)
            {
                Debug.Log($"LOOK lights {step} target={game.Target} prompt={game.Prompt} night={game.systems.IsOn("Night")} full={game.systems.IsOn("Cabin")} reading={game.systems.IsOn("Reading")}");
                if(!ok) { Debug.LogError("LOOK lights failed "+step); failed=true; }
            }
            void Expect(string action,bool night,bool full,bool reading,char key)
            {
                string line=Instruments.AimText(game.Target??"",null,false,false);
                Check(line=="E   "+action && game.Hands.Prompt(line).StartsWith(key.ToString()) &&
                    game.systems.IsOn("Night")==night && game.systems.IsOn("Cabin")==full &&
                    game.systems.IsOn("Reading")==reading,action);
            }
            char use=Heliopause.Hands.Sign(Key.H);
            int deed=Array.FindIndex(KeyMap.Deeds,d=>d.Id=="foot.use");
            Check(KeyMap.Assign(game.Settings,deed,Key.H)==null,"remap Use");
            yield return Frames(5);
            var pad=InputSystem.AddDevice<Gamepad>();
            void Square(bool down)
            {
                InputSystem.QueueStateEvent(pad,down?new GamepadState().WithButton(GamepadButton.West):new GamepadState());
                InputSystem.Update();
            }
            yield return SoundFilm("bunk-switches",225,f=>
            {
                if(f==10 || f==116) Expect("Set cabin lights to full",true,false,true,use);
                if(f==47) Expect("Turn off cabin lights",false,true,true,use);
                if(f==82) Expect("Set cabin lights to night",false,false,true,use);
                // As in Tap, advance manual input on the very next frame. Otherwise
                // wasPressedThisFrame stays true for a second game update.
                if(f is 20 or 55 or 90) Press(Key.H);
                if(f is 21 or 56 or 91) Press();
                if(f>=120 && f<=144) Look(Vector3.Lerp(cabin,bunk,Mathf.SmoothStep(0,1,(f-120)/24f)));
                if(f==152) Expect("Turn off reading lamp",true,false,true,use);
                if(f is 160 or 195) Square(true);
                if(f is 162 or 197) Square(false);
                if(f==185) Expect("Turn on reading lamp",true,false,false,Heliopause.Hands.Sign(Btn.Square));
                if(f==220) Expect("Turn off reading lamp",true,false,true,Heliopause.Hands.Sign(Btn.Square));
            });
            KeyMap.Reset(game.Settings);
            // The suit rail gives way to the door's switch beside the lamps, and keeps the suits.
            var pads=(BoxCollider[])typeof(TouchPlate).GetField("pads",Instance).GetValue(game.Bay.CargoDoor.Panel);
            // The pad across the wall is closer to the lamp. Aim at the face in the cabin.
            var door=pads.Single(p=>Vector3.Dot(p.transform.forward,p.transform.position-game.eyes.transform.position)>0).transform.position;
            for(int i=0;i<3;i++) { Look(door); yield return Frames(8); }
            Check(game.Prompt==game.Bay.CargoDoor.Prompt,"door switch");
            var hooks=new Vector3(-.86f,1.3f,-1.542f);
            for(int i=0;i<3;i++) { Look(hooks); yield return Frames(8); }
            Check(game.Prompt.Contains("Hang up") || game.Prompt.Contains("Put on"),"suit rail");
            var worn=game.Outfit;
            if(game.Power.Reactor?.Enabled==true) game.Power.Reactor.TogglePower();
            typeof(PowerSupply).GetField("energy",Instance).SetValue(game.Power,0d);
            uint before=game.systems.SwitchState;
            foreach(var at in new[]{bunk,cabin})
            {
                for(int i=0;i<3;i++) { Look(at); yield return Frames(8); }
                yield return Tap(Key.E);
                yield return Frames(24);
                Check(!game.Power.Live && game.Target==null && (at!=cabin || !game.Prompt.Contains("suit")) && game.Outfit==worn && before==game.systems.SwitchState &&
                    !game.systems.IsOn("Reading") && !game.systems.IsOn("Night") && !game.systems.IsOn("Cabin"),"unpowered "+at);
            }
        }

        [LookView("swift-steps")]
        static IEnumerator SwiftSteps(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Swift required");
            var door=game.Bay.CargoDoor;
            var body=game.transform;
            game.enabled=true;
            Helmet(true);
            if(!door.Open) door.Toggle();
            Board(new Vector3(-.10f,.05f,-3.1f),0,6);
            game.Feet.Reset();
            yield return Frames(90);
            int walked=game.Feet.Contacts, still=-1;
            yield return SoundFilm("swift-steps",210,frame=>
            {
                // Out through the doorway to the middle of the porch, then round to face it.
                if(still<0 && body.position.z>.25f) { still=frame; Press(); }
                if(still<0) { Face(Mathf.Clamp(-60*(body.position.x+.10f),-25,25),6); if(frame>=10) Press(Key.W); return; }
                Face(180*Mathf.SmoothStep(0,1,(frame-still-4)/24f),8);
                if(frame==still+32) door.Toggle();
            });
            Press();
            Debug.Log($"LOOK swift-steps {game.Feet.Contacts-walked} steps, turned at frame {still}, door open {door.Open} at {door.Progress:F2}, pilot {body.position:F2}");
            if(still<0 || door.Open || door.Progress>0) { Debug.Log("LOOK swift-steps did not leave the cabin and shut the door"); failed=true; }
            yield return SoundFilm("swift-quest-done",60,frame=> { if(frame==15) game.sounds.QuestTap(); });
            if(!OneShots.Recent.Any(shot=>shot.clip && shot.clip.name=="QuestDone")) { Debug.Log("LOOK no quest clip played"); failed=true; }
        }

        [LookView("door-behind")]
        static IEnumerator DoorBehind(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Swift required");
            game.enabled=true;
            Helmet(true);
            Stand(new Vector3(.75f,.05f,0),90,9);
            game.Feet.Reset();
            game.SetHabit(ShipAir.Control.Hatch,true);
            yield return Frames(90);
            int turn=-1;
            yield return SoundFilm("door-behind",195,frame=>
            {
                if(frame==6) Call(game,"RequestHatch",true);
                if(turn<0 && game.transform.position.x>5) { turn=frame; Press(); }
                if(turn<0)
                {
                    if(frame>=36) Press(Key.W);
                    return;
                }
                Face(90+180*Mathf.SmoothStep(0,1,(frame-turn)/28f),4);
            });
            Press();
            Expect(turn>=0 && !game.HatchRequested && game.HatchAperture==0,
                $"Swift shuts behind the player, turned at frame {turn}, feet {game.transform.position:F2}");
        }

        static IEnumerator SoundFilm(string label,int frames,Action<int> act)
        {
            float step=Time.captureDeltaTime,volume=AudioListener.volume;
            Time.captureDeltaTime=1f/30;
            using var film=new MediaEncoder(System.IO.Path.Combine(Folder,label+".mp4"),
                new VideoTrackAttributes { width=1920,height=1080,frameRate=new MediaRational(30),includeAlpha=false },
                new AudioTrackAttributes { sampleRate=new MediaRational(AudioSettings.outputSampleRate),channelCount=2 });
            var image=new Texture2D(1920,1080,TextureFormat.RGBA32,false);
            var copy=RenderTexture.GetTemporary(1920,1080,0,RenderTextureFormat.ARGB32);
            if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio renderer");
            AudioListener.volume=game.Settings.volume;
            try
            {
                for(int frame=0;frame<frames;frame++)
                {
                    act(frame);
                    yield return Frames(1);
                    int samples=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var buffer=new NativeArray<float>(2*samples,Allocator.Temp);
                    if(!AudioRenderer.Render(buffer) || !film.AddSamples(buffer)) throw new InvalidOperationException("Missing soundtrack");
                    var prior=RenderTexture.active;
                    if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(GameViewTarget(),copy,new Vector2(1,-1),Vector2.up);
                    else Graphics.Blit(GameViewTarget(),copy);
                    RenderTexture.active=copy;
                    image.ReadPixels(new Rect(0,0,1920,1080),0,0);
                    RenderTexture.active=prior;
                    if(!film.AddFrame(image)) throw new InvalidOperationException("Missing video frame");
                }
            }
            finally
            {
                AudioRenderer.Stop();
                AudioListener.volume=volume;
                Time.captureDeltaTime=step;
                RenderTexture.ReleaseTemporary(copy);
                UnityEngine.Object.Destroy(image);
            }
        }
    }
}
