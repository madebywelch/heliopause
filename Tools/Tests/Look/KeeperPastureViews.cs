using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("kept-reedhart")]
        static IEnumerator KeptReedhart(Vector3 spot,Vector3 light)
        {
            deadline+=480;
            Helmet(false);
            game.Pack.Stow();
            RunChecks.Planting t=null;
            foreach(var step in RunChecks.Plant(game,741,15,true,x=>t=x)) yield return step;
            if(t.fault!=null) throw new InvalidOperationException(t.fault);
            for(int i=0;t.Since<32;i++) t.Live(true,i);
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            var sun=SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time).Direction;
            var side=new Vector2(sun.x,sun.z).normalized;
            var face=new Vector2(-side.y,side.x);
            var from=side*1.25f-face*1.1f;
            (t.feetEast,t.feetNorth)=(t.east+from.x,t.north+from.y);
            Call(game,"SetStation",Expedition.Station.Walking);
            t.Stand(true);
            game.Fauna.SettleHart(t,face);
            for(int tick=0;tick<25;tick++)
            {
                KeeperInput(true,.1f);
                if(tick==0) Debug.Log("LOOK "+game.Prompt);
                yield return Frames(1);
            }
            Press();
            if(!t.plants.pairs.hart.claim.Held) throw new InvalidOperationException("Hart not claimed");
            var field=t.plants;
            var kept=field.pairs.hart;
            var state=new JourneyRecord();
            field.Capture(state);
            string saved=JsonUtility.ToJson(state);
            field.Restore(new JourneyRecord());
            if(field.pairs.hart.claim.Held) throw new InvalidOperationException("Legacy save claimed an animal");
            using var packet=new BinaryReader(new MemoryStream(kept.Packet()));
            if(new CrewSleep(game.Crew,game).Receive(0,packet)!=Verdict.Applied || !field.pairs.hart.Equals(kept))
                throw new InvalidOperationException("Guest claim changed");
            field.Restore(JsonUtility.FromJson<JourneyRecord>(saved));
            if(!field.pairs.hart.claim.Equals(kept.claim) || field.pairs.hart.Bed!=kept.Bed) throw new InvalidOperationException("Reload changed claim");
            Debug.Log("LOOK Reedhart claimed and reloaded");
            if(CheckingKeepers) yield break;
            using var notes=new StreamWriter(Path.Combine(Folder,"hart.txt")){AutoFlush=true};
            notes.WriteLine($"audio {AudioSettings.outputSampleRate} guest and save OK {kept.claim.first}");
            const float dt=1f/30;
            float prior=Time.captureDeltaTime,volume=AudioListener.volume;
            var voices=new FaunaVoices(game);
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"hart-film.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"hart-audio.txt")));
            Time.captureDeltaTime=dt;
            AudioListener.volume=game.Settings.volume;
            bool recording=AudioRenderer.Start();
            try
            {
                int before=game.Dung.Count;
                for(int i=-45;i<480;i++)
                {
                    float step=i<0?.0001f:dt;
                    BinarySystem.Advance(step);
                    t.Stand(true);
                    var target=t.At(t.east-face.x,t.north-face.y,.91f);
                    game.eyes.transform.rotation=Quaternion.LookRotation(target-game.eyes.transform.position,Quaternion.Inverse(game.Rotation)*Vector3.up);
                    game.eyes.fieldOfView=37;
                    game.weather.Simulate(game,step);
                    field.Refresh(false);
                    game.Fauna.Tick(step);
                    if(i>=0) voices.Tick(dt);
                    yield return Frames(1);
                    if(i%30==0) notes.WriteLine($"{i} blades {t.Blades} grams {field.pairs.hart.grams} pats {game.Dung.Count} rest {game.Fauna.PastureAnimal.Rest}");
                    int count=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var buffer=new NativeArray<float>(2*count,Allocator.Temp);
                    if(count>0 && AudioRenderer.Render(buffer) && i>=0)
                        foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    if(i<0) continue;
                    Grab(image);
                    var jpg=image.EncodeToJPG(90);
                    film.Write(jpg,0,jpg.Length);
                    if(game.Dung.Count>before && game.Fauna.PastureAnimal.Rest>=1 && i>360) break;
                }
                if(t.Blades>.4f || game.Dung.Count<=before) throw new InvalidOperationException("No meal or dung");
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
