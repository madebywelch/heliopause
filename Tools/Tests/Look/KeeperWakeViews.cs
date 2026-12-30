using System;
using System.Collections;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("marsh-wake")]
        static IEnumerator MarshWake(Vector3 spot,Vector3 light)
        {
            OceanWorld.World=0;
            deadline+=480;
            Helmet(false);
            game.Pack.Stow();
            LifeAtlas.Forget();
            LifeAtlas.Survey(LifeAtlas.DemeOf(719617728));
            const double x=518733.5,z=2811592.8;
            float y=OceanWorld.IntactHeight(x,z);
            yield return Attend(new Watch{home=LifeAtlas.Home(719617728),time=540,east=x,north=z,
                toEast=x+1,toNorth=z,ground=y,aim=y},1);
            var field=game.weather.GetComponent<FloraField>();
            const double lipX=518714.416361402,lipZ=2811598.5234246;
            if(!field.Bank((int)(lipX/8),(int)(lipZ/8),out var nest) || nest.key!=4273158386)
                throw new InvalidOperationException("Missing wild bank");
            var pair=new SleepingPair{key=nest.key,seed=OceanWorld.Seed(0),east=nest.east,north=nest.north,tips=486};
            field.SetSleepers(pair,0);
            var suit=game.GetComponentsInChildren<Renderer>().Where(r=>r.enabled).ToArray();
            foreach(var part in suit) part.enabled=false;
            Call(game,"SetStation",Expedition.Station.Walking);
            typeof(Footing).GetField("stance",Instance).SetValue(game.Feet,1f);
            const float dt=1f/30;
            bool capture=Environment.GetEnvironmentVariable("HELIOPAUSE_WAKE_LOG")==null;
            var image=capture?new Texture2D(1280,720,TextureFormat.RGB24,false):null;
            using var film=capture?File.Create(Path.Combine(Folder,"wake-film.txt")):null;
            using var sound=capture?new BinaryWriter(File.Create(Path.Combine(Folder,"wake-audio.txt"))):null;
            using var notes=new StreamWriter(Path.Combine(Folder,"wake.txt")){AutoFlush=true};
            notes.WriteLine($"audio {AudioSettings.outputSampleRate} ids {pair.Id(0)} {pair.Id(1)} tips {pair.tips}");
            var way=nest.path.normalized;
            var side=new Vector2(way.y,-way.x);
            Ray Look(float distance,float fov)
            {
                double e=nest.east+way.x*distance,n=nest.north+way.y*distance;
                var offset=(way*.84f+side*.54f)*1.06f;
                OceanWorld.TryFloor(e+offset.x,n+offset.y,out float floor);
                OceanWorld.TryFloor(e,n,out float ground);
                game.transform.position=Place(e+offset.x,n+offset.y,floor);
                var eye=Place(e+offset.x,n+offset.y,floor+1.06f);
                var target=Place(e,n,ground+.025f);
                game.eyes.fieldOfView=fov;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Quaternion.Inverse(game.Rotation)*Vector3.up));
                return new Ray(eye,game.eyes.transform.forward);
            }
            void Replay()
            {
                var saved=field.Sleepers;
                var state=new JourneyRecord();
                field.Capture(state);
                string json=JsonUtility.ToJson(state);
                field.Restore(new JourneyRecord());
                if(field.Sleepers.key!=0) throw new InvalidOperationException("Old save filled the case");
                var guest=new CrewSleep(game.Crew,game);
                using var packet=new BinaryReader(new MemoryStream(CrewSleep.Packet(saved,7)));
                if(guest.Receive(0,packet)!=Verdict.Applied || field.CarryingPair(7)==saved.awake ||
                    !field.Sleepers.Equals(saved)) throw new InvalidOperationException("Guest pair changed");
                field.Restore(JsonUtility.FromJson<JourneyRecord>(json));
                var read=field.Sleepers;
                notes.WriteLine($"reload deltas east {read.east-saved.east:R} north {read.north-saved.north:R} bed {read.bedEast-saved.bedEast:R},{read.bedNorth-saved.bedNorth:R} heading {read.heading-saved.heading:R} debt {read.exposure-saved.exposure:R}");
                if(field.Keeper!=0 || read.awake!=saved.awake || read.Id(0)!=pair.Id(0) ||
                    read.Id(1)!=pair.Id(1) || read.tips!=pair.tips || Math.Abs(read.exposure-saved.exposure)>1e-6 ||
                    Math.Abs(read.east-saved.east)>1e-6 || Math.Abs(read.north-saved.north)>1e-6 ||
                    Math.Abs(read.bedEast-saved.bedEast)>1e-6 || Math.Abs(read.bedNorth-saved.bedNorth)>1e-6 ||
                    Math.Abs(read.heading-saved.heading)>1e-6) throw new InvalidOperationException("Pair changed on reload");
                notes.WriteLine($"guest and reload OK awake {saved.awake} debt {saved.exposure}");
            }
            float prior=Time.captureDeltaTime,volume=AudioListener.volume;
            Time.captureDeltaTime=dt;
            bool recording=capture && AudioRenderer.Start();
            AudioListener.volume=game.Settings.volume;
            try
            {
                float site=.09f;
                for(int frame=-30;frame<410;frame++)
                {
                    BinarySystem.Advance(dt);
                    if(frame==180)
                    {
                        Replay();
                        site=1.2f;
                        while(site<5 && (!game.Fauna.AimPair(Look(site,46),out string preview) || !preview.Contains("Danger"))) site+=.3f;
                    }
                    int t=frame<180?frame:frame-180;
                    float fov=Mathf.Lerp(50,17,Mathf.SmoothStep(0,1,(t-61)/18f)-Mathf.SmoothStep(0,1,(t-146)/14f));
                    var ray=Look(site,fov);
                    game.weather.Simulate(game,dt);
                    field.Refresh(false);
                    game.Fauna.Tick(dt);
                    bool aim=game.Fauna.AimPair(ray,out string hint);
                    game.Fauna.HoldPair(aim && (t>=0 && t<69 || t>=100 && t<168),dt);
                    game.Tools.Tick(dt);
                    if(frame%10==0 || t==61 || t==161)
                        notes.WriteLine($"{frame} {site} {hint} outside {game.Outside} awake {field.Sleepers.awake} hold {game.Fauna.SleepProgress} debt {field.Sleepers.exposure}");
                    if(frame==342)
                    {
                        var rescued=field.Sleepers;
                        Replay();
                        var feet=game.transform.position;
                        var awake=rescued;
                        awake.awake=true;
                        field.SetSleepers(awake,0);
                        game.transform.position+=Vector3.right*40;
                        game.Fauna.HoldPair(false,dt);
                        game.transform.position=feet;
                        game.Fauna.HoldPair(false,dt);
                        if(field.Sleepers.exposure!=awake.exposure) throw new InvalidOperationException("Exposure while away or on return");
                        notes.WriteLine("Absence and first step back preserved debt");
                        field.SetSleepers(rescued,0);
                    }
                    if(frame==310) Replay();
                    yield return Frames(1);
                    if(recording)
                    {
                        int count=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var buffer=new NativeArray<float>(2*count,Allocator.Temp);
                        if(count>0 && AudioRenderer.Render(buffer) && frame>=0)
                            foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    }
                    if(!capture || frame<0) continue;
                    Grab(image);
                    var jpg=image.EncodeToJPG(92);
                    film.Write(jpg,0,jpg.Length);
                }
                Replay();
                var test=field.Sleepers;
                double debt=test.exposure;
                FaunaField.Exposure(ref test,36000,true,false);
                if(test.exposure!=debt || test.awake || debt<=0) throw new InvalidOperationException("Check rescue");
                else notes.WriteLine("Rescue preserved debt through cold sleep");

                test.awake=true;
                test.exposure=SleepingPair.Limit-.05;
                field.SetSleepers(test,7);
                if(!field.HasCases) throw new InvalidOperationException("Live pair lost its case");
                FaunaField.Exposure(ref test,.1,true,false);
                field.SetSleepers(test,7);
                void CheckLoss()
                {
                    if(field.HasCases || field.Keeper!=0 || !field.EmptyBank(pair.seed,pair.key) ||
                        field.EmptyBank(pair.seed^1,pair.key)) throw new InvalidOperationException("Fatal pair or donor retained incorrectly");
                }
                CheckLoss();
                field.Restore(new JourneyRecord{Thimblebacks=test});
                CheckLoss();
                var guest=new CrewSleep(game.Crew,game);
                void Apply(byte[] bytes)
                {
                    using var packet=new BinaryReader(new MemoryStream(bytes));
                    if(guest.Receive(0,packet)!=Verdict.Applied) throw new InvalidOperationException("Guest rejected bank history");
                }
                field.Restore(new JourneyRecord());
                field.SetSleepers(pair,7);
                Apply(CrewSleep.Packet(test,0));
                CheckLoss();
                var next=pair;
                next.key++;
                field.SetSleepers(next,7);
                var snapshot=guest.Snapshot().ToArray();
                var journey=new JourneyRecord();
                field.Capture(journey);
                void CheckNext(int peer)
                {
                    if(!field.CarryingPair(peer) || field.Sleepers.key!=next.key ||
                        !field.EmptyBank(pair.seed,pair.key) || !field.EmptyBank(next.seed,next.key))
                        throw new InvalidOperationException("Replacement pair or donor lost");
                }
                field.Restore(new JourneyRecord());
                if(field.EmptyBank(pair.seed,pair.key)) throw new InvalidOperationException("Bank leaked across journeys");
                foreach(var bytes in snapshot) Apply(bytes);
                CheckNext(7);
                field.Restore(JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(journey)));
                CheckNext(0);
                notes.WriteLine("Fatal exposure freed case. Legacy loss, live and late guest, replacement and JSON reload OK");
            }
            finally
            {
                if(recording) AudioRenderer.Stop();
                Time.captureDeltaTime=prior;
                AudioListener.volume=volume;
                UnityEngine.Object.Destroy(image);
                foreach(var part in suit) if(part) part.enabled=true;
                game.enabled=true;
            }
        }
    }
}
