using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEditor.Media;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("foam-holder")]
        static IEnumerator FoamHolder(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            var pose=game.Hull.Foam.Value;
            bool dray=game.Hull==ShipType.Dray;
            var feet=pose.position+pose.rotation*new Vector3(dray?-.38f:.10f,0,1.05f);
            feet.y=game.Hull==ShipType.Heron?2.50f:.05f;
            Board(feet,0,10);
            yield return Frames(45);
            var plate=Array.Find(game.Model.GetComponentsInChildren<Transform>(true),t=>t.name=="Foam socket");
            var target=dray ? plate.TransformPoint(0,.41f,-.15f) : plate.TransformPoint(-.212f,-.024f,-.15f);
            var viewAt=dray ? plate.TransformPoint(0,.21f,-.09f) : plate.TransformPoint(-.06f,0,-.09f);
            var from=dray ? plate.TransformPoint(.44f,.38f,-1.12f) : plate.TransformPoint(-.39f,.25f,-.86f);
            var filler=game.Foam.Filler;
            string label="foam-"+game.Hull.Name.ToLowerInvariant();
            var hud=game.GetComponent<Instruments>();
            hud.enabled=false;
            for(int i=0;i<12;i++) { Look(target); yield return Frames(1); }
            Debug.Log($"LOOK {label} at {game.transform.position:F2} gun {target:F2} prompt {game.Prompt}");
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_FOAM_FILM")=="1")
            {
                yield return FilmFoam(target);
                yield break;
            }
            yield return Still(label+"-full",from,viewAt,Vector3.up,44);
            yield return Frames(4);
            yield return Tap(Key.E);
            yield return Frames(25);
            Expect(game.Pack.Held==Tool.Foam && !filler.HasGun && game.Foam.Level==1,"take full gun: "+game.Prompt);
            var saved=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(Journey.Portrait(game)));
            // Version two, no lumps, 10 cans. The pilot already has a gun.
            var old=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(saved));
            old.Foam="AgAAACBB";
            game.Pack.Restore(old);
            game.Foam.Restore(old.Foam);
            Expect(filler.HasGun && game.Pack.Store.Holds(Tool.Foam)==1 && filler.Reserve==10,"old ship keeps both guns");
            game.Pack.Restore(saved);
            game.Foam.Restore(saved.Foam);
            Expect(!filler.HasGun && game.Pack.Store.Holds(Tool.Foam)==1,"empty holder stays empty");
            if(!filler.HasGun && game.Pack.Store.Holds(Tool.Foam)==1) Debug.Log($"LOOK {label} legacy ship and empty ship restored");
            yield return Frames(45);
            yield return Still(label+"-empty",from,viewAt,Vector3.up,44);
            game.Pack.Use(game,saved.Selected);
            yield return Frames(30);
            Look(target);
            yield return Frames(5);
            yield return Tap(Key.E);
            yield return Frames(30);
            Expect(filler.HasGun && game.Pack.Store.Holds(Tool.Foam)==0,"hang gun: "+game.Prompt);
            if(game.Hull!=ShipType.Swift) yield break;
            // The wall beside the side door, as a player saw it on the way out.
            var eye=new Vector3(-1.029f,.266f,-.729f);
            var ahead=Quaternion.Euler(5.3f,71.7f,0)*Vector3.forward;
            yield return Still(label+"-wall",plate.TransformPoint(eye),plate.TransformPoint(eye+ahead),Vector3.up,63.8f);
            // The seal of that door from arm's length, panel, lip, strip and frame side by side.
            var ship=game.Model.transform;
            yield return Still(label+"-seal",ship.TransformPoint(1.22f,1.50f,-.42f),ship.TransformPoint(1.70f,1.40f,-.72f),ship.up,48);
        }

        static IEnumerator FilmFoam(Vector3 gun)
        {
            Time.captureDeltaTime=1f/24;
            game.damage.RackHatch();
            yield return Frames(60);
            var hole=game.damage.Mouths[0];
            Look(hole.Inner);
            yield return Frames(30);
            using var film=new MediaEncoder(Path.Combine(Folder,"foam-repair.mp4"),
                new VideoTrackAttributes { width=1280,height=720,frameRate=new MediaRational(24),includeAlpha=false },
                new AudioTrackAttributes { sampleRate=new MediaRational(AudioSettings.outputSampleRate),channelCount=2 });
            var image=new Texture2D(1280,720,TextureFormat.RGBA32,false);
            float volume=AudioListener.volume;
            if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio renderer");
            AudioListener.volume=game.Settings.volume;
            try
            {
                int sealedAt=-1;
                for(int i=0;i<300;i++)
                {
                    if(game.damage.LeakCount==0 && sealedAt<0) sealedAt=i;
                    int after=sealedAt<0?-1:i-sealedAt;
                    bool spray=i>=100 && sealedAt<0;
                    float reach=after>=0?Mathf.SmoothStep(0,1,(after-15)/22f):
                        Mathf.SmoothStep(0,1,(i-20)/22f)-Mathf.SmoothStep(0,1,(i-72)/22f);
                    var at=hole.Inner+(spray?hole.Along*(.88f*Mathf.Sin((i-100)*.11f)):Vector3.zero);
                    Look(Vector3.Lerp(at,gun,reach));
                    Squeeze(spray?MouseButton.Left:null);
                    if(i==52 || after==46) Press(Key.E); else Press();
                    yield return Frames(1);
                    if(i%30==0) Debug.Log($"LOOK foam film {i} {game.Pack.Held} level {game.Foam.Level:F2} leaks {game.damage.LeakCount} {game.Prompt}");
                    int samples=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var buffer=new NativeArray<float>(2*samples,Allocator.Temp);
                    if(!AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing sound");
                    var mix=buffer;
                    for(int j=0;j<mix.Length;j++) mix[j]=Mathf.Clamp(mix[j]*3,-1,1);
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
                    if(after>=82) break;
                }
            }
            finally
            {
                AudioRenderer.Stop();
                AudioListener.volume=volume;
                UnityEngine.Object.Destroy(image);
            }
            Debug.Log($"LOOK foam film end leaks {game.damage.LeakCount} hung {game.Foam.Filler.HasGun} reserve {game.Foam.Filler.Reserve}");
        }
    }
}
