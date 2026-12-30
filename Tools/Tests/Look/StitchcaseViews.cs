using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace Heliopause
{
    // A Stitchcase on the bed of the creek in BacksilverViews. First as a wader sees it,
    // who comes near and frightens it, then close by under water: it creeps, sews and hides.
    // Two films of 30 frames a second: ffmpeg -f mjpeg -framerate 30 -i stitchcase-near-film.txt
    public static partial class LookViews
    {
        [LookView("stitchcase-bed")]
        static IEnumerator StitchcaseOutlet(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            Helmet(false);
            game.enabled=false;
            OceanWorld.World=0;
            const double x=FloraField.ReedEast,z=FloraField.ReedNorth;
            const int slot=2,stem=5;
            const float dt=1f/30,walk=6*StitchcaseMotion.Period,cycle=walk+StitchcaseMotion.Sewing+12;
            uint id=FaunaField.CaseId(slot,stem);
            double noon=Hour(new Strand{East=x,North=z,Out=Vector2.right},.6f,.85f,0);
            double start=Math.Floor((noon+id%97)/cycle)*cycle-id%97+3*StitchcaseMotion.Period;
            BinarySystem.Reset(start);
            game.Local.ManualEntry((x+16)/OceanWorld.Radius,(z-8)/OceanWorld.Radius,4,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<200 || UnityEditor.ShaderUtil.anythingCompiling;i++)
            {
                game.weather.Simulate(game,dt);
                yield return Frames(1);
            }
            var plants=game.weather.GetComponent<FloraField>();
            var roots=plants.ReedRoots(out var cases,out _);
            if(roots==null || cases.larvae!=600) throw new InvalidOperationException("No live Stitchcase cohort");
            var c=roots[slot];
            double e=x+c.At.x,n=z+c.At.z;
            var upright=Quaternion.Inverse(game.Rotation);
            var centre=Place(e,n,c.At.y);
            if(!FaunaField.OnReed(c,stem,centre,upright,id,out var life)) throw new InvalidOperationException("Missing stem");
            var bed=new StitchcaseBed(roots.Count,x,z);
            double lo=ReliefOutlet.Year,hi=lo*1.1;
            for(int i=0;i<50;i++)
            {
                double mid=(lo+hi)/2;
                if(bed.Phase(mid)<.75) lo=mid; else hi=mid;
            }
            var offset=FaunaField.Crawl(slot,stem,c.Scale,c.Turn,start+4,out _);
            if(!OceanWorld.TryFloor(e+offset.x,n+offset.y,out float floor)) throw new InvalidOperationException("No creek bed");
            var mouth=Place(e+offset.x,n+offset.y,floor);
            var side=upright*new Vector3(offset.x,0,offset.y).normalized;
            var up=upright*Vector3.up;
            HideShip(true);
            Call(game,"SetStation",Expedition.Station.Walking);
            game.eyes.nearClipPlane=.015f;
            void WatchReed(Vector3 eye,Vector3 mark,float fov)
            {
                game.eyes.fieldOfView=fov;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark-eye,up));
                Force(Sea,"Eye",Submerged(eye));
            }
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"outlet-film.txt"));
            using var audio=new BinaryWriter(File.Create(Path.Combine(Folder,"outlet-pcm.txt")));
            using var notes=new StreamWriter(Path.Combine(Folder,"outlet.txt"));
            notes.WriteLine($"stereo s16le {AudioSettings.outputSampleRate} Hz, 30 fps, root {c.At:F3}, phase {plants.ReedPhase}, id {id}");
            float prior=Time.captureDeltaTime,volume=AudioListener.volume;
            Time.captureDeltaTime=dt;
            bool recording=AudioRenderer.Start();
            AudioListener.volume=game.Settings.volume;
            try
            {
                for(int i=-90;i<690;i++)
                {
                    float t=i*dt;
                    if(i<450)
                    {
                        BinarySystem.Reset(start+t);
                        game.transform.position=mouth+side*Mathf.Lerp(1.35f,.095f,Mathf.Clamp01((t-12.4f)/1.5f));
                        if(i< -55) WatchReed(centre+side*1.6f+up*1.55f,centre+up*.52f,50);
                        else
                        {
                            var aim=mouth+up*.01f-Vector3.Cross(up,side)*.015f;
                            WatchReed(aim+side*.225f+up*.052f,aim,22);
                        }
                    }
                    else
                    {
                        float age=i<570?9+(t-15)*9:life.Sits+4+(t-19)*14;
                        BinarySystem.Reset(hi+age-StitchcaseBed.Age(0,FaunaField.CaseRank(slot,stem,600),600));
                        double elapsed=StitchcaseBed.SinceDusk(bed.Phase(BinarySystem.Time));
                        life.Pose(StitchcaseBed.Age(elapsed,FaunaField.CaseRank(slot,stem,600),600),out var shell,out var adult);
                        var aim=i<570?Vector3.Lerp(shell.Position,adult.Position,.55f):adult.Position;
                        var view=Quaternion.AngleAxis(40,up)*shell.Normal;
                        WatchReed(aim+view*.24f+up*.04f,aim,30);
                    }
                    game.weather.Simulate(game,dt);
                    game.Fauna.Tick(dt);
                    yield return Frames(1);
                    if(recording)
                    {
                        int count=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var buffer=new Unity.Collections.NativeArray<float>(count*2,Unity.Collections.Allocator.Temp);
                        if(count>0 && AudioRenderer.Render(buffer) && i>=0)
                            foreach(float sample in buffer) audio.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    }
                    if(i==-56) Save("pipereed-outlet");
                    if(i<0) continue;
                    Grab(image);
                    var frame=image.EncodeToJPG(92);
                    film.Write(frame,0,frame.Length);
                }
            }
            finally
            {
                if(recording) AudioRenderer.Stop();
                Time.captureDeltaTime=prior;
                AudioListener.volume=volume;
                UnityEngine.Object.Destroy(image);
                HideShip(false);
                game.enabled=true;
            }
        }

        [LookView("stitchcase-wader")]
        static IEnumerator StitchcaseWader(Vector3 spot,Vector3 light) => StitchcaseCreek("wader");

        [LookView("stitchcase-near")]
        static IEnumerator StitchcaseNear(Vector3 spot,Vector3 light) => StitchcaseCreek("near");

        [LookView("stitchcase-cost")]
        static IEnumerator StitchcaseCost(Vector3 spot,Vector3 light) => StitchcaseCreek("cost");

        static IEnumerator StitchcaseCreek(string part)
        {
            deadline+=900;
            Helmet(false);
            game.enabled=false;
            OceanWorld.World=0;
            double globe=OceanWorld.Radius;
            const double creekEast=-25620.423,creekNorth=-13885.022;
            var away=new Vector2(-.45f,.89f).normalized;
            var along=new Vector2(away.y,-away.x);
            BinarySystem.Reset(Hour(new Strand{East=creekEast,North=creekNorth,Out=away},.55f,.8f,-.2f));
            double sx=creekEast-42*along.x-24*away.x,sz=creekNorth-42*along.y-24*away.y;
            game.Local.ManualEntry(sx/globe,sz/globe,Mathf.Max(0,OceanWorld.Height(sx,sz))+3,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<200 || UnityEditor.ShaderUtil.anythingCompiling;i++) { game.weather.Simulate(game,1f/30); yield return Frames(1); }
            game.transform.position=Place(sx,sz,OceanWorld.Height(sx,sz)+1);
            var plants=game.weather.GetComponent<FloraField>();

            // Open level bed under a hand or two of water.
            double x=0,z=0;
            float best=float.PositiveInfinity;
            var random=new System.Random(7);
            for(int i=0;i<6000;i++)
            {
                double e=creekEast+(random.NextDouble()-.5)*24,n=creekNorth+(random.NextDouble()-.5)*24;
                if(!OceanWorld.TryFloor(e,n,out float y) || OceanWorld.OverlapsRock(e,n,1.6f)) continue;
                float depth=-y-OpenOcean.Draft,tilt=0;
                if(depth<.28f || depth>.6f) continue;
                for(int k=0;k<8;k++)
                    if(OceanWorld.TryFloor(e+.3*Math.Cos(k*Math.PI/4),n+.3*Math.Sin(k*Math.PI/4),out float rim)) tilt=Mathf.Max(tilt,Mathf.Abs(rim-y));
                float clear=float.PositiveInfinity;
                foreach(var plant in plants.silver) clear=Mathf.Min(clear,(float)Math.Sqrt((plant.x-e)*(plant.x-e)+(plant.z-n)*(plant.z-n)));
                float score=tilt+.15f*Mathf.Abs(clear-.9f)+(clear<.5f?1:0);
                if(score<best) (x,z,best)=(e,n,score);
            }
            if(best>1) throw new InvalidOperationException("No open bed");
            var sun=SolarSystem.Observe(game).Direction;
            var side=Vector3.ProjectOnPlane(sun,Vector3.up).normalized;
            var front=Quaternion.Euler(0,62,0)*side;
            Vector3 On(float ahead,float right=0)
            {
                var way=game.Rotation*(front*ahead+Vector3.Cross(Vector3.up,front)*right);
                double e=x+way.x,n=z+way.z;
                return Place(e,n,OceanWorld.TryFloor(e,n,out float y)?y:OceanWorld.IntactHeight(e,n));
            }
            Vector3 Lie(float ahead,float right=0) =>
                Vector3.Cross(On(ahead+.03f,right)-On(ahead-.05f,right),On(ahead,right+.03f)-On(ahead,right-.03f)).normalized;
            void See(Vector3 eye,Vector3 mark,float fov)
            {
                game.eyes.fieldOfView=fov;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark-eye,Vector3.up));
                Force(Sea,"Eye",Submerged(eye));
            }
            float size=FaunaModels.Build(FaunaKinds.Stitchcase).Size;
            var a=new FaunaContact {Species=FaunaKinds.Stitchcase,Id=5,Scale=size,FullScale=size,Forward=front,
                Travel=Vector2.up,Up=Vector3.up,Maturity=1,Vitality=1};
            Log($"stitchcase at {x:F2},{z:F2} water {Submerged(On(0)):F3} m, score {best:F3}, sun {sun}, near plane {game.eyes.nearClipPlane}");
            var models=new FaunaModels();
            if(part=="cost")
            {
                yield return StitchcaseBill(models,a,On,Lie,See);
                models.Dispose();
                game.enabled=true;
                yield break;
            }

            const float step=1f/30,beat=StitchcaseMotion.Period,pace=StitchcaseMotion.Pace;
            game.eyes.nearClipPlane=.02f;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            IEnumerator Film(string label,float until,Action<float> act)
            {
                using var film=File.Create(Path.Combine(Folder,label+".txt"));
                for(int i=-60;i*step<until;i++)
                {
                    float t=Mathf.Max(0,i*step);
                    (a.Speed,a.Act,a.ActAge,a.Alarm,a.Graze)=(0,FaunaAct.Free,0,0,0);
                    act(t);
                    game.weather.Simulate(game,step);
                    models.Look(game.eyes);
                    models.Draw(in a,true,20+i*step);
                    models.Flush();
                    yield return Frames(1);
                    if(i<0) continue;
                    Grab(image);
                    var frame=image.EncodeToJPG(93);
                    film.Write(frame,0,frame.Length);
                }
            }
            void Creep(float t,float from) { a.Speed=pace; a.Phase=2*Mathf.PI*t/beat; Stand(from+pace*t); }
            void Stand(float ahead) { a.Position=On(ahead); a.Normal=Lie(ahead); }

            // The wader stands, then takes two steps towards it.
            const float walks=5,stride=.55f;
            float fled=-1;
            if(part=="wader") yield return Film("stitchcase-wader-film",10.5f,t=>{
                float gone=Mathf.Clamp((t-walks)*stride,0,1.25f),far=1.55f-gone;
                float going=gone>0 && gone<1.25f?stride:0;
                if(fled<0 && StitchcaseMotion.Hides(far,going)) fled=t;
                Creep(fled<0?t:Mathf.Ceil(fled/beat)*beat,-.04f);
                if(fled>=0) { a.Speed=0; a.Act=FaunaAct.Freeze; Stand(-.04f+pace*fled); }
                var eye=On(0)+side*far+Vector3.up*1.62f;
                See(eye,On(0)+side*.05f+Vector3.up*.02f,19);
            });

            const float sew=3*beat,done=sew+StitchcaseMotion.Sewing,eats=done+.4f,hide=eats+2,peek=hide+1.4f,leaves=peek+3.6f;
            float reach=pace*sew;
            if(part=="near") yield return Film("stitchcase-near-film",leaves+3*beat,t=>{
                if(t<sew) Creep(t,-reach);
                else if(t>=leaves) Creep(t-leaves,0);
                else Stand(0);
                if(t>=sew && t<done) { a.Act=FaunaAct.Sew; a.ActAge=t-sew; }
                if(t>=eats && t<hide) a.Graze=1;
                if(t>=hide && t<peek) a.Act=FaunaAct.Freeze;
                float near=Mathf.SmoothStep(0,1,(t-sew)/1.5f)*Mathf.SmoothStep(1,0,(t-done)/1.5f);
                var mark=On(0)+Vector3.up*.007f-front*Mathf.Lerp(.014f,.0f,near);
                See(mark+Quaternion.Euler(0,Mathf.Lerp(14,30,near),0)*side*Mathf.Lerp(.27f,.17f,near)+Vector3.up*.045f,mark,24);
            });

            foreach(var (label,hour) in new[]{("creep",.6f),("cut",2.6f),("sew",6.4f),("hide",0f),("empty",0f)})
            {
                if(part!="near") break;
                (a.Speed,a.Act,a.ActAge,a.Graze,a.Empty,a.Phase)=(0,FaunaAct.Free,0,0,label=="empty",0);
                if(label=="creep") { a.Speed=pace; a.Phase=2*Mathf.PI*hour; }
                if(label is "cut" or "sew") { a.Act=FaunaAct.Sew; a.ActAge=hour; }
                if(label=="hide") a.Act=FaunaAct.Freeze;
                Stand(0);
                var mark=On(0)+Vector3.up*.008f-front*(label is "cut" or "sew"?0:.014f);
                for(int i=0;i<50;i++)
                {
                    See(mark+Quaternion.Euler(0,30,0)*side*(label is "cut" or "sew"?.15f:.22f)+Vector3.up*.05f,mark,24);
                    game.weather.Simulate(game,step);
                    models.Look(game.eyes);
                    models.Draw(in a,true,60+i*step);
                    models.Flush();
                    yield return Frames(1);
                }
                Save("stitchcase-"+label);
            }
            UnityEngine.Object.Destroy(image);
            models.Dispose();
            game.enabled=true;
        }

        // An adult leaves its case at dusk and climbs a stem of Pipereed (StitchcaseEmergence).
        // Stills of ten moments, then the way out under water, then wings and flight in the air.
        [LookView("stitchcase-emerge")]
        static IEnumerator StitchcaseMoments(Vector3 spot,Vector3 light) => StitchcaseDusk(0);

        [LookView("stitchcase-leaves")]
        static IEnumerator StitchcaseLeaves(Vector3 spot,Vector3 light) => StitchcaseDusk(1);

        [LookView("stitchcase-wings")]
        static IEnumerator StitchcaseWings(Vector3 spot,Vector3 light) => StitchcaseDusk(2);

        static IEnumerator StitchcaseDusk(int part)
        {
            deadline+=900;
            Helmet(false);
            game.enabled=false;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=0;
            double globe=OceanWorld.Radius;
            const double x=-25620.423,z=-13885.022;
            var along=new Vector2(-.45f,.89f).normalized;
            var away=new Vector2(-along.y,along.x);
            BinarySystem.Reset(Hour(new Strand{East=x,North=z,Out=away},.10f,.24f,.25f));
            double sx=x-70*along.x-60*away.x,sz=z-70*along.y-60*away.y;
            game.Local.ManualEntry(sx/globe,sz/globe,Mathf.Max(0,OceanWorld.Height(sx,sz))+3,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            var bed=new PipereedBed(x,z);
            IEnumerator Run(int frames)
            {
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++) { Reeds(); yield return Frames(1); }
            }
            void Reeds()
            {
                game.weather.Simulate(game,1f/30);
                bed.Draw(game.Rotation*game.eyes.transform.position,game.Rotation*game.eyes.transform.forward,Quaternion.Inverse(game.Rotation),
                    game.Latitude*globe,game.SurfaceAngle*globe,game.Local.Position.y,0);
            }
            yield return Run(200);
            HideShip(true);

            float Bed(double e,double n) => OceanWorld.TryFloor(e,n,out float y) ? y : OceanWorld.Height(e,n);
            float Water(double e,double n) => OceanWorld.Waterline(e,n)-OpenOcean.Draft;
            var random=new System.Random(41);
            float Unit() => (float)random.NextDouble();
            // A loose stand, and in it the clump nearest to a hand's depth of water.
            int chosen=-1;
            float best=float.PositiveInfinity;
            for(float s=-7;s<7;s+=.9f)
            for(float o=-22;o<22;o+=.9f)
            {
                float a=s+.5f*(Unit()-.5f),b=o+.5f*(Unit()-.5f),yaw=360*Unit(),size=.9f+.25f*Unit(),keep=Unit();
                int form=random.Next(Pipereed.Forms);
                double e=x+a*along.x+b*away.x,n=z+a*along.y+b*away.y;
                float floor=Bed(e,n),depth=Water(e,n)-floor;
                if(depth is <.05f or >.6f || keep>.6f || OceanWorld.OverlapsRock(e,n,.25f)) continue;
                float score=Mathf.Abs(depth-.24f)+.02f*Mathf.Abs(s);
                if(score<best) (best,chosen)=(score,bed.clumps.Count);
                bed.clumps.Add(new PipereedBed.Clump(new Vector3((float)(e-x),floor,(float)(n-z)),yaw,size,form));
            }
            if(chosen<0) throw new InvalidOperationException("No shallow water for the reed");
            var c=bed.clumps[chosen];
            var upright=Quaternion.Inverse(game.Rotation);
            double ce=x+c.At.x,cn=z+c.At.z;
            const uint id=5;
            var turn=upright*Quaternion.Euler(0,c.Turn,0);
            var stem=new StitchcaseStem(c.Form,StitchcaseStem.Pick(id),Place(ce,cn,c.At.y),turn,c.Scale,0);
            var foot=game.Rotation*(stem.Foot-Place(ce,cn,c.At.y));
            double fe=ce+foot.x,fn=cn+foot.z;
            float ground=Bed(fe,fn),deep=Water(fe,fn)-ground;
            stem=new StitchcaseStem(c.Form,StitchcaseStem.Pick(id),Place(ce,cn,c.At.y),turn,c.Scale,ground-c.At.y);
            var dusk=new StitchcaseEmergence(stem,deep,0,id);
            Log($"stitchcase-dusk {bed.clumps.Count} clumps, water {deep:F3} m, perch {dusk.Perch:F3} m, out {dusk.Out:F1}, sits {dusk.Sits:F1}, filled {dusk.Filled:F1}, off {dusk.Off:F1}, gone {dusk.Gone:F1} s");
            // Neighbours that would stand before the lens.
            stem.At(dusk.Perch,0,out var perch,out _,out var face);
            bed.clumps.RemoveAll(k=>{
                var d=Place(x+k.At.x,z+k.At.z,k.At.y)-stem.Foot;
                float ahead=Vector3.Dot(d,face);
                return ahead>.1f && ahead<1.6f && (d-face*ahead).magnitude<.9f;
            });
            var models=new FaunaModels();
            var a5=default(FaunaContact);
            // Metres before the stem, along it from the point looked at, and to the side.
            void Show(float t,float along_,float back,float aside,float high,float fov)
            {
                stem.At(along_,0,out var mark,out var way,out var out_);
                var eye=mark+out_*back+Vector3.Cross(way,out_)*aside+Plumb*high;
                // Once it flies the lens stays and turns after it.
                if(t>dusk.Off && dusk.Pose(t,out _,out var flying)) mark=Vector3.Lerp(mark,flying.Position,Mathf.SmoothStep(0,1,(t-dusk.Off)*2.5f));
                game.eyes.nearClipPlane=.02f;
                game.eyes.fieldOfView=fov;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark+out_*.006f-eye,Plumb));
                Force(Sea,"Eye",Submerged(eye));
                Reeds();
                models.Look(game.eyes);
                if(dusk.Pose(t,out var shell,out a5)) models.Draw(in a5,true,20+t);
                models.Draw(in shell,true,20+t);
                models.Flush();
            }
            float Where(float t) => dusk.Pose(t,out _,out var b)?t<dusk.Off?Vector3.Dot(b.Position-stem.Foot,Plumb):dusk.Perch:.075f;
            if(part==0)
            {
                foreach(var (label,t,back,aside,high,fov) in new[]{
                    ("closed",2f,.19f,.05f,.05f,25f),("torn",19.5f,.19f,.05f,.06f,25f),("halfway",28f,.19f,.08f,.05f,25f),("climbs",dusk.Out+5.2f,.17f,.12f,.03f,25f),
                    ("fills",dusk.Sits+StitchcaseEmergence.Settles+26,.15f,.12f,.02f,24f),
                    ("dry",dusk.Filled+20,.15f,.12f,.02f,24f),("side",dusk.Filled+24,.06f,.18f,.01f,24f),("warm",dusk.Off-.6f,.17f,.10f,.03f,26f),("off",dusk.Off+.45f,.36f,.13f,.05f,34f),
                    ("empty",dusk.Gone,.19f,.05f,.06f,25f)})
                {
                    for(int i=0;i<12;i++) { Show(t,Where(t),back,aside,high,fov); yield return Frames(1); }
                    Save("stitchcase-emerge-"+label);
                }
            }
            else
            {
                var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
                string label=part==1?"stitchcase-leaves-film":"stitchcase-wings-film";
                using var film=File.Create(Path.Combine(Folder,label+".txt"));
                // From, to, how much faster than life, and the camera.
                var cuts=part==1
                    ? new[]{(6f,21f,2.5f,.19f,.05f,.06f,25f),(21f,dusk.Out+3,2f,.19f,.08f,.05f,27f),(dusk.Out+3,dusk.Sits+1.5f,4f,.19f,.13f,.03f,27f)}
                    : new[]{(dusk.Sits+1,dusk.Filled+4,8f,.15f,.12f,.02f,24f),(dusk.Filled+20,dusk.Filled+24,1f,.06f,.18f,.02f,24f),
                        (dusk.Off-2.6f,dusk.Off+2.2f,1f,.36f,.13f,.05f,34f),(dusk.Gone,dusk.Gone+3,1f,.19f,.05f,.06f,25f)};
                foreach(var (from,to,rate,back,aside,high,fov) in cuts)
                {
                    float held=Where(from);
                    for(int i=-24;from+i*rate/30<to;i++)
                    {
                        float t=from+Mathf.Max(0,i)*rate/30;
                        held=Mathf.Lerp(held,Where(t),i<0?1:.08f*rate);
                        Show(t,held,back,aside,high,fov);
                        yield return Frames(1);
                        if(i<0) continue;
                        Grab(image);
                        var frame=image.EncodeToJPG(93);
                        film.Write(frame,0,frame.Length);
                    }
                }
                UnityEngine.Object.Destroy(image);
            }
            models.Dispose();
            bed.Dispose();
            Time.captureDeltaTime=0;
            game.enabled=true;
        }

        // Thirty around a wader's boots, then the same thirty from ten metres.
        static IEnumerator StitchcaseBill(FaunaModels models,FaunaContact a,Func<float,float,Vector3> On,Func<float,float,Vector3> Lie,Action<Vector3,Vector3,float> See)
        {
            var bill=new StringBuilder();
            var clock=new System.Diagnostics.Stopwatch();
            foreach(var (label,back,high) in new[]{("boots",.9f,1.62f),("ten metres",10f,2.5f)})
            foreach(int herd in new[]{0,30,0,30})
            {
                clock.Reset();
                double gpu=0;
                int timed=0;
                var times=new FrameTiming[1];
                for(int i=0;i<240;i++)
                {
                    See(On(-back,0)+Vector3.up*high,On(0,0),60);
                    game.weather.Simulate(game,1f/60);
                    if(i>=120) clock.Start();
                    models.Look(game.eyes);
                    for(int k=0;k<herd;k++)
                    {
                        float ahead=.22f*(k/6-2),right=.22f*(k%6-2.5f);
                        a.Id=(uint)k+1;
                        a.Position=On(ahead,right);
                        a.Normal=Lie(ahead,right);
                        a.Speed=k%3==0?StitchcaseMotion.Pace:0;
                        a.Phase=i*.1f+k;
                        a.Act=k%3==1?FaunaAct.Sew:FaunaAct.Free;
                        a.ActAge=Mathf.Repeat(i/60f+k,StitchcaseMotion.Sewing);
                        models.Draw(in a,true,20+i/60f);
                    }
                    models.Flush();
                    clock.Stop();
                    yield return Frames(1);
                    FrameTimingManager.CaptureFrameTimings();
                    if(i>=120 && FrameTimingManager.GetLatestTimings(1,times)==1) { gpu+=times[0].gpuFrameTime; timed++; }
                }
                bill.AppendLine($"{label} {herd} animals: CPU {clock.Elapsed.TotalMilliseconds/120:F3} ms a frame, GPU frame {gpu/Math.Max(1,timed):F2} ms");
            }
            var build=FaunaModels.Build(FaunaKinds.Stitchcase);
            bill.AppendLine($"level at 1.86 m {FaunaRig.LevelAt(1.86f/(build.Size*build.Bulk))}, at 10.3 m {FaunaRig.LevelAt(10.3f/(build.Size*build.Bulk))}");
            Debug.Log("LOOK "+bill);
            File.WriteAllText(Path.Combine(Folder,"stitchcase-cost.txt"),bill.ToString());
        }
    }
}
