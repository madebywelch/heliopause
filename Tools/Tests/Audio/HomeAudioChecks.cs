#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    // The ship idles thirty metres from a home. Renders what an ear gets in the
    // open, at the door and further in, prints level and spectrum, and keeps
    // each as a recording. HELIOPAUSE_LOOK_VIEWS=home-audio runs it.
    public static partial class HomeViews
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly float[] Bands={0,150,600,2400,24000};
        static readonly string[] Drive={"Propulsion audio","Drive rotor audio","Drive intake audio","Main exhaust audio","Lift exhaust audio","Drive frame audio"};
        static readonly List<float> ears=new();
        static bool taping;

        static IEnumerator Tape(int count)
        {
            for(int i=0;i<count;i++)
            {
                yield return null;
                int n=AudioRenderer.GetSampleCountForCaptureFrame();
                using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
                if(n==0 || !AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing audio frame");
                if(taping) foreach(float sample in buffer) ears.Add(sample);
            }
        }

        // Power of each band in full scale, from Hann windows of both channels.
        static double[] Spectrum()
        {
            const int size=8192;
            var power=new double[Bands.Length-1];
            var re=new double[size];
            var im=new double[size];
            int windows=0;
            for(int at=0;at+2*size<=ears.Count;at+=size,windows++)
            {
                for(int i=0;i<size;i++)
                {
                    double w=.5-.5*Math.Cos(2*Math.PI*i/size);
                    (re[i],im[i])=(w*ears[at+2*i],w*ears[at+2*i+1]);
                }
                for(int i=1,j=0;i<size;i++)
                {
                    int bit=size>>1;
                    for(;(j&bit)!=0;bit>>=1) j^=bit;
                    j^=bit;
                    if(i<j) ((re[i],re[j]),(im[i],im[j]))=((re[j],re[i]),(im[j],im[i]));
                }
                for(int span=2;span<=size;span<<=1)
                    for(int k=0;k<span/2;k++)
                    {
                        double c=Math.Cos(-2*Math.PI*k/span), s=Math.Sin(-2*Math.PI*k/span);
                        for(int a=k;a<size;a+=span)
                        {
                            int b=a+span/2;
                            double x=re[b]*c-im[b]*s, y=re[b]*s+im[b]*c;
                            (re[b],im[b],re[a],im[a])=(re[a]-x,im[a]-y,re[a]+x,im[a]+y);
                        }
                    }
                for(int i=1;i<size;i++)
                {
                    double hz=Math.Min(i,size-i)*(double)AudioSettings.outputSampleRate/size;
                    for(int b=0;b<power.Length;b++) if(hz>=Bands[b] && hz<Bands[b+1]) power[b]+=re[i]*re[i]+im[i]*im[i];
                }
            }
            // Half the square of a Hann window is lost, and two channels share the sum.
            for(int b=0;b<power.Length;b++) power[b]/=windows*(double)size*size*.375*2;
            return power;
        }
        static string Db(double power) => (10*Math.Log10(power+1e-14)).ToString("F1",System.Globalization.CultureInfo.InvariantCulture);

        static IEnumerator Hear(string name,bool ship,Dictionary<string,double> levels)
        {
            // The ship by itself, or everything that plays.
            var sources=UnityEngine.Object.FindObjectsByType<AudioSource>();
            foreach(var source in sources) source.mute=ship && Array.IndexOf(Drive,source.name)<0;
            yield return Tape(75);
            ears.Clear();
            taping=true;
            yield return Tape(150);
            taping=false;
            foreach(var source in sources) if(source) source.mute=false;
            var bands=Spectrum();
            double total=0;
            var line=new StringBuilder();
            foreach(double b in bands) { total+=b; line.Append(' ').Append(Db(b)); }
            string key=(ship?"ship ":"all ")+name;
            levels[key]=10*Math.Log10(total+1e-14);
            float metres=Vector3.Distance(game.eyes.transform.position,game.Bay?.Stations?game.Bay.Stations.TransformPoint(EngineSmoke.Bay):Engineering.Pivot);
            var storm=game.weather.StormSound;
            Debug.Log(FormattableString.Invariant($"LOOK home-audio {key}: {metres:F1} m from the drive, {levels[key]:F1} dBFS, bands to 150 600 2400 24000 Hz:{line} | turbine {game.engines.volume:F4} at {game.engines.GetComponent<AudioLowPassFilter>().cutoffFrequency:F0} Hz | wind {storm.Wind.volume:F4} rain {storm.Rain.volume:F4} exposure {storm.Exposure:F3}"));
            Record(key.Replace(' ','-'));
        }

        static void Record(string name)
        {
            int rate=AudioSettings.outputSampleRate, bytes=ears.Count*4;
            using var file=new BinaryWriter(File.Create(Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK"),name+".wav")));
            file.Write(Encoding.ASCII.GetBytes("RIFF"));
            file.Write(36+bytes);
            file.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            file.Write(16);
            file.Write((short)3);
            file.Write((short)2);
            file.Write(rate);
            file.Write(rate*8);
            file.Write((short)8);
            file.Write((short)32);
            file.Write(Encoding.ASCII.GetBytes("data"));
            file.Write(bytes);
            foreach(float sample in ears) file.Write(sample);
        }

        static void KnockLevel(string name)
        {
            int window=AudioSettings.outputSampleRate/10*2;
            double sum=0, peak=0;
            for(int i=0;i<ears.Count;i++)
            {
                sum+=ears[i]*ears[i];
                if(i>=window) sum-=ears[i-window]*ears[i-window];
                peak=Math.Max(peak,sum);
            }
            Require(peak>0,$"{name} loudest 100 ms {Db(peak/window)} dBFS");
            Record(name);
        }

        // CELLARER_AUDIO=1 HELIOPAUSE_LOOK_VIEWS=home-audio
        static IEnumerator Cellarers()
        {
            var settings=new FlightSettings();
            float volume=AudioListener.volume;
            var sources=UnityEngine.Object.FindObjectsByType<AudioSource>();
            foreach(var source in sources) source.mute=true;
            var root=new GameObject("Knock check");
            var town=new CellarerAudio(root.transform);
            var boot=root.AddComponent<AudioSource>();
            // Sand falls through to Soil in Footfalls. Level walk, unit weight.
            boot.clip=Resources.Load<AudioClip>("Footsteps/Soil1");
            boot.volume=1.12f*.37f*.8f*settings.steps;
            boot.panStereo=-.12f;
            var ring=new Vector3[10];
            if(!AudioRenderer.Start()) throw new InvalidOperationException("Audio renderer unavailable");
            try
            {
                AudioListener.volume=settings.volume;
                yield return Tape(10);
                ears.Clear();
                taping=true;
                boot.Play();
                yield return Tape(24);
                KnockLevel("sand");
                foreach(int distance in new[]{5,25})
                foreach(CellarerAudio.Signal signal in Enum.GetValues(typeof(CellarerAudio.Signal)))
                {
                    ears.Clear();
                    Require(town.Call(signal,ring),"first sender");
                    int hits=0;
                    for(int frame=0;frame<180;frame++)
                    {
                        var ear=game.eyes.transform;
                        for(int i=0;i<ring.Length;i++)
                            ring[i]=ear.position+ear.rotation*Quaternion.Euler(0,36*i,0)*Vector3.forward*distance;
                        if(town.Play(1f/30,ear.position,settings.nature,1,1,null)) hits++;
                        if(frame<15 && town.Call(signal,ring)) throw new InvalidOperationException("Overlapping Cellarer calls");
                        yield return Tape(1);
                    }
                    KnockLevel($"{signal}-{distance}m");
                    Require(hits==(signal==CellarerAudio.Signal.Heat?5:signal==CellarerAudio.Signal.Ship?30:6),$"{signal} {distance} m: {hits} hits");
                }
            }
            finally
            {
                taping=false;
                AudioRenderer.Stop();
                AudioListener.volume=volume;
                UnityEngine.Object.Destroy(root);
                foreach(var source in sources) if(source) source.mute=false;
            }
        }

        // XP_AUDIO=1 with home-audio. Exercise a minute of receipts without
        // recording a minute of silence once a seam stops paying.
        static IEnumerator ExperienceMix()
        {
            VesselAudio.ExperienceRun run=default;
            var miner=new PilotProgress { Format=1 };
            int ticks=0, paid=0;
            float last=-3, previous=1;
            for(int i=0;i<600;i++)
            {
                float now=i*.1f;
                float gain=run.Tick(now,false);
                if(gain>0)
                {
                    Require(now-last>=3 && gain<previous,"XP taps spaced and fading");
                    ticks++;
                    last=now;
                    previous=gain;
                }
                if(miner.Award(Experience.Ore,(int)Matter.Iron)) paid++;
            }
            Require(ticks==20 && paid==3 && run.Tick(70,false)==.22f,"XP cooldown and recovery");
            Debug.Log($"XP 60 s: {paid} iron awards from 600 attempts, {ticks} fading taps even if every attempt paid");

            // Preserve setup quest receipts. Clearing Paid lets AnnounceQuests
            // repay them after each ore award and drown out the taps.
            var progress=new PilotProgress { Format=1,XP=25,Paid=game.Attributes.Paid };
            game.ConfirmAttributes(progress,Experience.Ore,false);
            var bed=new GameObject("XP mix");
            var beam=new OreAudio(game,bed.transform);
            var score=bed.AddComponent<AudioSource>();
            score.clip=Resources.Load<AudioClip>(MusicDirector.Recording(MusicDirector.Mood.Landfall));
            // Home views mute music. Play this one track at default settings.
            score.volume=.9f*new FlightSettings().music;
            score.Play();
            float start=Time.unscaledTime;
            int step=0;
            float[] at={1.8f,2.2f,5.1f,6.1f};
            while(Time.unscaledTime-start<8)
            {
                float t=Time.unscaledTime-start;
                beam.Tick(t<7,true,false,.5f,0,default,0,Matter.Iron);
                if(t>=.5f && step==0) { game.sounds.QuestTap(); step++; }
                if(step>0 && step<=at.Length && t>=at[step-1])
                {
                    Require(game.Attributes.XP==progress.XP,"no unrelated XP during capture");
                    Require(progress.Award(Experience.Ore,(int)(step==4?Matter.Copper:Matter.Iron)),"ore XP");
                    game.ConfirmAttributes(progress,Experience.Ore,true);
                    Debug.Log($"XP capture {ears.Count/2} samples: {progress.XP} XP level {progress.Level}");
                    step++;
                }
                yield return null;
            }
            Require(score.isPlaying && score.time>0,"Landfall playing during XP capture");
            UnityEngine.Object.Destroy(bed);
            Require(progress.Level==1,"ore crossed first level");
        }

        // QUEST_AUDIO=1 with home-audio, Swift, site seed 987735 and a fresh save root.
        // Follow the existing short journey through the first powered furnace.
        static IEnumerator QuestMix(bool experience=false)
        {
            if(experience)
            {
                // Let setup rewards and their nine-second fade expire off tape.
                float ready=Time.unscaledTime+10;
                while(Time.unscaledTime<ready) yield return null;
            }
            var route=new Stack<IEnumerator>();
            route.Push(experience?ExperienceMix():Power());
            var previous=only;
            float master=AudioListener.volume;
            using var log=new StreamWriter(Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK"),"quest.tsv"));
            ears.Clear();
            if(!AudioRenderer.Start()) throw new InvalidOperationException("Missing quest mix");
            try
            {
                if(!experience) only="power-journey-cable";
                while(route.Count>0)
                {
                    var step=route.Peek();
                    if(!step.MoveNext()) { route.Pop(); continue; }
                    if(step.Current is IEnumerator inner) { route.Push(inner); continue; }
                    AudioListener.volume=game.Settings.volume;
                    yield return step.Current;
                    log.Write(ears.Count/2);
                    void Voice(AudioSource v,AudioClip clip,float gain)
                    {
                        if(!v || !clip || v.mute || v.volume<=0) return;
                        float d=Vector3.Distance(v.transform.position,game.eyes.transform.position);
                        log.Write(FormattableString.Invariant($"\t{clip.name}:{gain*v.volume:F4}:{d:F2}"));
                    }
                    foreach(var v in UnityEngine.Object.FindObjectsByType<AudioSource>())
                        if(v.isPlaying) Voice(v,v.clip,1);
                    foreach(var hit in OneShots.Recent)
                        if(hit.until>Time.unscaledTime) Voice(hit.source,hit.clip,hit.gain);
                    log.WriteLine();
                    int n=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
                    if(n<=0 || !AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing quest frame");
                    foreach(float sample in buffer) ears.Add(sample);
                }
            }
            finally
            {
                AudioListener.volume=master;
                AudioRenderer.Stop();
                only=previous;
                Record("quest");
                ears.Clear();
            }
        }

        static IEnumerator Listening()
        {
            bool experience=Environment.GetEnvironmentVariable("XP_AUDIO")=="1";
            if(experience || Environment.GetEnvironmentVariable("QUEST_AUDIO")=="1")
            {
                yield return QuestMix(experience);
                yield break;
            }
            if(Environment.GetEnvironmentVariable("CELLARER_AUDIO")=="1")
            {
                yield return Cellarers();
                yield break;
            }
            Clear();
            BinarySystem.Reset(0);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            // Clear ground that puts the first room thirty metres from the drive.
            var bay=new Vector3(0,0,-9);
            HomeAnchor anchor=default;
            float off=float.PositiveInfinity;
            for(float r=18;r<40;r+=2)
            {
                HomeAnchor spot;
                try { spot=Find(2,4,2.6f,0,0,r,r+2); }
                catch(InvalidOperationException) { continue; }
                float miss=Mathf.Abs((World(new HomeSite { Anchor=spot },new Vector3(0,0,-.5f))-bay).magnitude-30);
                if(miss<off) (anchor,off)=(spot,miss);
            }
            HomeSite site=null;
            var ways=new Dictionary<ushort,HomeKind> { [K(0,0,0,2)]=HomeKind.Door };
            Room(ref site,anchor,0,1,0,1,ways);
            Must(ref site,anchor,HomeKind.Door,K(0,2,0,2),true);
            Room(ref site,anchor,0,1,2,3);
            var seat=typeof(Expedition).GetMethod("SetStation",Hidden);
            place(new Vector3(0,.05f,8.7f),0);
            seat.Invoke(game,new object[]{Expedition.Station.Helm});
            if(!game.EngineOn) game.HelmAction("Engine");
            yield return frames(100);
            seat.Invoke(game,new object[]{Expedition.Station.Walking});
            Require(game.EngineOn && site.Rooms.Count==2,"the drive idles and the home has two rooms");

            void Swing(ushort key,bool open)
            {
                var edit=new HomeEdit { Action=HomeAction.SetState, Site=site.Id, Revision=site.Revision, Key=key, State=open?HomePart.Open:(byte)0 };
                if(site.Parts[key].Is(HomePart.Flipped)) edit.State|=HomePart.Flipped;
                Require(Ledger.Commit(edit,Free,out _)==HomeRefusal.None && site.Parts[key].Is(HomePart.Open)==open,open?"the door opens":"the door shuts");
            }
            var outer=new Vector3(0,.05f,-.5f);
            var inner=new Vector3(1.5f,.05f,7.5f);
            Vector3 Grass(Vector3 p) { game.Home.Ground(OceanWorld.World,game.Latitude*OceanWorld.Radius+(game.Rotation*p).x,game.SurfaceAngle*OceanWorld.Radius+(game.Rotation*p).z,out float y);
                return Quaternion.Inverse(game.Rotation)*new Vector3((game.Rotation*p).x,y-game.Local.Position.y+.05f,(game.Rotation*p).z); }
            // As far from the drive as the first room, along the same line but beside the home.
            var way=World(site,outer)-bay;
            way.y=0;
            var lawn=bay+Quaternion.Euler(0,25,0)*way;

            float volume=AudioListener.volume;
            game.Settings=new FlightSettings { music=0 };
            if(AudioSettings.GetConfiguration().speakerMode!=AudioSpeakerMode.Stereo || !AudioRenderer.Start()) throw new InvalidOperationException("Stereo audio renderer unavailable");
            AudioListener.volume=game.Settings.volume;
            var heard=new Dictionary<string,double>();
            try
            {
                foreach(bool wet in new[]{false,true})
                {
                    if(wet)
                    {
                        game.weather.DebugPanel.Set(game,WeatherPreset.Squall);
                        for(int i=0;i<900 && game.weather.Airflow.Rain<.35f;i++) yield return Tape(1);
                    }
                    string sky=wet?"-rain":"";
                    foreach(var (name,feet,open) in new[]{("beside",Grass(new Vector3(6.5f,0,-9)),false),("lawn",Grass(lawn),false),
                        ("door-open",World(site,outer),true),("door-shut",World(site,outer),false),("inner",World(site,inner),false)})
                    {
                        Stand(feet);
                        yield return Tape(2);
                        if(open) Swing(K(0,0,0,2),true);
                        else if(site.Parts[K(0,0,0,2)].Is(HomePart.Open)) Swing(K(0,0,0,2),false);
                        yield return Tape(60);
                        if(!wet) yield return Hear(name+sky,true,heard);
                        yield return Hear(name+sky,false,heard);
                    }
                }
            }
            finally
            {
                taping=false;
                AudioListener.volume=volume;
                AudioRenderer.Stop();
            }
            double lawnDb=heard["ship lawn"], shut=heard["ship door-shut"];
            Require(heard["ship beside"]>lawnDb+6,"the drive falls off with distance in the open");
            Require(heard["ship door-open"]>lawnDb-6 && shut<lawnDb-18 && heard["ship inner"]<shut-10,
                FormattableString.Invariant($"open door {heard["ship door-open"]-lawnDb:F1} dB, shut {shut-lawnDb:F1} dB, one room further in {heard["ship inner"]-lawnDb:F1} dB"));
            Clear();
        }
    }
}
#endif
