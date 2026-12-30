using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    // Foldrays in the flowering meadow of knotbloom-patch: one comes home with a full
    // throat, one rolls a pearl into its hollow, six sleep over each other.
    public static partial class LookViews
    {
        [LookView("foldray")]
        static IEnumerator FoldrayFilm(Vector3 spot,Vector3 light) => FoldrayHome(false);

        [LookView("foldray-return")]
        static IEnumerator FoldrayReturn(Vector3 spot,Vector3 light) => FoldrayHome(false,wild:true);

        [LookView("foldray-cost")]
        static IEnumerator FoldrayCost(Vector3 spot,Vector3 light) => FoldrayHome(true);

        [LookView("foldray-keeper")]
        static IEnumerator FoldrayKeeper(Vector3 spot,Vector3 light) => FoldrayHome(false,true);

        [LookView("foldray-shutter")]
        static IEnumerator FoldrayShutter(Vector3 spot,Vector3 light) => FoldrayHome(false,true,true);

        static IEnumerator FoldrayHome(bool cost,bool keeper=false,bool empty=false,bool wild=false)
        {
            deadline+=600;
            Helmet(false);
            game.Pack.Stow();
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            RunChecks.Planting t=null;
            foreach(var step in RunChecks.Plant(game,wild?821:722,4,true,x=>t=x)) yield return step;
            if(t.fault!=null) throw new InvalidOperationException(t.fault);
            var field=t.plants;
            var eyes=game.eyes;
            float Sun(double time) => SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,time).Direction.y;
            void Until(float height)
            {
                for(double d=0;d<SolarSystem.DayOf(0)*1.2;d+=300)
                {
                    if(Sun(BinarySystem.Time+d)<height || Sun(BinarySystem.Time+d+300)>=height) continue;
                    BinarySystem.Advance(d);
                    return;
                }
            }
            if(!wild) Until(.34f);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            game.weather.Simulate(game,1f/60);
            field.SowMeadow(true);
            FoldrayFamily family=null;
            if(wild)
            {
                t.feetEast=FoldrayFamily.East;
                t.feetNorth=FoldrayFamily.North;
                for(int k=0;k<90;k++)
                {
                    t.Stand(true);
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(false);
                    if(k%6==0) yield return null;
                }
                game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                family=field.CheckReturn(BinarySystem.Time);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                game.weather.Simulate(game,1f/60);
            }
            FaunaModels models=null;
            FoldrayNest nest=null;
            Texture2D image=null;
            GameObject ground=null;
            bool recording=false;
            float volume=AudioListener.volume;
            try
            {
                var inv=Quaternion.Inverse(game.Rotation);
                var up=inv*Vector3.up;
                Vector3 toSun=Vector3.ProjectOnPlane(inv*game.Sun.Direction,up).normalized;
                // The light falls into the mouth from the side.
                var facing=wild?inv*Vector3.forward:Quaternion.AngleAxis(8,up)*toSun;
                (double e,double n) Off(double e,double n,Vector3 way) { var w=game.Rotation*way; return (e+w.x,n+w.z); }
                var blooms=field.Blooms(BinarySystem.Time);
                var (east,north)=wild?(FoldrayFamily.East-FoldrayNest.Lip.x,FoldrayFamily.North-FoldrayNest.Lip.z):
                    field.Clearing(t.east,t.north,blooms);
                var face=game.Rotation*facing;
                // Sedge makes room for the stone, for the eye and for the way home.
                field.Refresh(true);
                for(int i=-14;i<=14;i++)
                for(int j=-14;j<=14;j++)
                {
                    if(!field.AimSedge(east+.12*i,north+.12*j,out var c,out _) || c.size<=0) continue;
                    FloraField.SedgePoint(c.Bed,out double se,out double sn);
                    var d=new Vector3((float)(se-east),0,(float)(sn-north));
                    float f=Vector3.Dot(d,face),b=(d-face*f).magnitude;
                    bool bloom=blooms.Exists(k=>Math.Abs(k.east-se)<.05 && Math.Abs(k.north-sn)<.05);
                    if(!(d.magnitude<(bloom?.24f:.42f) || f>0 && f<1.5f && b<(bloom?.14f:.34f+.12f*f))) continue;
                    c.bedX+=4000; c.carrier=-1; c.time=game.EcologyTime;
                    field.PutSedge(c);
                }
                field.Refresh(true);
                field.sedges.Clear();
                field.sedgeBeds.Clear();

                models=new FaunaModels();
                nest=new FoldrayNest(game.weather.Rock);
                // The stone settles into the lowest ground it covers.
                var origin=t.At(east,north,0);
                float sink=0;
                for(int k=0;k<8;k++)
                {
                    var o=Quaternion.AngleAxis(45*k,up)*facing*.13f;
                    var (e,n)=Off(east,north,o);
                    sink=Mathf.Min(sink,Vector3.Dot(t.At(e,n,0)-origin-o,up));
                }
                var mouth=t.At(Off(east,north,facing*.06f).e,Off(east,north,facing*.06f).n,0);
                origin+=up*Mathf.Max(sink,Vector3.Dot(mouth-origin,up)-.004f);
                var turn=Quaternion.LookRotation(facing,up);
                var home=Matrix4x4.TRS(origin,turn,Vector3.one);
                Vector3 In(float x,float y,float z) => home.MultiplyPoint3x4(new Vector3(x,y,z));
                float size=FaunaModels.Build(FaunaKinds.Foldray).Size;
                FaunaContact Ray(uint id) => new() {Species=FaunaKinds.Foldray,Id=id,Scale=size,FullScale=size,Forward=facing,
                    Travel=Vector2.up,Normal=up,Up=up,Maturity=1,Vitality=1};
                void Eye(Vector3 from,Vector3 to,float fov)
                {
                    eyes.nearClipPlane=.02f;
                    eyes.fieldOfView=fov;
                    eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(to-from,up));
                }
                FaunaContact Sleeper(int i,uint id,float rest)
                {
                    var (at,q)=FoldrayNest.Bed(i);
                    var a=Ray(id);
                    a.Position=home.MultiplyPoint3x4(at);
                    a.Forward=turn*q*Vector3.forward;
                    a.Normal=turn*q*Vector3.up;
                    a.Rest=rest;
                    return a;
                }
                // The wings beat 13 times a second, too fast for a film of 30 frames.
                const int rate=60;
                const float step=1f/rate;
                Time.captureDeltaTime=step;
                float clock=20;
                // Clouds drift over the meadow. Wait for the sun, at most a quarter of an hour.
                IEnumerator Sunlight()
                {
                    var probe=new Texture2D(64,36,TextureFormat.RGB24,false);
                    float darkest=float.MaxValue;
                    for(int trial=0;trial<30;trial++)
                    {
                        Eye(In(0,.5f,.6f),In(0,0,.35f),30);
                        for(int i=0;i<6;i++) { game.weather.Simulate(game,step); yield return Frames(1); }
                        Grab(probe);
                        float light=0;
                        foreach(var c in probe.GetPixels()) light+=c.grayscale/(64*36);
                        darkest=Mathf.Min(darkest,light);
                        Debug.Log($"LOOK foldray light {light:F3} after {trial} waits");
                        if(light>1.5f*darkest) break;
                        BinarySystem.Advance(30);
                        game.weather.Simulate(game,30);
                    }
                    UnityEngine.Object.Destroy(probe);
                }

                if(keeper)
                {
                    HomeParts.Load();
                    ground=new GameObject("Pearl path light");
                    var lamp=ground.AddComponent<Light>();
                    var marker=new PearlLight();
                    if(empty)
                    {
                        yield return Sunlight();
                        foreach(bool open in new[]{false,true})
                        {
                            for(int i=0;i<90 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                            {
                                game.weather.Simulate(game,step);
                                field.Refresh(false);
                                Eye(In(-.13f,.19f,.63f),In(.014f,.052f,0),26);
                                HomePearls.DrawShutter(nest,home,open);
                                marker.Draw(In(.23f,.004f,.11f),turn*Quaternion.Euler(0,22,0),lamp);
                                yield return Frames(1);
                            }
                            Save(open?"foldray-shutter-open":"foldray-shutter");
                        }
                        yield break;
                    }
                    family=new FoldrayFamily { pearls=FoldrayNest.Hollows };
                    var row=new HomePearls(family);
                    int pocket=0;
                    const int gap=250620; // Sheltered example from the seed 722 survey.
                    if(marker.Ignite(ref pocket) || row.PutBack(ref pocket) || !row.BroodPaused(double.NaN))
                        throw new InvalidOperationException("Empty pocket or missing forecast credited");
                    IEnumerator Look(string label)
                    {
                        for(int i=0;i<90 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                        {
                            clock+=step;
                            game.weather.Simulate(game,step);
                            field.Refresh(false);
                            Eye(In(-.07f,.044f,.50f),In(.028f,.042f,.028f),29);
                            models.Look(eyes);
                            for(int j=0;j<6;j++)
                            {
                                var ray=Sleeper(j,(uint)j+3,marker.Lit?1:0);
                                models.Draw(in ray,true,clock);
                            }
                            models.Flush();
                            HomePearls.DrawShutter(nest,home,true,row.Count);
                            marker.Draw(In(.119f,.004f,.108f),turn*Quaternion.Euler(0,22,0),lamp);
                            yield return Frames(1);
                        }
                        Save(label);
                    }
                    yield return Sunlight();
                    yield return Look("foldray-keeper-day");
                    if(!row.Take(ref pocket) || !row.Take(ref pocket) || row.BroodPaused(gap) ||
                        row.Preview(gap)!=$"8 pearls    Feed in {gap/3600d:0.#} h    7 left. About 4 hours short. Breeding will pause." ||
                        !row.Take(ref pocket) || !row.BroodPaused(gap) || !row.PutBack(ref pocket) ||
                        row.BroodPaused(gap) || row.Count!=8 || pocket!=2)
                        throw new InvalidOperationException("Foldray third take or return failed");
                    if(!marker.Ignite(ref pocket) || marker.Ignite(ref pocket) || pocket!=1)
                        throw new InvalidOperationException("A lit marker must take exactly one pearl");
                    Until(-.25f);
                    yield return Look("foldray-keeper-night");
                    marker.Advance(899);
                    if(!marker.Lit) throw new InvalidOperationException("Pearl went out early");
                    marker.Advance(1);
                    if(marker.Lit) throw new InvalidOperationException("Pearl still burning after 15 minutes");
                    while(row.Count>1) if(!row.Take(ref pocket)) throw new InvalidOperationException("Harvest stopped early");
                    if(row.Take(ref pocket) || pocket!=8) throw new InvalidOperationException("Lost retreat ration");
                    family.Work(1,false,0);
                    if(row.Count!=0 || row.Take(ref pocket) || row.BroodPaused(33000) || !row.BroodPaused(34000))
                        throw new InvalidOperationException("Opened ration must feed but cannot be taken");
                    family.opened=1;
                    family.distance=20;
                    family.age=20;
                    if(!row.BroodPaused(20)) throw new InvalidOperationException("Ignored flight work");
                    family.paid=true;
                    family.opened=2;
                    family.upkeep=0;
                    if(row.BroodPaused(double.NaN) || family.sugar!=0)
                        throw new InvalidOperationException("Loaded return forecast");
                    family.Advance(field,null,0,20,true,keeperGap:double.NaN);
                    family.Return(keeperGap:1);
                    if(family.youngMg!=0 || family.sugar!=160 || row.BroodPaused(5500))
                        throw new InvalidOperationException("Shortage or duplicate payment");
                    family.paid=true;
                    family.Return(keeperGap:5500);
                    if(family.youngMg==0) throw new InvalidOperationException("Funded brood did not resume");
                    yield break;
                }

                if(cost)
                {
                    // Thirty at arm's length around one stone, in turns with and without them.
                    var crowd=new List<FaunaContact>();
                    var random=new System.Random(7);
                    float Any(float a,float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
                    for(uint i=0;i<30;i++)
                    {
                        var a=Ray(i+1);
                        a.Position=In(Any(-.5f,.5f),Any(.03f,.35f),Any(-.2f,.7f));
                        a.Forward=Quaternion.AngleAxis(Any(0,360),up)*facing;
                        (a.Leap,a.Air,a.Throat)=(1,new Vector4(1,1,0,2),Any(0,1));
                        crowd.Add(a);
                    }
                    Eye(In(.2f,.42f,1.5f),In(0,.1f,0),50);
                    foreach(float back in new[]{0f,6f,60f})
                    {
                        Eye(In(.2f,.42f+.1f*back,1.5f+back),In(0,.1f,0),50);
                        for(int i=0;i<60 || UnityEditor.ShaderUtil.anythingCompiling;i++) { game.weather.Simulate(game,1f/60); field.Refresh(false); foreach(var a in crowd) models.Draw(in a,true,clock); models.Flush(); yield return Frames(1); }
                        var chip=new[]{new List<double>(),new List<double>()};
                        var cpu=new[]{new List<double>(),new List<double>()};
                        var timing=new FrameTiming[1];
                        var watch=new System.Diagnostics.Stopwatch();
                        int drawn=0;
                        for(int i=0;i<640;i++)
                        {
                            int arm=i/20%2;
                            clock+=1f/60;
                            game.weather.Simulate(game,1f/60);
                            FrameTimingManager.CaptureFrameTimings();
                            watch.Restart();
                            models.Look(eyes);
                            drawn=0;
                            if(arm==0) foreach(var a in crowd) if(FoldrayMotion.Seen(a.Position,eyes)) { models.Draw(in a,true,clock); drawn++; }
                            models.Flush();
                            watch.Stop();
                            int had=drawn;
                            yield return Frames(1);
                            if(i%20<=7) continue;
                            cpu[arm].Add(watch.Elapsed.TotalMilliseconds);
                            if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) chip[arm].Add(timing[0].gpuFrameTime);
                        }
                        int seen=0;
                        foreach(var a in crowd) if(FoldrayMotion.Seen(a.Position,eyes)) seen++;
                        double Middle(List<double> list) { list.Sort(); return list.Count==0?double.NaN:list[list.Count/2]; }
                        string line=FormattableString.Invariant($"{1.5f+back:F1} m: {seen} of 30 drawn, main thread {Middle(cpu[0]):F3} against {Middle(cpu[1]):F3} ms, graphics {Middle(chip[0]):F2} against {Middle(chip[1]):F2} ms without them, {chip[0].Count} samples, alone {Environment.GetEnvironmentVariable("HELIOPAUSE_SHARED")=="0"}");
                        Debug.Log("LOOK foldray "+line);
                        File.AppendAllText(Path.Combine(Folder,"foldray-cost.txt"),line+"\n");
                    }
                    yield break;
                }

                image=new Texture2D(1280,720,TextureFormat.RGB24,false);
                // Motion JPEG: ffmpeg -f mjpeg -framerate 60 -i foldray-film.txt.
                using var film=File.Create(Path.Combine(Folder,"foldray-film.txt"));
                // And what is heard with it: 16 bit stereo at the rate in the log. FOLDRAY_ALONE=1
                // silences everything else, to measure them.
                using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"foldray-audio.txt")));
                ground=new GameObject("Foldray sounds");
                var voices=new FoldrayAudio(ground.transform);
                var own=ground.GetComponentsInChildren<AudioSource>();
                bool alone=Environment.GetEnvironmentVariable("FOLDRAY_ALONE")=="1";
                recording=AudioRenderer.Start();
                AudioListener.volume=game.Settings.volume;
                Debug.Log($"LOOK foldray audio {AudioSettings.outputSampleRate} Hz, recording {recording}, alone {alone}");
                // Unity renders sound in blocks of 1024 samples and answers none for a frame this short.
                float owed=0;
                IEnumerator Shot(string label,float seconds,int warm,Action<float> play,params float[] stills)
                {
                    for(int i=-2*warm;i<seconds*rate || UnityEditor.ShaderUtil.anythingCompiling;i++)
                    {
                        float s=Mathf.Clamp(i*step,0,seconds);
                        clock+=step;
                        game.weather.Simulate(game,step);
                        field.Refresh(false);
                        play(s);
                        models.Flush();
                        voices.Tick(game,step);
                        if(alone) foreach(var source in UnityEngine.Object.FindObjectsByType<AudioSource>()) source.mute=Array.IndexOf(own,source)<0;
                        foreach(var source in own)
                            if(source.isPlaying && source.time==0) Debug.Log(FormattableString.Invariant($"LOOK foldray {label} {i*step:F2} s {source.clip.name} volume {source.volume:F3} pitch {source.pitch:F2} cutoff {source.GetComponent<AudioLowPassFilter>().cutoffFrequency:F0} at {Vector3.Distance(source.transform.position,eyes.transform.position):F2} m"));
                        yield return Frames(1);
                        if(recording)
                        {
                            owed+=AudioSettings.outputSampleRate*step;
                            int n=(int)owed/1024*1024;
                            owed-=n;
                            using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
                            if(n>0 && AudioRenderer.Render(buffer) && i>=0 && i<seconds*rate)
                                foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                        }
                        if(i<0 || i>=seconds*rate) continue;
                        Grab(image);
                        var frame=image.EncodeToJPG(93);
                        film.Write(frame,0,frame.Length);
                        for(int k=0;k<stills.Length;k++) if(i==Mathf.RoundToInt(stills[k]*rate)) Save($"foldray-{label}-{k}");
                    }
                }
                void Show(in FaunaContact a) { models.Draw(in a,true,clock); voices.Hear(in a,clock); }
                var way=Quaternion.AngleAxis(24,up)*facing;
                var lip=home.MultiplyPoint3x4(FoldrayNest.Lip);

                if(wild)
                {
                    var patch=new Knotbloom.Patch();
                    var approach=inv*new Vector3((float)family.dx,0,(float)family.dz).normalized;
                    lip=t.At(FoldrayFamily.East,FoldrayFamily.North,FoldrayNest.Lip.y);
                    float last=0;
                    yield return Shot("wild",4,90,s=>
                    {
                        family.Advance(field,patch,BinarySystem.Time+s,s-last,true);
                        last=s;
                        float left=Mathf.Max(0,1.3f-s);
                        var at=lip+Quaternion.LookRotation(approach,up)*FoldrayFlight.Way(left,0);
                        var track=Vector3.Lerp(lip+up*.020f,at+up*.014f,.96f*Mathf.SmoothStep(0,1,left/.65f));
                        Eye(In(family.dx>0?-.24f:.24f,.095f,.30f),track,Mathf.Lerp(24,14,Mathf.SmoothStep(0,1,left/1.1f)));
                        models.Look(eyes);
                        family.Draw(lip,inv,nest,models,voices,eyes,clock);
                    },.8f,1.25f,1.7f,3.5f);
                    if(family.paid || family.sugar is <159 or >160)
                        throw new InvalidOperationException("Expected exactly one delivered load");
                    Debug.Log($"LOOK Foldray returned {family.sugar:F2} J");
                    yield break;
                }
                yield return Sunlight();
                var comes=Ray(3);
                comes.Throat=1;
                yield return Shot("home",3.7f,70,s=>
                {
                    float left=1.3f-s;
                    if(left>0) FoldrayFlight.Home(ref comes,lip,way,up,left,.16f);
                    else { (comes.Leap,comes.Speed,comes.Air)=(0,0,default); comes.Forward=-way; comes.Position=lip; }
                    comes.Throat=s<2.5f?1:0;
                    var track=Vector3.Lerp(lip+up*.022f,comes.Position+up*.012f,.96f*Mathf.SmoothStep(0,1,left/.7f));
                    Eye(In(-.24f,.085f,.27f),track,Mathf.Lerp(25,13,Mathf.SmoothStep(0,1,left/1.1f)));
                    models.Look(eyes);
                    Show(in comes);
                    var waits=Ray(5);
                    waits.Position=In(-.034f,FoldrayNest.Floor,-.020f);
                    waits.Forward=Quaternion.AngleAxis(14,up)*facing;
                    Show(in waits);
                    Show(Sleeper(1,8,0));
                    nest.Draw(home,5);
                },.5f,1.0f,1.3f,2.3f,3.5f);

                // The next pearl goes into the sixth hollow, the last push over its rim.
                var rolls=Ray(5);
                var goal=FoldrayNest.Hollow(5);
                const float far=.017f;
                const int pushes=4;
                bool fell=false;
                yield return Shot("pearl",3.2f,40,s=>
                {
                    float beat=Mathf.Min(s/FoldrayMotion.Nudge,pushes),whole=Mathf.Floor(beat),part=beat-whole;
                    float gone=Mathf.Min(1,(whole+Mathf.SmoothStep(0,1,part*1.5f))/pushes);
                    bool busy=beat<pushes;
                    var at=goal-Vector3.forward*(far*(1-gone));
                    if(gone>=1 && !fell) voices.Drop(home.MultiplyPoint3x4(goal));
                    fell=gone>=1;
                    at.y+=.0010f*Mathf.Sin(Mathf.PI*Mathf.Clamp01((gone-.72f)/.28f));
                    (rolls.Act,rolls.Phase,rolls.Speed)=(busy?FaunaAct.Roll:FaunaAct.Free,busy?2*Mathf.PI*part:0,busy?far/(pushes*FoldrayMotion.Nudge):0);
                    rolls.Position=home.MultiplyPoint3x4(new Vector3(at.x,FoldrayNest.Floor,at.z-FoldrayNest.Pearl-FoldrayMotion.Nose*.93f));
                    Eye(In(-.060f,.066f,.205f),In(.004f,.018f,.002f),21);
                    models.Look(eyes);
                    Show(in rolls);
                    Show(Sleeper(0,8,0)); Show(Sleeper(1,9,0));
                    nest.Draw(home,5,at,Quaternion.Euler(far*gone/FoldrayNest.Pearl*Mathf.Rad2Deg,0,0));
                },1.0f,2.9f);

                Until(.17f);
                yield return Sunlight();
                yield return Shot("sleep",6,60,s=>
                {
                    Eye(In(-.050f+.005f*s,.070f,.235f-.004f*s),In(0,.018f,-.022f),25);
                    models.Look(eyes);
                    for(int i=0;i<6;i++) Show(Sleeper(i,(uint)i+3,1));
                    nest.Draw(home,8);
                },1.5f);

                // Portraits.
                Until(.34f);
                foreach(var (label,throat) in new[]{("full",1f),("empty",0f)})
                {
                    for(int i=0;i<60;i++)
                    {
                        clock+=step;
                        game.weather.Simulate(game,step);
                        var a=Ray(3);
                        a.Position=In(0,.10f,.22f);
                        a.Forward=Quaternion.AngleAxis(-38,up)*facing;
                        (a.Leap,a.Air,a.Throat)=(1,new Vector4(1,.8f,0,6),throat);
                        Eye(In(0,.105f,.42f),a.Position+up*.010f,22);
                        models.Look(eyes);
                        models.Draw(in a,true,clock);
                        nest.Draw(home,8);
                        models.Flush();
                        yield return Frames(1);
                    }
                    Save("foldray-"+label);
                }
            }
            finally
            {
                if(recording) AudioRenderer.Stop();
                AudioListener.volume=volume;
                Time.captureDeltaTime=1f/30;
                if(ground) UnityEngine.Object.Destroy(ground);
                if(image) UnityEngine.Object.Destroy(image);
                models?.Dispose();
                nest?.Dispose();
                field.SowMeadow(false);
            }
        }
    }
}
