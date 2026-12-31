using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("placed-wildlife")]
        static IEnumerator PlacedWildlife(Vector3 spot,Vector3 light) => ReleaseFilm(false);

        [LookView("placed-away")]
        static IEnumerator PlacedAway(Vector3 spot,Vector3 light) => ReleaseFilm(true);

        static IEnumerator ReleaseFilm(bool away)
        {
            deadline+=480;
            Helmet(false);
            game.Pack.Stow();
            RunChecks.Planting t=null;
            foreach(var step in RunChecks.Plant(game,741,15,true,x=>t=x)) yield return step;
            if(t.fault!=null) throw new InvalidOperationException(t.fault);
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            var sun=SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time).Direction;
            var front=new Vector2(sun.x,sun.z).normalized;
            var right=new Vector2(-front.y,front.x);
            (t.feetEast,t.feetNorth)=(t.east+front.x*7,t.north+front.y*7);
            var kinds=away?new[]{FaunaKinds.Lowmane,101,FaunaKinds.Reedhart}:new[]{FaunaKinds.Reedhart,FaunaKinds.Frostback,FaunaKinds.Riftstalker};
            var field=t.plants;
            using var notes=new StreamWriter(Path.Combine(Folder,"wildlife.txt")){AutoFlush=true};
            notes.WriteLine($"audio {AudioSettings.outputSampleRate}");
            const float dt=1f/30;
            float prior=Time.captureDeltaTime,volume=AudioListener.volume;
            var voices=new FaunaVoices(game);
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"wildlife-film.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"wildlife-audio.txt")));
            Time.captureDeltaTime=dt;
            AudioListener.volume=game.Settings.volume;
            bool recording=AudioRenderer.Start();
            try
            {
                for(int i=-45;i<210;i++)
                {
                    float step=i<0?.0001f:dt;
                    BinarySystem.Advance(step);
                    t.Stand(!away);
                    float pan=Mathf.SmoothStep(-2,0,(i-27)/25f)+Mathf.SmoothStep(0,2,(i-78)/25f);
                    var target=t.At(t.east+pan*right.x,t.north+pan*right.y,away?.5f:.8f);
                    game.eyes.transform.rotation=Quaternion.LookRotation(target-game.eyes.transform.position,Quaternion.Inverse(game.Rotation)*Vector3.up);
                    game.eyes.fieldOfView=37;
                    game.weather.Simulate(game,step);
                    field.Refresh(false);
                    if(i is 12 or 60 or 108)
                    {
                        int slot=(i-12)/48;
                        var offset=right*((slot-1)*3);
                        var face=right*(slot==2?-1:1)+front*.25f;
                        if(away && slot==1) face=front+.3f*right;
                        var site=new Heliopause.Place(0,t.east+offset.x,t.north+offset.y,0);
                        string why=game.Fauna.PlaceAnimal(kinds[slot],site,Mathf.Atan2(face.x,face.y)*Mathf.Rad2Deg,out uint key);
                        notes.WriteLine($"{i} {FaunaField.AnimalName(kinds[slot])} {key} {why}");
                        if(why!=null) throw new InvalidOperationException(why);
                    }
                    if(away) game.Marine.Tick(step);
                    game.Fauna.Tick(step);
                    if(i>=0) voices.Tick(dt);
                    yield return Frames(1);
                    int count=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var buffer=new NativeArray<float>(2*count,Allocator.Temp);
                    if(count>0 && AudioRenderer.Render(buffer) && i>=0)
                        foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    if(i<0) continue;
                    Grab(image);
                    var jpg=image.EncodeToJPG(90);
                    film.Write(jpg,0,jpg.Length);
                }
            }
            finally
            {
                if(recording) AudioRenderer.Stop();
                voices.Stop();
                Time.captureDeltaTime=prior;
                AudioListener.volume=volume;
                UnityEngine.Object.Destroy(image);
                game.enabled=true;
            }
        }
    }
}
