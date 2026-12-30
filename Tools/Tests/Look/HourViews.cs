using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // The other worlds as they stand over the ground of each one, by day, at
    // dusk, at night and in eclipse, and the flight from Vesper to each. The
    // log gives the place and size of every body in the picture.
    public static partial class LookViews
    {
        static double3 Radial(double latitude,double angle) =>
            new(Math.Sin(latitude),Math.Cos(latitude)*Math.Cos(angle),Math.Cos(latitude)*Math.Sin(angle));

        // East, up and north at a place, and the angular radius.
        static (Vector3 toward,float radius) Overhead(int body,double latitude,double angle,double epoch)
        {
            var up=Radial(latitude,angle);
            var north=new double3(0,-Math.Sin(angle),Math.Cos(angle));
            var from=BinarySystem.Centre(OceanWorld.World,epoch)+up*OceanWorld.Radius;
            var d=(body==OceanWorld.WorldCount?SolarSystem.Centre(epoch):BinarySystem.Centre(body,epoch))-from;
            double range=math.length(d);
            d/=range;
            double size=body==OceanWorld.WorldCount?SolarSystem.Radius:OceanWorld.RadiusOf(body);
            return (new((float)math.dot(d,math.cross(up,north)),(float)math.dot(d,up),(float)math.dot(d,north)),
                (float)(Math.Asin(size/range)*180/Math.PI));
        }

        [LookView("cellarer-tray")]
        static IEnumerator CellarerTray(Vector3 spot,Vector3 light) => TrayVisit(false);

        [LookView("cellarer-founders")]
        static IEnumerator CellarerFounders(Vector3 spot,Vector3 light) => TrayVisit(true);

        static IEnumerator TrayVisit(bool founders)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            OceanWorld.World=OceanWorld.Ochre;
            var towns=new System.Collections.Generic.List<LifeTown>();
            while(!LifeTown.Around(-1170155,2025325,80,towns)) yield return Frames(1);
            var town=towns[0];
            var day=WorldClimate.DayAt(OceanWorld.World,town.East/OceanWorld.Radius,town.North/OceanWorld.Radius,town.Height,0);
            double time=day.Sunrise+5*3600;
            BinarySystem.Reset(time);
            game.Local.ManualEntry((town.East+62)/OceanWorld.Radius,town.North/OceanWorld.Radius,town.Height+2,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Set("Sun",SolarSystem.Observe(game));
            IEnumerator Settle()
            {
                for(int i=0;i<100 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    game.Fauna.Cellars(1f/60);
                    yield return Frames(1);
                }
            }
            yield return Settle();
            int door=0;
            for(;door<town.Mouths.Length;door+=2)
            {
                var m=town.Mouths[door];
                var loose=ColonyField.TrayOffset(town,door,true);
                var field=game.Fauna.Colonies;
                if(field.TrayTarget(m.East,m.North,out _,out _,out var set,out _) && set==KeeperTray.Action.Set &&
                    field.TrayTarget(m.East+loose.x,m.North+loose.y,out _,out _,out var gather,out _) &&
                    gather==KeeperTray.Action.Gather) break;
            }
            if(door>=town.Mouths.Length) throw new InvalidOperationException("No clear mouth");
            var mouth=town.Mouths[door];
            var pan=ColonyField.TrayOffset(town,door,false);
            var outwards=new Vector2(-pan.y,pan.x).normalized;
            var aim=pan*.51f+outwards*.085f;
            var from=aim+outwards*.79f+pan*.5f;
            Vector3 At(Vector2 offset,float height)
            {
                double x=mouth.East+offset.x,z=mouth.North+offset.y;
                if(!Bare(x,z,out float y)) throw new InvalidOperationException("Missing ground");
                return Place(x,z,y+height);
            }
            var eye=At(from,.34f);
            game.eyes.fieldOfView=33;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(At(aim,.046f)-eye,Quaternion.Inverse(game.Rotation)*Vector3.up));
            var pack=game.Pack.Store;
            pack.Add(Inventory.Tool.Aluminium);
            void Use(KeeperTray.Action action,bool expected=true)
            {
                if(game.UseTray(town,door,action)!=expected) throw new InvalidOperationException(action.ToString());
            }
            Use(KeeperTray.Action.Gather);
            Use(KeeperTray.Action.Gather,false);
            Use(KeeperTray.Action.Set);
            Use(KeeperTray.Action.Set,false);
            for(int i=0;i<KeeperTray.Full;i++) Use(KeeperTray.Action.Fill);
            Use(KeeperTray.Action.Fill,false);
            var saved=JsonUtility.ToJson(new JourneyRecord {Trays=game.SaveTrays()});
            game.RestoreTrays(JsonUtility.FromJson<JourneyRecord>(saved).Trays);
            if(game.Trays[town.Seed].count!=KeeperTray.Full) throw new InvalidOperationException("Lost skins");
            yield return Settle();
            if(founders)
            {
                game.Pack.Stow();
                Call(game,"SetStation",Expedition.Station.Walking);
                foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
                var feet=At(pan+outwards*.78f,.01f);
                game.transform.position=feet;
                eye=At(pan+outwards*.78f,.99f);
                game.eyes.fieldOfView=40;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(At(pan+outwards*.09f,.045f)-eye,Quaternion.Inverse(game.Rotation)*Vector3.up));
                game.Fauna.Cellars(.1f);
                yield return Frames(1);
                time+=250;
                IEnumerator Watch(int frames,bool hold=false)
                {
                    for(int i=0;i<frames;i++)
                    {
                        BinarySystem.Reset(time+=.1);
                        game.Fauna.Cellars(.1f);
                        KeeperInput(hold,.1f);
                        yield return Frames(1);
                    }
                }
                yield return Watch(165);
                var tray=game.Trays[town.Seed];
                if(tray.count!=1 || tray.founders.visits!=2) throw new InvalidOperationException($"Visits {tray.founders.visits}, skins {tray.count}");
                // Keep one storm clock across a dry evening and the next wet one.
                double lat=town.East/OceanWorld.Radius,lon=town.North/OceanWorld.Radius;
                WorldClimate.Day Read(double t) => WorldClimate.DayAt(OceanWorld.World,lat,lon,town.Height,t);
                WorldClimate.Day Evening(double noon)
                {
                    double sunset=noon+Read(noon).Sunset;
                    var sky=Read(sunset);
                    sunset+=sky.Sunset-(sky.Sunlit?0:sky.Length);
                    for(int i=1;i<=30;i++)
                    {
                        double t=sunset+600*i;
                        if(town.Awake(t) && town.Awake(t+30)) return Read(t);
                    }
                    throw new InvalidOperationException("No mild evening");
                }
                var dry=Evening(day.Sunrise+day.Length*1.25);
                var wet=Evening(dry.Epoch+dry.Length*.75);
                double lead=0;
                while(town.Rained(dry,lead) || !town.Rained(wet,lead))
                {
                    lead+=SolarSystem.DayOf(OceanWorld.Ochre);
                    if(lead>5e8) throw new InvalidOperationException("No wet evening");
                }
                void Visit(WorldClimate.Day sky)
                {
                    BinarySystem.Reset(time=sky.Epoch);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Airflow.Seek((float)(time+lead),town.Height,OceanWorld.Point(lat,lon));
                }
                Visit(dry);
                yield return Watch(25,true);
                if(game.Trays[town.Seed].founders.departing) throw new InvalidOperationException("Departed without rain");

                Visit(wet);
                var lamp=UnityEngine.Object.Instantiate(Part<Light>(game.Tools,"beam"),game.eyes.transform);
                lamp.transform.localPosition=new Vector3(.10f,-.04f,.04f);
                lamp.transform.localRotation=Quaternion.identity;
                lamp.enabled=true;
                lamp.intensity=3;
                lamp.gameObject.SetActive(true);
                const float dt=1f/30;
                var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
                using var film=File.Create(Path.Combine(Folder,"founders-film.txt"));
                using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"founders-audio.txt")));
                using var notes=new StreamWriter(Path.Combine(Folder,"founders.txt")){AutoFlush=true};
                notes.WriteLine($"stereo s16le {AudioSettings.outputSampleRate} Hz, town {town.Seed} door {door}, dry {dry.Epoch:R} wet {wet.Epoch:R} lead {lead:R} sand {wet.Now:F1}");
                float prior=Time.captureDeltaTime,volume=AudioListener.volume;
                Time.captureDeltaTime=dt;
                bool recording=!CheckingKeepers && AudioRenderer.Start();
                AudioListener.volume=game.Settings.volume;
                try
                {
                    for(int frame=0;frame<450;frame++)
                    {
                        BinarySystem.Advance(dt);
                        var target=At(Vector2.Lerp(pan*.55f,pan,Mathf.SmoothStep(0,1,(frame-210)/70f)),.075f);
                        game.eyes.fieldOfView=Mathf.Lerp(42,52,Mathf.SmoothStep(0,1,(frame-360)/35f));
                        game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Quaternion.Inverse(game.Rotation)*Vector3.up));
                        game.weather.Simulate(game,dt);
                        game.Fauna.Cellars(dt);
                        bool ready=game.Fauna.Colonies.ReadyFounders(town,door);
                        if(frame is 180 or 330)
                        {
                            var expected=frame==180?KeeperTray.Action.None:KeeperTray.Action.Sleep;
                            if(!game.Fauna.Colonies.TrayTarget(mouth.East+pan.x,mouth.North+pan.y,out _,out _,out var action,out _) ||
                                action!=expected) throw new InvalidOperationException($"Tray at frame {frame}: {action}, expected {expected}");
                        }
                        KeeperInput(frame>=322 && frame<350 || frame>=360,dt);
                        if(frame%30==0) notes.WriteLine($"{frame} departing {game.Trays[town.Seed].founders.departing} ready {ready} held {game.Fauna.SleepProgress}");
                        if(frame<240 && (ready || game.Fauna.SleepProgress>0) || frame==359 && (game.Fauna.SleepProgress!=0 ||
                            game.Trays[town.Seed].founders.claim.Held)) throw new InvalidOperationException("Early claim");
                        yield return Frames(1);
                        if(recording)
                        {
                            int count=AudioRenderer.GetSampleCountForCaptureFrame();
                            using var buffer=new NativeArray<float>(2*count,Allocator.Temp);
                            if(count>0 && AudioRenderer.Render(buffer))
                                foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                        }
                        if(CheckingKeepers) continue;
                        if(frame==345) Save("cellarer-founders");
                        if(frame==445) Save("cellarer-bed");
                        Grab(image);
                        var jpg=image.EncodeToJPG(92);
                        film.Write(jpg,0,jpg.Length);
                    }
                }
                finally
                {
                    if(recording) AudioRenderer.Stop();
                    Time.captureDeltaTime=prior;
                    AudioListener.volume=volume;
                    UnityEngine.Object.Destroy(image);
                    UnityEngine.Object.Destroy(lamp.gameObject);
                }
                var record=JsonUtility.ToJson(new JourneyRecord {Trays=game.SaveTrays()});
                game.RestoreTrays(JsonUtility.FromJson<JourneyRecord>(record).Trays);
                var restored=game.Trays[town.Seed];
                if(restored.founders.sealedBed || !restored.founders.claim.Held || restored.founders.id!=tray.founders.id ||
                    restored.count!=1 || restored.founders.claim.first!=tray.founders.Animal(town.Seed,0) ||
                    restored.founders.claim.second!=tray.founders.Animal(town.Seed,1))
                    throw new InvalidOperationException("Awake founders changed on reload");
                Use(KeeperTray.Action.Recover,false);
                if(CheckingKeepers)
                {
                    for(int i=0;i<26;i++)
                    {
                        BinarySystem.Advance(.1f);
                        game.Fauna.Cellars(.1f);
                        KeeperInput(i>0,.1f);
                        yield return Frames(1);
                    }
                    Press();
                    if(!game.Trays[town.Seed].founders.sealedBed) throw new InvalidOperationException("Did not seal "+game.Prompt);
                    File.WriteAllText(Path.Combine(Folder,"pair.json"),JsonUtility.ToJson(new JourneyRecord {Trays=game.SaveTrays()}));
                }
                notes.WriteLine("Both visits, wet departure, interrupted hold, awake claim and reload passed");
                game.enabled=true;
                yield break;
            }
            Save("cellarer-tray");
            Use(KeeperTray.Action.Recover);
            Use(KeeperTray.Action.Recover,false);
            var noon=day.Sunrise+day.Length/4;
            System.IO.File.WriteAllText(System.IO.Path.Combine(Folder,"cellarer-tray.txt"),
                $"Mouth {door}, gathered, set, filled, reloaded, recovered. Noon {town.Sand(noon):F1} C{town.Opening(noon)}");
            game.enabled=true;
        }

        [LookView("cellarer-signs")]
        static IEnumerator CellarerSigns(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            OceanWorld.World=OceanWorld.Ochre;
            var towns=new System.Collections.Generic.List<LifeTown>();
            while(!LifeTown.Around(-1170155,2025325,80,towns)) yield return Frames(1);
            var town=towns[0];
            var day=WorldClimate.DayAt(OceanWorld.World,town.East/OceanWorld.Radius,town.North/OceanWorld.Radius,town.Height,0);
            double start=day.Sunrise;
            while(start<day.Sunrise+day.Length && town.Sand(start+3600)<60) start+=1;
            if(start>=day.Sunrise+day.Length || town.Crumbs().Ore<Matter.Quartz) throw new InvalidOperationException("Missing hot ore town");
            BinarySystem.Reset(start-2);
            game.Local.ManualEntry((town.East+62)/OceanWorld.Radius,town.North/OceanWorld.Radius,town.Height+2,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Set("Sun",SolarSystem.Observe(game));
            var turn=Quaternion.Inverse(game.Rotation);
            void Aim(int beat)
            {
                bool vent=beat==5;
                var m=town.Mouths[beat*2%5*town.Mouths.Length/5];
                double x=vent?town.East:m.East,z=vent?town.North:m.North;
                if(!Bare(x,z,out float y)) throw new InvalidOperationException("Missing ground");
                float a=vent?2*Mathf.PI*ColonyField.Roll(town.Seed,902,0):beat*.8f;
                var target=Place(x,z,y+(vent?.29f:.044f));
                var eye=target+turn*(new Vector3(Mathf.Sin(a),0,Mathf.Cos(a))*(vent?1.06f:.68f)+Vector3.up*(vent?.78f:.46f));
                game.eyes.fieldOfView=vent?31:27;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,turn*Vector3.up));
            }
            Aim(0);
            const float dt=1f/30;
            for(int i=0;i<110 || UnityEditor.ShaderUtil.anythingCompiling;i++)
            {
                game.weather.Simulate(game,dt);
                game.Fauna.Cellars(dt);
                yield return Frames(1);
            }
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"signs-film.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"signs-audio.txt")));
            using var notes=new StreamWriter(Path.Combine(Folder,"signs.txt")){AutoFlush=true};
            notes.WriteLine($"{AudioSettings.outputSampleRate} Hz stereo, town {town.Seed} at {start:R}, {town.Sand(start)} C, ore {town.Crumbs().Ore}");
            float prior=Time.captureDeltaTime,volume=AudioListener.volume;
            Time.captureDeltaTime=dt;
            bool recording=AudioRenderer.Start();
            AudioListener.volume=game.Settings.volume;
            try
            {
                for(int frame=0;frame<285;frame++)
                {
                    if(frame==21) BinarySystem.Reset(start+.1);
                    if(frame==208) BinarySystem.Reset(start+30-(start+town.Seed%30)%30-.55);
                    BinarySystem.Advance(dt);
                    Aim(frame>=208?5:Mathf.Min(4,frame/40));
                    game.weather.Simulate(game,dt);
                    game.Fauna.Cellars(dt);
                    var audio=Part<CellarerAudio>(game.Fauna.Colonies,"knocks");
                    if(audio is {HeatMouth:>=0}) notes.WriteLine($"Frame {frame} mouth {audio.HeatMouth} clip {Part<AudioSource>(audio,"voice").clip.name}");
                    yield return Frames(1);
                    if(recording)
                    {
                        int count=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var buffer=new NativeArray<float>(2*count,Allocator.Temp);
                        if(count>0 && AudioRenderer.Render(buffer))
                            foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    }
                    if(frame==238) Save("cellarer-signs");
                    Grab(image);
                    var jpg=image.EncodeToJPG(92);
                    film.Write(jpg,0,jpg.Length);
                }
            }
            finally
            {
                if(recording) AudioRenderer.Stop();
                Time.captureDeltaTime=prior;
                AudioListener.volume=volume;
                UnityEngine.Object.Destroy(image);
                game.enabled=true;
            }
        }

        [LookView("cellarer-town")]
        static IEnumerator CellarerTown(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            OceanWorld.World=OceanWorld.Ochre;
            var towns=new System.Collections.Generic.List<LifeTown>();
            var record=new System.Text.StringBuilder();
            foreach(var (east,north) in new[]{(-1170155,2025325),(536359,-3086461)})
            {
                while(!LifeTown.Around(east,north,80,towns)) yield return Frames(1);
                var town=towns[0];
                var day=WorldClimate.DayAt(OceanWorld.World,town.East/OceanWorld.Radius,town.North/OceanWorld.Radius,town.Height,0);
                var mouth=town.Mouths[0];
                foreach(string label in town.Alive?new[]{"morning","noon","chimney"}:new[]{"fallen"})
                {
                    bool close=label=="morning" || label=="noon";
                    double time=day.Sunrise+(label=="noon"?day.Length/4:5*3600);
                    double x=close?mouth.East:town.East,z=close?mouth.North:town.North;
                    if(!Bare(x,z,out float y)) throw new InvalidOperationException("Missing town ground");
                    BinarySystem.Reset(time);
                    game.Local.ManualEntry((x+18)/OceanWorld.Radius,z/OceanWorld.Radius,y+2,Vector3.zero);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    Set("Sun",SolarSystem.Observe(game));
                    var turn=Quaternion.Inverse(game.Rotation);
                    var target=Place(x,z,y+(close?.035f:town.Alive?.19f:.03f));
                    var sun=SolarSystem.Surface(OceanWorld.World,x/OceanWorld.Radius,z/OceanWorld.Radius,y,day.Sunrise+5*3600).Direction;
                    var side=Quaternion.AngleAxis(72,Vector3.up)*Vector3.ProjectOnPlane(sun,Vector3.up).normalized;
                    var eye=target+turn*(side*(close?.85f:1.75f)+Vector3.up*(close?.83f:.87f));
                    game.eyes.fieldOfView=close?30:42;
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,turn*Vector3.up));
                    var clock=new System.Diagnostics.Stopwatch();
                    for(int i=0;i<160 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                    {
                        game.weather.Simulate(game,1f/60);
                        if(i>=60 && i<160) clock.Start();
                        game.Fauna.Cellars(1f/60);
                        clock.Stop();
                        yield return Frames(1);
                    }
                    var door=town.At(mouth,time);
                    var heat=WorldClimate.Celsius(OceanWorld.World,x/OceanWorld.Radius,z/OceanWorld.Radius,y,y,time);
                    record.AppendLine($"{label} {x:F2} {z:F2} epoch {time:F2} ground {heat:F2} C depth {door.Depth} plug {door.Plug} spoil {town.Crumbs().Ore} CPU ms/frame {clock.Elapsed.TotalMilliseconds/100:F4}");
                    Save("cellarer-town-"+label);
                }
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(Folder,"cellarer-town.txt"),record.ToString());
            game.enabled=true;
        }

        // One town: at work in the morning, shut before a walker, the first lid
        // up when he has kept still, and noon.
        [LookView("cellarer-work")]
        static IEnumerator CellarerWork(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            OceanWorld.World=OceanWorld.Ochre;
            var towns=new System.Collections.Generic.List<LifeTown>();
            while(!LifeTown.Around(-1170155,2025325,80,towns)) yield return Frames(1);
            var town=towns[0];
            var day=WorldClimate.DayAt(OceanWorld.World,town.East/OceanWorld.Radius,town.North/OceanWorld.Radius,town.Height,0);
            double time=day.Sunrise+5*3600;
            var record=new System.Text.StringBuilder();
            CellarerCrowd crowd=null;
            void Tick(float dt)
            {
                BinarySystem.Reset(time+=dt);
                game.weather.Simulate(game,dt);
                game.Fauna.Cellars(dt);
            }
            IEnumerator Settle(double at)
            {
                time=at;
                BinarySystem.Reset(time);
                game.Local.ManualEntry((town.East+62)/OceanWorld.Radius,town.North/OceanWorld.Radius,town.Height+2,Vector3.zero);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                Set("Sun",SolarSystem.Observe(game));
                for(int i=0;i<100 || UnityEditor.ShaderUtil.anythingCompiling;i++) { Tick(1f/60); yield return Frames(1); }
                if(!game.Fauna.Colonies.TryCrowd(town,out crowd)) throw new InvalidOperationException("No Cellarers");
            }
            void Aim(Vector2 at,Vector2 from,float high,float fov)
            {
                double x=town.East+at.x,z=town.North+at.y,ex=x+from.x,ez=z+from.y;
                if(!Bare(x,z,out float y) || !Bare(ex,ez,out float floor)) throw new InvalidOperationException("Missing town ground");
                var target=Place(x,z,y+.06f);
                var eye=Place(ex,ez,floor+high);
                game.eyes.fieldOfView=fov;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Quaternion.Inverse(game.Rotation)*Vector3.up));
            }
            void Note(string label)
            {
                int out_=0,shut=0;
                foreach(var s in crowd.Seats) if(!s.Under) out_++;
                for(int m=0;m<crowd.Mouths.Length;m++) if(crowd.Lid(m)>=1) shut++;
                record.AppendLine($"{label} epoch {time:F1} ground {town.Sand(time):F1} C, {out_} in the open, {shut} of {crowd.Mouths.Length} lids shut");
                Save("cellarer-work-"+label);
            }
            yield return Settle(time);
            var sun=SolarSystem.Surface(OceanWorld.World,town.East/OceanWorld.Radius,town.North/OceanWorld.Radius,town.Height,time).Direction;
            var side=(Vector2)(Quaternion.AngleAxis(50,Vector3.forward)*new Vector2(sun.x,sun.z).normalized);
            // Over the back of one at work to the one that is nearest to it.
            (int who,int other) Pair(bool loaded)
            {
                var best=(0,0);
                float near=float.MaxValue;
                for(int i=0;i<CellarerCrowd.Most;i++)
                for(int j=0;j<CellarerCrowd.Most;j++)
                {
                    var a=crowd.Seats[i];
                    var b=crowd.Seats[j];
                    if(i==j || a.Under || b.Under || a.Guard || a.Pitch!=0 || b.Pitch!=0 || loaded && !a.Carries) continue;
                    float d=(a.At-b.At).magnitude;
                    if(d>.6f && d<near) (near,best)=(d,(i,j));
                }
                return best;
            }
            void Over((int who,int other) pair)
            {
                var at=crowd.Seats[pair.who].At;
                var way=(crowd.Seats[pair.other].At-at).normalized;
                var back=(Vector2)(Quaternion.AngleAxis(28,Vector3.forward)*-way);
                Aim(at+way*.45f,back*1.7f,.62f,40);
            }
            var clock=new System.Diagnostics.Stopwatch();
            var pair=Pair(false);
            int who=pair.who;
            for(int i=0;i<60;i++)
            {
                Over(pair);
                BinarySystem.Reset(time+=1f/60);
                game.weather.Simulate(game,1f/60);
                clock.Start();
                game.Fauna.Cellars(1f/60);
                clock.Stop();
                yield return Frames(1);
            }
            record.AppendLine($"CPU ms/frame {clock.Elapsed.TotalMilliseconds/60:F4}, shared Studio");
            Note("morning");
            int door=crowd.Nearest(crowd.Seats[who].At);
            var stand=crowd.Mouths[door]+side*2;
            double moved=time;
            Aim(crowd.Mouths[door],side*.9f,.6f,38);
            void Walker() => crowd.Walker(town.East+stand.x,town.North+stand.y,moved);
            for(int i=0;i<12*30;i++) { Walker(); Tick(1f/30); if(i%6==0) yield return Frames(1); }
            Note("shut");
            bool Up() { foreach(var s in crowd.Seats) if(!s.Under && s.Depth<.16f) return true; return false; }
            while(!Up() && time<moved+300) { Walker(); Tick(1f/20); if(time<moved+175 ? (int)(time*20)%40==0 : true) yield return Frames(1); }
            int first=System.Array.FindIndex(crowd.Seats,s=>!s.Under);
            if(first<0) throw new InvalidOperationException("Nobody came back");
            for(int i=0;i<30;i++) { Aim(crowd.Mouths[crowd.Nearest(crowd.Seats[first].At)],side*.9f,.5f,38); Tick(1f/60); yield return Frames(1); }
            record.AppendLine($"first nose {time-moved:F1} s after the last step");
            Note("back");
            yield return Settle(day.Sunrise+day.Length/4);
            for(int i=0;i<40;i++) { Aim(crowd.Mouths[door],side*2.4f,1.1f,45); Tick(1f/60); yield return Frames(1); }
            Note("noon");
            double evening=time;
            while(!town.Awake(evening) || !town.Awake(evening-3600)) evening+=600;
            yield return Settle(evening);
            for(int i=0;i<4000 && !crowd.Seats[Pair(true).who].Carries;i++) { Tick(1f/20); if(i%40==0) yield return Frames(1); }
            pair=Pair(true);
            for(int i=0;i<50;i++)
            {
                var s=crowd.Seats[pair.who];
                var front=new Vector2(Mathf.Sin(s.Heading),Mathf.Cos(s.Heading));
                Aim(s.At+front*.1f,front*.75f+new Vector2(front.y,-front.x)*.65f,.36f,36);
                Tick(1f/60);
                yield return Frames(1);
            }
            Note("evening");
            System.IO.File.WriteAllText(System.IO.Path.Combine(Folder,"cellarer-work.txt"),record.ToString());
            game.enabled=true;
        }

        [LookView("dewneck-garden")]
        static IEnumerator DewneckGarden(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            OceanWorld.World=OceanWorld.Ochre;
            const double east=1317590,north=-2734517.4;
            if(!OceanWorld.TryLand(east,north,out float deck,out _))
                throw new InvalidOperationException("Missing Dewneck rim");
            float ground=deck+LandingGear.Feet[0].y;
            var day=WorldClimate.DayAt(OceanWorld.World,east/OceanWorld.Radius,north/OceanWorld.Radius,ground,0);
            double morning=day.Sunrise+5*3600+60;
            BinarySystem.Reset(morning);
            game.Local.ManualEntry((east+24)/OceanWorld.Radius,north/OceanWorld.Radius,ground+2,Vector3.zero);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var eye=Place(east,north,ground+1.35f);
            var target=Place(east+.35,north+4,ground+.24f);
            game.eyes.fieldOfView=59;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
            foreach(var (label,time) in new[]{("morning",morning),("wave",morning+2.8),
                ("withdrawn",morning+6.8),("noon",day.Sunrise+day.Length/4)})
            {
                if(label=="wave") Tremor.Feel(east,north,Tremor.Step);
                BinarySystem.Reset(time);
                Set("Sun",SolarSystem.Observe(game));
                for(int i=0;i<120 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    game.Fauna.Tick(1f/60);
                    yield return Frames(1);
                }
                Save("dewneck-garden-"+label);
            }
            game.enabled=true;
        }

        [LookView("dawnflush")]
        static IEnumerator DawnflushRim(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            OceanWorld.World=OceanWorld.Ochre;
            const double east=-1083655,north=-232467;
            double lat=east/OceanWorld.Radius,lon=north/OceanWorld.Radius;
            if(!OceanWorld.TryLand(east,north,out float deck,out var normal))
                throw new InvalidOperationException("Missing Dawnflush rim");
            float ground=deck+LandingGear.Feet[0].y;
            var day=WorldClimate.DayAt(OceanWorld.World,lat,lon,ground,0);
            double rise=day.Sunrise;
            var dawn=WorldClimate.DayAt(OceanWorld.World,lat,lon,ground,rise);
            double morning=rise+dawn.Until(0,true)+7200;
            var sun=SolarSystem.Surface(OceanWorld.World,lat,lon,ground,morning).Direction;
            var side=Quaternion.AngleAxis(65,Vector3.up)*Vector3.ProjectOnPlane(sun,Vector3.up).normalized;
            foreach(var (label,time) in new[]{("before",rise-600),("thawed",morning),("noon",rise+day.Length/4)})
            {
                BinarySystem.Reset(time);
                game.Local.ManualEntry((east+12)/OceanWorld.Radius,lon,ground+2,Vector3.zero);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                var turn=Quaternion.Inverse(game.Rotation);
                var target=Place(east,north,ground);
                var eye=target+turn*(side*1.95f+normal*1.45f);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,turn*Vector3.up));
                for(int i=0;i<120;i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
                yield return Still("dawnflush-"+label,eye,target,turn*Vector3.up,59);
            }
            game.enabled=true;
        }

        static IEnumerator PanNight(bool rim)
        {
            OceanWorld.World=OceanWorld.Ochre;
            game.enabled=false;
            Set("InOrbit",false);
            const double east=-309814.394,north=2206190.446;
            double lat=east/OceanWorld.Radius,lon=north/OceanWorld.Radius;
            float ground=OceanWorld.Height(east,north);
            var site=new WorldClimate.OchreAir(east,north);
            var day=WorldClimate.DayAt(OceanWorld.World,lat,lon,ground,0);
            double rise=day.Sunrise+day.Length,midnight=rise-day.Length*.25;
            float calm=0,dry=0,best=0;
            for(int i=1;i<=500;i++)
            {
                float t=i*600;
                var dew=site.At(midnight,t);
                float score=Mathf.Min(dew.FogDensity,site.At(rise-3900,t).FogDensity);
                if(score>best) { calm=t; best=score; }
                if(!dew.GroundFog && dry==0) dry=t;
            }
            if(rim) { yield return PanApproach(lat,lon,midnight,calm); yield break; }
            var sun=SolarSystem.Surface(OceanWorld.World,lat,lon,ground,rise).Direction;
            var forward=Vector3.ProjectOnPlane(sun,Vector3.up).normalized;
            var beam=Part<Light>(game.Tools,"beam");
            var lamp=UnityEngine.Object.Instantiate(beam,game.eyes.transform);
            lamp.transform.localPosition=new Vector3(.26f,-.24f,.4f);
            lamp.transform.localRotation=Quaternion.identity;
            lamp.intensity=160;
            foreach(var (hour,epoch,clock) in new[]{("midnight",midnight,calm),("before",rise-3900,calm),
                ("sunrise",rise+2600,calm),("dry",midnight,dry)})
            foreach(bool foot in new[]{true,false})
            {
                string label="pan-"+hour+(foot?"-foot":"-flight");
                BinarySystem.Reset(epoch);
                float h=ground+(foot?4:26);
                var from=Along(lat,lon,Mathf.Atan2(-forward.x,-forward.z),32);
                game.Local.ManualEntry(from.latitude,from.angle,h,Vector3.zero);
                game.weather.Airflow.Seek(clock,h,OceanWorld.Point(lat,lon));
                var level=Quaternion.Inverse(game.Rotation);
                var eye=level*(forward*32+Vector3.up*(ground+(foot?1.7f:26)-h));
                // Keep the stationary suit behind the lens while the camera
                // samples weather at the same point at both heights.
                game.transform.position=eye-level*(forward*8+Vector3.up*1.7f);
                game.eyes.transform.SetPositionAndRotation(eye,level*Quaternion.LookRotation(forward-Vector3.up*(foot?.12f:.38f)));
                game.eyes.fieldOfView=62;
                lamp.gameObject.SetActive(foot);
                typeof(HeldTools).GetProperty("Current").SetValue(game.Tools,foot?Inventory.Tool.Lamp:Inventory.Tool.None);
                for(int i=0;i<500;i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
                Debug.Log($"LOOK {label} ground {ground} epoch {epoch} weather {clock} fog {site.At(epoch,clock).FogDensity:F4} strength {Shader.GetGlobalVector("_PanFog"):F4} slab {Shader.GetGlobalVector("_PanSlab"):F2}");
                yield return Settle(label);
                if(hour!="midnight") continue;
                var fog=new WeatherFog();
                var watch=System.Diagnostics.Stopwatch.StartNew();
                fog.Upload(game,east,north,h,h,false,1f/60);
                double cold=watch.Elapsed.TotalMilliseconds;
                for(int i=0;i<1200;i++) fog.Upload(game,east,north,h,h,false,1f/60);
                watch.Restart();
                for(int i=0;i<300;i++) fog.Upload(game,east,north,h,h,false,1f/60);
                double warm=watch.Elapsed.TotalMilliseconds/300;
                fog.Dispose();
                Shader.SetGlobalVector("_PanFog",Vector4.zero);
                yield return Frames(12);
                var timing=new FrameTiming[1];
                double gpu=0;
                int count=0;
                for(int i=0;i<60;i++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                    { gpu+=timing[0].gpuFrameTime; count++; }
                }
                Debug.Log($"LOOK {label} clear gpu {gpu/Math.Max(1,count):F3} fog CPU cold {cold:F3} warm {warm:F4} ms");
            }
            UnityEngine.Object.Destroy(lamp.gameObject);
        }

        // Fly from dry ground over the rim and out above the bank. The bank must
        // stand ahead before the ship reaches it, and must not jump on the way.
        static IEnumerator PanApproach(double lat,double lon,double epoch,float clock)
        {
            float best=float.MaxValue,bearing=0;
            bool Dry(float b,int d)
            {
                var p=Along(lat,lon,b,d);
                return new WorldClimate.OchreAir(p.latitude*OceanWorld.Radius,p.angle*OceanWorld.Radius).At(epoch,clock).FogDensity<.02f;
            }
            for(int i=0;i<16;i++)
            {
                float b=i*Mathf.PI/8;
                for(int d=96;d<best && d<=4000;d+=48)
                {
                    if(!Dry(b,d) || !Dry(b,d+150) || !Dry(b,d+400)) continue;
                    best=d;
                    bearing=b;
                }
            }
            if(best>4000) throw new InvalidOperationException("No dry rim within 4 km of the pan");
            Debug.Log($"LOOK pan rim {best} m at bearing {bearing*Mathf.Rad2Deg:F0}");
            var heading=new Vector3(-Mathf.Sin(bearing),0,-Mathf.Cos(bearing));
            BinarySystem.Reset(epoch);
            typeof(HeldTools).GetProperty("Current").SetValue(game.Tools,Inventory.Tool.None);
            // Hold one height over the datum, as a pilot does.
            float level=0;
            for(int d=-400;d<=400;d+=50)
            {
                var p=Along(lat,lon,bearing,best+d);
                level=Mathf.Max(level,Height(p.latitude,p.angle)+26);
            }
            void Fly(double from)
            {
                // The ship is at the origin. Look out from ahead of it.
                var p=Along(lat,lon,bearing,from+32);
                game.Local.ManualEntry(p.latitude,p.angle,level,Vector3.zero);
                game.weather.Airflow.Seek(clock,level,OceanWorld.Point(p.latitude,p.angle));
                var turn=Quaternion.Inverse(game.Rotation);
                game.transform.position=turn*(24*heading-1.7f*Vector3.up);
                game.eyes.transform.SetPositionAndRotation(turn*(32*heading),turn*Quaternion.LookRotation(heading-.14f*Vector3.up));
                game.weather.Simulate(game,1f/60);
            }
            game.eyes.fieldOfView=62;
            foreach(int d in new[]{400,150,0,-250})
            {
                for(int i=0;i<400;i++) { Fly(best+d); yield return Frames(1); }
                yield return Settle($"pan-approach-{(d<0?"over":"out")}{Math.Abs(d)}");
            }
            for(int i=0;i<200;i++) { Fly(best+150); yield return Frames(1); }
            var small=RenderTexture.GetTemporary(96,54,0,RenderTextureFormat.ARGB32);
            var image=new Texture2D(96,54,TextureFormat.RGB24,false);
            byte[] last=null;
            var steps=new System.Collections.Generic.List<(float change,int metre)>();
            for(int d=150;d>=-150;d--)
            {
                Fly(best+d);
                yield return Frames(1);
                var prior=RenderTexture.active;
                Graphics.Blit(GameViewTarget(),small);
                RenderTexture.active=small;
                image.ReadPixels(new Rect(0,0,96,54),0,0);
                RenderTexture.active=prior;
                var now=image.GetRawTextureData();
                if(last!=null)
                {
                    float sum=0;
                    for(int i=0;i<now.Length;i++) sum+=Math.Abs(now[i]-last[i]);
                    steps.Add((sum/now.Length,d));
                }
                last=now;
            }
            RenderTexture.ReleaseTemporary(small);
            UnityEngine.Object.Destroy(image);
            steps.Sort((a,b)=>b.change.CompareTo(a.change));
            Debug.Log($"LOOK pan motion, levels of 255 a metre: median {steps[steps.Count/2].change:F3}, most "+
                string.Join(", ",steps.GetRange(0,6).ConvertAll(s=>$"{s.change:F3} at {s.metre} m")));
        }

        static IEnumerator Hours()
        {
            deadline+=1800;
            if(Only.StartsWith("hour-pan")) { yield return PanNight(Only=="hour-pan-rim"); yield break; }
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                string name=OceanWorld.Name(world).ToLowerInvariant();
                if(!Array.Exists(new[]{"day","dusk","night","eclipse"},s=>Wanted($"hour-{name}-{s}") || Wanted("hours"))) continue;
                OceanWorld.World=world;
                // The largest thing in this sky, and level ground under it.
                int main=world switch { 0=>4, 1=>0, 2=>3, 3=>2, _=>0 };
                var place=default(Lookout);
                var random=new System.Random(world);
                game.weather.Airflow.Seek(SkyClock,0,OceanWorld.Point(0,0));
                // On Vesper near the first landing and in the path of its eclipse.
                double range=world==0?.16:1;
                var ring=math.normalize(math.cross(BinarySystem.Centre(world,0)-SolarSystem.Centre(0),BinarySystem.Velocity(world,0)));
                for(int i=0;i<400000;i++)
                {
                    place=new Lookout { Latitude=(random.NextDouble()-.5)*1.1*range, Angle=(random.NextDouble()-.5)*2*Math.PI*range };
                    // Under the ring, where the others pass high overhead.
                    if(world>0 && Math.Abs(math.dot(Radial(place.Latitude,place.Angle),ring))>.4) continue;
                    // The camera stands 45 m from here, on whatever side.
                    float h=Height(place.Latitude,place.Angle);
                    bool level=h>4;
                    for(int n=0;n<8 && level;n++) level=Sees(place.Latitude,place.Angle,n*Mathf.PI/4,y=>Mathf.Abs(y-h)<3,45);
                    if(!level) continue;
                    bool shaded=world!=0;
                    for(double t=3000;t<5400 && !shaded;t+=120) shaded=SolarSystem.Surface(0,place.Latitude,place.Angle,0,t).Visibility<.01f;
                    if(!shaded) continue;
                    if(OceanWorld.HasAir(world) && !Forecast(place.Latitude,place.Angle,20000,f=>f.Storm<.34f && f.Coverage<.3f && f.Hazard.Hurricane==0)) continue;
                    break;
                }
                foreach(var (label,low,high) in new[]{("day",.35f,.8f),("dusk",-.03f,.05f),("night",-1f,-.3f),("eclipse",.12f,1f)})
                {
                    if(!Wanted($"hour-{name}-{label}") && !Wanted("hours")) continue;
                    // Look for the hour with most to see at once.
                    double best=-1, score=0;
                    for(double t=0;t<SolarSystem.Period*3;t+=label=="eclipse"?120:900)
                    {
                        var light=SolarSystem.Surface(world,place.Latitude,place.Angle,0,t);
                        if(light.Direction.y<low || light.Direction.y>high || label!="night" && (label=="eclipse")!=(light.Visibility<.02f) && light.Direction.y>.02f) continue;
                        double value=0;
                        for(int body=0;body<OceanWorld.WorldCount;body++)
                        {
                            if(body==world) continue;
                            var (toward,radius)=Overhead(body,place.Latitude,place.Angle,t);
                            if(toward.y is <.12f or >.8f) continue;
                            // How much of its lit half faces us.
                            float phase=.5f-.5f*Vector3.Dot(toward,light.Direction);
                            value+=(body==main?4:1)*(1-Mathf.Abs(toward.y-.42f))*(label=="eclipse"?1:Mathf.Clamp(phase,.05f,.8f));
                        }
                        if(value<=score) continue;
                        (score,best)=(value,t);
                        if(label=="eclipse") break;
                    }
                    string title=$"hour-{name}-{label}";
                    if(best<0) { Debug.Log($"LOOK {title} never happens here"); continue; }
                    place.Epoch=best;
                    var look=label=="eclipse"?Overhead(OceanWorld.WorldCount,place.Latitude,place.Angle,best).toward:
                        Overhead(main,place.Latitude,place.Angle,best).toward;
                    if(look.y<.05f) for(int body=0;body<OceanWorld.WorldCount;body++)
                        if(body!=world && Overhead(body,place.Latitude,place.Angle,best).toward.y>look.y) look=Overhead(body,place.Latitude,place.Angle,best).toward;
                    place.Bearing=Mathf.Atan2(look.x,look.z);
                    float pitch=Mathf.Max(8,Mathf.Asin(look.y)*Mathf.Rad2Deg-14);
                    sizing=title;
                    yield return Sky(title,place,Height(place.Latitude,place.Angle)+3,6,pitch,62);
                    sizing=null;
                    var frame=Quaternion.Inverse(game.Rotation);
                    for(int body=0;body<=OceanWorld.WorldCount;body++)
                    {
                        if(body==world) continue;
                        var (toward,radius)=Overhead(body,place.Latitude,place.Angle,best);
                        var at=game.eyes.WorldToViewportPoint(game.eyes.transform.position+frame*toward*100);
                        Debug.Log(FormattableString.Invariant($"LOOK {title} {best/3600:F1} h {(body==OceanWorld.WorldCount?"star":OceanWorld.Name(body))} elevation {Mathf.Asin(toward.y)*Mathf.Rad2Deg:F1} across {2*radius:F2} at {(at.z>0?at.x:-9):F3} {at.y:F3}"));
                    }
                }
            }
            game.enabled=true;
            BinarySystem.Reset();
        }

        // Leave Vesper from the point of its orbit that faces the destination
        // and take a picture early, in cruise, on the approach and on arrival.
        static IEnumerator Trips()
        {
            deadline+=1800;
            for(int world=1;world<OceanWorld.WorldCount;world++)
            {
                string name=OceanWorld.Name(world).ToLowerInvariant();
                if(!Wanted("trip-"+name) && !Wanted("trips")) continue;
                game.enabled=true;
                BinarySystem.Reset();
                var d=math.normalize(BinarySystem.Separation(0,world,0));
                Station(0,new Vector3((float)d.x,(float)d.y,(float)d.z),ProximityFlight.OrbitHeight);
                Set("Path",new Orbit(math.atan2(d.z,d.y),math.asin(d.x),0));
                typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
                game.Route.Select(world);
                game.Route.Observe(game.Path,game.Attitude);
                game.StopTurn(Quaternion.LookRotation(game.Route.Target,Vector3.forward));
                game.Route.Observe(game.Path,game.Attitude);
                if(!game.Route.Begin(game.Path,game.Rotation)) { Debug.LogError("LOOK FAILED no departure to "+name); continue; }
                float seconds=game.Route.SecondsLeft, far=game.Route.DistanceKm;
                foreach(var (stage,part) in new[]{("a",.06f),("b",.5f),("c",.93f),("d",2f)})
                {
                    for(int i=0;i<4000 && game.Route.Active && 1-game.Route.SecondsLeft/seconds<part;i++) yield return Frames(1);
                    if(stage=="d") yield return Frames(30);
                    game.enabled=false;
                    game.eyes.transform.SetPositionAndRotation(new Vector3(8,6,-30),Quaternion.LookRotation(new Vector3(-6,-2.5f,40)));
                    game.eyes.fieldOfView=58;
                    yield return Frames(20);
                    Debug.Log(FormattableString.Invariant($"LOOK trip-{name}-{stage} {game.Route.SecondsLeft:F1} of {seconds:F1} s left, {game.Route.DistanceKm:F0} of {far:F0} km, {game.Route.SpeedKm:F0} km/s, at {OceanWorld.Name(OceanWorld.World)} {game.Path.Altitude*.001:F1} km, {game.Path.Speed:F0} m/s"));
                    Save($"trip-{name}-{stage}");
                    yield return Frames(3);
                    game.enabled=true;
                }
                Expect(!game.Route.Active && OceanWorld.World==world && game.Path.OrbitSafe,"arrival at "+name);
            }
        }
    }
}
