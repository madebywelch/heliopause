using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    // A wild Lowmane family with its Tuftlings, and somebody who comes up to it.
    // tuftling films it: tuftling-film.txt is motion JPEG at 25 a second, tuftling-audio.txt
    // its sound, 16 bit stereo at the rate in tuftling.txt. tuftling-sneak only writes numbers:
    // how near one gets upright and from behind, and whether a late guest sees the same.
    public static partial class LookViews
    {
        sealed class TuftScene
        {
            internal FaunaField Field=game.Fauna;
            internal readonly StringBuilder Report=new();
            internal Vector2 Sunward;
            internal Watch W;
            internal double East,North; // The visitor
            FloraField plants;

            internal IEnumerator Open()
            {
                deadline+=600;
                Helmet(false);
                game.enabled=false;
                OceanWorld.World=2;
                Set("InOrbit",false);
                BinarySystem.Reset();
                const uint key=RunChecks.RimFamily;
                LifeAtlas.Forget();
                LifeAtlas.Survey(LifeAtlas.DemeOf(key));
                var h=LifeAtlas.Home(key);
                var bed=h.summer.At(HerdHome.Bed);
                double lat=bed.East/OceanWorld.Radius,lon=bed.North/OceanWorld.Radius,start=0;
                HerdPlan plan=default;
                for(double t=0;t<SolarSystem.DayOf(2) && start==0;t+=180)
                {
                    LifeScript.Where(h,t,out plan);
                    if(plan.Act==FaunaAct.Graze && plan.ActLeft>700 && plan.ActAge>60 &&
                        SolarSystem.Surface(2,lat,lon,bed.Height,t).Direction.y is >.3f and <.7f) start=t;
                }
                if(start==0) throw new InvalidOperationException("No daylight feeding interval.");
                BinarySystem.Reset(start);
                W=new Watch{home=h,time=start,toEast=plan.East,toNorth=LifeLand.Nearest(plan.North,0)};
                var sky=SolarSystem.Surface(2,lat,lon,bed.Height,start).Direction;
                Sunward=new Vector2(sky.x,sky.z).normalized;
                (W.east,W.north)=(W.toEast+Sunward.x*14,W.toNorth+Sunward.y*14);
                (W.ground,W.aim)=(OceanWorld.IntactHeight(W.east,W.north),OceanWorld.IntactHeight(W.toEast,W.toNorth));
                yield return Attend(W,2);
                plants=game.weather.GetComponent<FloraField>();
                Field=game.Fauna;
            }

            internal void Tick(float dt,bool draw=true)
            {
                BinarySystem.Advance(dt);
                if(draw)
                {
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,dt);
                    plants.Refresh(false);
                }
                Field.Tick(dt,true);
            }

            internal IEnumerator Settle(int ticks)
            {
                for(int i=0;i<ticks;i++) { Aim(Upon(W),60); Tick(.05f,i%8==0); if(i%8==0) yield return Frames(1); }
                while(UnityEditor.ShaderUtil.anythingCompiling) yield return Frames(1);
            }

            internal Vector3 At(double e,double n,float up=0) => Place(e,n,(OceanWorld.TryFloor(e,n,out float y)?y:OceanWorld.IntactHeight(e,n))+up);
            internal void Visit(bool low)
            {
                Call(game,"SetStation",Expedition.Station.Walking);
                typeof(Footing).GetField("stance",Instance).SetValue(game.Feet,low?1f:0f);
            }
            internal void Stand() => game.transform.position=At(East,North);
            // The camera stays with the family, for only birds near it are published.
            internal void Follow() { Upon(W); (W.east,W.north)=(W.toEast+Sunward.x*14,W.toNorth+Sunward.y*14); W.ground=OceanWorld.IntactHeight(W.east,W.north); Aim(W,60); }
            internal FaunaContact High() => Field.TuftlingEyes.OrderByDescending(b=>b.Position.y).First();
            internal bool Calls => Field.TuftlingEyes.Any(b=>b.Act==FaunaAct.Call);
            internal float Away(in FaunaContact p) => new Vector2((float)(East-p.East),(float)(North-p.North)).magnitude;
            internal int Up { get { int n=0; for(int i=0;i<Field.Count;i++) if(Field[i].Vigilance>.5f) n++; return n; } }
            internal int Grazing { get { int n=0; for(int i=0;i<Field.Count;i++) if(Field[i].Gaze.Bow>.5f) n++; return n; } }
            internal void Say(FormattableString line) { string s=FormattableString.Invariant(line); Report.AppendLine(s); Debug.Log("LOOK tuftling "+s); }
        }

        [LookView("tuftling-nest")]
        static IEnumerator TuftlingBed(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            Helmet(false);
            game.enabled=false;
            OceanWorld.World=2;
            Set("InOrbit",false);
            BinarySystem.Reset();
            const uint key=RunChecks.RimFamily;
            LifeAtlas.Forget();
            LifeAtlas.Survey(LifeAtlas.DemeOf(key));
            var home=LifeAtlas.Home(key);
            var (x,z)=TuftlingNest.Site(home);
            z=LifeLand.Nearest(z,0);
            int year=(int)Math.Floor(LifeClock.Year(key,0));
            double dawn=TuftlingNest.Dawn(home,year);
            if(dawn<0) dawn=TuftlingNest.Dawn(home,++year);
            float floor=OceanWorld.IntactHeight(x,z);
            double time=dawn+.11*SolarSystem.DayOf(2);
            var sky=SolarSystem.Surface(2,x/OceanWorld.Radius,z/OceanWorld.Radius,floor,time).Direction;
            var side=new Vector2(sky.x,sky.z).normalized;
            var w=new Watch{home=home,time=time,toEast=x,toNorth=z,east=x+side.x*9,north=z+side.y*9,aim=floor};
            w.ground=OceanWorld.IntactHeight(w.east,w.north);
            yield return Attend(w,2);
            if(!OceanWorld.TryFloor(x,z,out float y) || OceanWorld.OverlapsRock(x,z,.13f))
                throw new InvalidOperationException("Tuftling bed obstructed.");
            var level=Quaternion.Inverse(game.Rotation);
            var target=Place(x,z,y+.032f);
            var eye=target+level*new Vector3(side.x*.36f-side.y*.22f,.36f,side.y*.36f+side.x*.22f);
            for(int i=0;i<60 || UnityEditor.ShaderUtil.anythingCompiling;i++)
            {
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,level*Vector3.up));
                game.eyes.fieldOfView=24;
                game.weather.Simulate(game,1f/60);
                game.Fauna.Tick(0);
                yield return Frames(1);
            }
            Save("tuftling-nest");
            game.enabled=true;
        }

        [LookView("tuftling")]
        static IEnumerator Tuftling(Vector3 spot,Vector3 light)
        {
            var s=new TuftScene();
            yield return s.Open();
            yield return s.Settle(420);
            foreach(var b in s.Field.TuftlingEyes) s.Say($"bird {b.Id} act {b.Act} height over the sea {b.Position.y+game.Local.Position.y:F2}");
            var eye=game.eyes.transform;
            var toSun=new Vector3(s.Sunward.x,0,s.Sunward.y);
            // From the side of the light, where most of the family stands behind the lookout.
            // Not one that is on its way, nor one that is about to be relieved.
            FaunaContact lookout=default;
            for(int i=0;i<3000 && lookout.Id==0;i++)
            {
                s.Follow();
                s.Tick(.05f,i%20==0);
                if(i%20==0) yield return Frames(1);
                double turn=LifeClock.Now/75+LifeHash.Unit(s.W.home.key,923);
                if(turn-Math.Floor(turn) is >.3 and <.5) lookout=s.Field.TuftlingEyes.FirstOrDefault(b=>b.Act==FaunaAct.Watch);
            }
            float best=-1;
            var side=toSun;
            for(int k=-5;k<=5;k++)
            {
                var way=Quaternion.Euler(0,k*14,0)*toSun;
                float score=.3f-.04f*Mathf.Abs(k);
                for(int i=0;i<s.Field.Count;i++)
                {
                    var to=s.Field[i].Position-lookout.Position;
                    to.y=0;
                    if(to.magnitude<1) continue;
                    float behind=-Vector3.Dot(to,way),aside=Vector3.Cross(to,way).magnitude;
                    if(behind<0 && aside<2.6f) score-=3;
                    if(behind>1.5f && aside<.55f*(behind+4)) score+=1;
                }
                if(k==-5 || score>best) (best,side)=(score,way);
            }
            uint star=lookout.Id;
            float fov=17;
            Vector3 target=lookout.Position+Vector3.up*.05f;
            void Look(float dt)
            {
                var b=s.Field.TuftlingEyes.FirstOrDefault(o=>o.Id==star);
                if(b.Id!=0) target=Vector3.Lerp(b.Position+Vector3.up*Mathf.Lerp(.02f,-.35f,(fov-17)/19),target,Mathf.Exp(-4*dt));
                var from=target+side*4.2f+Vector3.up*.55f;
                eye.SetPositionAndRotation(from,Quaternion.LookRotation(target-from));
                game.eyes.fieldOfView=fov;
            }
            for(int i=0;i<40;i++) { Look(1); s.Tick(.02f); yield return Frames(1); }
            Save("tuftling-back");
            // As a visitor sees it, with his own field of view, at the levels of detail of these distances.
            foreach(int metres in new[]{1,4})
            {
                for(int i=0;i<20;i++)
                {
                    s.Tick(.02f);
                    var from=target+side*metres+Vector3.up*(.13f*metres);
                    eye.SetPositionAndRotation(from,Quaternion.LookRotation(target-from));
                    game.eyes.fieldOfView=60;
                    yield return Frames(1);
                }
                Save($"tuftling-{metres}m");
            }
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"tuftling-film.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"tuftling-audio.txt")));
            const float step=1f/25;
            float volume=AudioListener.volume,owed=0,called=-1;
            Time.captureDeltaTime=step;
            bool recording=AudioRenderer.Start();
            AudioListener.volume=game.Settings.volume;
            s.Say($"sound {AudioSettings.outputSampleRate} Hz, recording {recording}");
            try
            {
                // He comes from the left, in the open, at a brisk walk.
                var left=Vector3.Cross(side,Vector3.up).normalized;
                var bearing=game.Rotation*left;
                float far=67;
                s.Visit(false);
                bool saved=false;
                for(int i=0;i<900 && (called<0 || i*step<called+7);i++)
                {
                    if(called<0 || i*step<called+1) far-=2.1f*step;
                    (s.East,s.North)=(lookout.East+bearing.x*far,lookout.North+bearing.z*far);
                    s.Stand();
                    if(called>=0) fov=Mathf.Lerp(17,36,Mathf.SmoothStep(0,1,(i*step-called-.5f)/1.6f));
                    Look(step);
                    int up=s.Up,down=s.Grazing;
                    s.Tick(step);
                    yield return Frames(1);
                    owed+=AudioSettings.outputSampleRate*step;
                    int n=(int)owed/1024*1024;
                    owed-=n;
                    using(var buffer=new NativeArray<float>(2*n,Allocator.Temp))
                        if(recording && n>0 && AudioRenderer.Render(buffer))
                            foreach(float v in buffer) sound.Write((short)Mathf.Clamp(v*32767,-32768,32767));
                    Grab(image);
                    var frame=image.EncodeToJPG(92);
                    film.Write(frame,0,frame.Length);
                    if(i%25==0 || called<0 && s.Calls) s.Say($"{i*step:F2} s visitor {far:F1} m, heads up {up}, grazing {down} of {s.Field.Count}");
                    if(called<0 && s.Calls) { called=i*step; star=s.Field.TuftlingEyes.First(b=>b.Act==FaunaAct.Call).Id; s.Say($"CALL at {called:F2} s, {far:F1} m"); }
                    if(!saved && called>=0 && i*step>called+.16f) { saved=true; Save("tuftling-calls"); }
                    if(called>=0 && Mathf.Abs(i*step-called-4)<.5f*step) Save("tuftling-herd");
                }
            }
            finally
            {
                if(recording) AudioRenderer.Stop();
                AudioListener.volume=volume;
                Time.captureDeltaTime=1f/30;
                UnityEngine.Object.Destroy(image);
                File.WriteAllText(Path.Combine(Folder,"tuftling.txt"),s.Report.ToString());
                game.enabled=true;
            }
        }

        [LookView("tuftling-sneak")]
        static IEnumerator TuftlingSneak(Vector3 spot,Vector3 light)
        {
            var s=new TuftScene();
            yield return s.Open();
            yield return s.Settle(300);
            // A guest who comes late works the birds out for himself from the same herd.
            for(int i=0;i<900;i++)
            {
                if(i==300) s.Field.LateTuftlings();
                s.Tick(.05f,i%20==0);
                if(i%20==0) yield return Frames(1);
                float gap=i<300?0:s.Field.LateGap(.05f); if(i<300 || i%60!=0) continue;
                s.Say($"late guest after {(i-300)*.05f:F0} s: birds apart by {gap:F2} m");
            }
            // Four walks each: upright and straight in, then low, and only while no bird has him in its eyes.
            foreach(bool low in new[]{false,true})
            for(int k=0;k<4;k++)
            {
                (s.East,s.North)=(s.W.toEast+900,s.W.toNorth);
                s.Visit(low);
                s.Stand();
                for(int i=0;i<1300;i++) { s.Follow(); s.Tick(.05f,i%40==0); if(i%40==0) yield return Frames(1); }
                var b=s.High();
                float angle=k*Mathf.PI/2,far=low?30:75,waited=0;
                (s.East,s.North)=(b.East+Mathf.Sin(angle)*far,b.North+Mathf.Cos(angle)*far);
                float end=-1;
                bool herd=false;
                for(int i=0;i<1800;i++)
                {
                    b=s.Field.TuftlingEyes.First(o=>o.Id==b.Id);
                    bool watched=low && s.Field.TuftlingEyes.Any(o=>{
                        var to=new Vector2((float)(s.East-o.East),(float)(s.North-o.North));
                        return o.Rest<.5f && to.magnitude<22 && FaunaSight.See(in o,to,1)>0;
                    });
                    var toBird=new Vector2((float)(b.East-s.East),(float)(b.North-s.North));
                    if(watched) waited+=.05f;
                    else { var pace=toBird.normalized*((low?1:1.8f)*.05f); (s.East,s.North)=(s.East+pace.x,s.North+pace.y); }
                    far=s.Field.TuftlingEyes.Min(o=>s.Away(in o));
                    s.Stand(); s.Follow();
                    s.Tick(.05f,i%40==0);
                    if(i%40==0) yield return Frames(1);
                    for(int j=0;j<s.Field.Count;j++) herd|=s.Field[j].Running;
                    if(s.Calls || far<1.5f || herd) { end=far; break; }
                }
                s.Say($"{(low?"low from where it does not look":"upright, straight in")} {k}: {(s.Calls?"called at":herd?"herd ran at":end<0?"still waiting at":"reached")} {far:F1} m, stood still {waited:F0} s, crouched {game.Feet.Crouched}");
            }
            File.WriteAllText(Path.Combine(Folder,"tuftling-sneak.txt"),s.Report.ToString());
            game.enabled=true;
        }
    }
}
