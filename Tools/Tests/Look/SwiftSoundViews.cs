using System;
using System.Collections;
using System.Linq;
using Unity.Collections;
using UnityEditor.Media;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // A walk out of Swift's cabin with its door shut behind, and the two clicks of a
    // finished quest. Each comes as a film with the sound of the game.
    public static partial class LookViews
    {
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
