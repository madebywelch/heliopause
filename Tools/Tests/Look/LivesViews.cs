using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    // What animals do, as strips of ten frames. A real field lives on real
    // ground beside a real water. The check's stand-in script says where the
    // herd goes, and everything seen is its own doing.
    public static partial class LookViews
    {
        // Frames on one sheet, left to right and down.
        sealed class Sheet
        {
            readonly Texture2D page;
            readonly int across,wide,high;
            int count;
            public Sheet(int frames,int across,int wide=640,int high=360)
            {
                (this.across,this.wide,this.high)=(across,wide,high);
                page=new Texture2D(across*wide,(frames+across-1)/across*high,TextureFormat.RGB24,false);
            }

            public void Add()
            {
                var type=Type.GetType("UnityEditor.PlayModeView,UnityEditor");
                var rt=(RenderTexture)type.GetField("m_TargetTexture",Instance).GetValue(view);
                var prior=RenderTexture.active;
                var small=RenderTexture.GetTemporary(wide,high,0,RenderTextureFormat.ARGB32);
                rt.filterMode=FilterMode.Bilinear;
                if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(rt,small,new Vector2(1,-1),Vector2.up);
                else Graphics.Blit(rt,small);
                RenderTexture.active=small;
                int row=count/across;
                page.ReadPixels(new Rect(0,0,wide,high),count%across*wide,page.height-(row+1)*high);
                RenderTexture.active=prior;
                RenderTexture.ReleaseTemporary(small);
                count++;
            }

            public void Write(string label)
            {
                page.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(Folder,label+".png"),page.EncodeToPNG());
                UnityEngine.Object.Destroy(page);
                Debug.Log($"LOOK {label} saved with {count} frames");
            }
        }

        // One water, one season, one or two herds and the player's seat.
        sealed class Scene : IDisposable
        {
            public FaunaField Field;
            public double East,North;
            public Vector2 Inland;
            public int Kind;
            public double Start;
            public double E(float inward,float aside) => East+Inland.x*inward+Inland.y*aside;
            public double N(float inward,float aside) => North+Inland.y*inward-Inland.x*aside;

            // A point of the ground in the frame that the camera uses.
            public Vector3 At(double e,double n,float up=0)
            {
                if(!OceanWorld.TryFloor(e,n,out float y)) y=OceanWorld.ChartHeight(e,n);
                return Quaternion.Inverse(game.Rotation)*new Vector3((float)(e-game.Latitude*OceanWorld.Radius),Mathf.Max(y,-OpenOcean.Draft)+up-game.Local.Position.y,
                    (float)(n-game.SurfaceAngle*OceanWorld.Radius));
            }

            public void Sit(double e,double n) => game.transform.position=At(e,n);

            public int Who(Func<FaunaContact,bool> suits)
            {
                for(int i=0;i<Field.Count;i++) if(suits(Field[i])) return i;
                return -1;
            }

            // Let time pass unseen until something is so.
            public IEnumerator Until(Func<bool> so,float limit,uint[] herds)
            {
                for(int i=0;i<limit/.05f && !so();i++)
                {
                    RunChecks.Advance(Field,herds);
                    if(i%400==399) { game.weather.Simulate(game,1f/30); yield return Frames(1); }
                }
                Debug.Log(FormattableString.Invariant($"LOOK waited until {BinarySystem.Time-Start:F0} s, {so()}, {Field.Count} animals, {Field.Pools()}"));
            }

            // One drawn frame of the living herd.
            public IEnumerator Frame(float dt,uint[] herds)
            {
                BinarySystem.Advance(dt);
                Field.Only(herds);
                game.weather.Simulate(game,dt);
                Field.Tick(dt);
                yield return Frames(1);
            }

            public readonly List<Renderer> Hidden=new();
            public void Dispose()
            {
                Field.Dispose();
                FaunaField.Director=null;
                foreach(var part in Hidden) if(part) part.enabled=true;
            }
        }

        static readonly uint[] lives={904,905,77};

        static IEnumerator Settle(Scene s,int world,int seed,float hour=0)
        {
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            if(OceanWorld.World!=world)
            {
                OceanWorld.World=world;
                game.Local.Park(LandingSite.Find(1));
                game.StopTurn(LandingSite.Current.Pose);
            }
            if(hour!=0) BinarySystem.Reset(BinarySystem.Time+hour);
            var random=new System.Random(400+world);
            for(int i=0;i<=seed;i++)
                if(!RunChecks.Shore(random,out s.East,out s.North,out s.Inland)) throw new InvalidOperationException("no shore");
            s.Kind=world;
            game.Local.ManualEntry(s.E(-20,170)/OceanWorld.Radius,s.N(-20,170)/OceanWorld.Radius,30,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<120;i++)
            {
                s.Sit(s.E(9,13),s.N(9,13));
                game.eyes.transform.SetPositionAndRotation(s.At(s.E(9,13),s.N(9,13),1.6f),Quaternion.LookRotation(s.At(s.E(30,-20),s.N(30,-20))-s.At(s.E(9,13),s.N(9,13))));
                game.weather.Simulate(game,1f/30);
                yield return Frames(1);
            }
            Physics.SyncTransforms();
            s.Start=BinarySystem.Time;
            s.Field=new FaunaField(game);
            game.eyes.fieldOfView=50;
            // Whoever looks is there for the animals, not for the picture.
            foreach(var part in game.GetComponentsInChildren<Renderer>()) if(part.enabled) { part.enabled=false; s.Hidden.Add(part); }
        }

        static void Direct(Scene s,LifeSeason season,params RunChecks.Leg[] legs)
        {
            double start=BinarySystem.Time;
            int kind=s.Kind;
            FaunaField.Director=(herd,now)=>herd==77?null:RunChecks.Round(herd,kind,7,season,legs,(float)(now-start));
        }

        // Ten frames of whatever is under way, with the camera to one side of it.
        static IEnumerator Strip(Scene s,string label,Func<Vector3> middle,Func<Vector3> from,float every,float fov=34,float rise=1.25f,int frames=10,bool follow=false)
        {
            var sheet=new Sheet(frames,5);
            game.eyes.fieldOfView=fov;
            var at=middle();
            // Another quarter if a trunk stands in the way.
            var off=from();
            for(int k=0;k<8 && Physics.Linecast(at+Quaternion.Euler(0,k%2==0?k*14:-k*14,0)*off+Vector3.up*.6f,at);k++) off=Quaternion.Euler(0,k%2==0?(k+1)*-14:(k+1)*14,0)*from();
            var eye=at+off;
            eye.y=GroundUnder(eye)+rise;
            for(int k=0;k<frames;k++)
            {
                for(float t=0;t<every;t+=1f/30)
                {
                    at=Vector3.Lerp(at,middle(),follow?.25f:.08f);
                    if(follow) { eye=at+off; eye.y=GroundUnder(eye)+rise; }
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(at-eye));
                    yield return s.Frame(1f/30,lives);
                }
                sheet.Add();
            }
            sheet.Write(label);
        }

        static float GroundUnder(Vector3 p)
        {
            var w=game.Rotation*p;
            return OceanWorld.TryFloor(game.Latitude*OceanWorld.Radius+w.x,game.SurfaceAngle*OceanWorld.Radius+w.z,out float y)?Mathf.Max(y,-OpenOcean.Draft)-game.Local.Position.y:p.y;
        }

        static Vector3 Mid(Scene s,int a,int b=-1,float up=.8f) => (b<0?s.Field[a].Position:.5f*(s.Field[a].Position+s.Field[b].Position))+Vector3.up*up;
        static int Find(Scene s,uint id) => s.Who(p=>p.Id==id);

        // From the side, off the line between two animals, towards the light.
        static Vector3 Beside(Vector3 line,Vector3 light,float metres)
        {
            var side=Vector3.Cross(Vector3.up,line).normalized;
            return (Vector3.Dot(side,light)<0?-side:side)*metres;
        }

        [LookView("sight")] static IEnumerator SightDay(Vector3 spot,Vector3 light) => Sighted(0,"day",0);
        [LookView("sight-dusk")] static IEnumerator SightLumen(Vector3 spot,Vector3 light) => Sighted(2,"lumen",0);
        [LookView("sight-night")] static IEnumerator SightNight(Vector3 spot,Vector3 light) => Sighted(0,"night",-16);

        // The P layer over a herd that has noticed nothing, then the first that sees
        // the walker, then its call on the way, then the herd on the run. Each from
        // the walker's own eyes and from a height.
        static IEnumerator Sighted(int world,string hour,float sun)
        {
            deadline+=1200;
            using var s=new Scene();
            float wait=0;
            if(sun<0)
            {
                int was=OceanWorld.World;
                OceanWorld.World=world;
                RunChecks.Shore(new System.Random(400+world),out double e,out double n,out _);
                while(wait<400000 && Mathf.Asin(SolarSystem.Surface(world,e/OceanWorld.Radius,n/OceanWorld.Radius,5,BinarySystem.Time+wait).Direction.y)*Mathf.Rad2Deg>sun) wait+=300;
                OceanWorld.World=was;
            }
            yield return Settle(s,world,0,wait);
            var owner=typeof(Expedition).GetProperty("Fauna",Instance);
            var before=game.Fauna;
            Direct(s,LifeSeason.Plenty,new RunChecks.Leg(LifeStation.Feed,s.E(58,0),s.N(58,0),9999,FaunaAct.Graze));
            RunChecks.Family(s.Field,904,s.Kind,s.E(58,0),s.N(58,0),10,2);
            RunChecks.Family(s.Field,905,s.Kind,s.E(120,45),s.N(120,45),6,1);
            s.Sit(s.E(-20,0),s.N(-20,0));
            yield return s.Until(()=>false,45,lives);
            owner.SetValue(game,s.Field);
            var hud=Layer(true);
            var stance=typeof(Footing).GetField("stance",Instance);
            float at=0;
            game.eyes.fieldOfView=60;
            Vector3 Herd() => s.Field.Count==0?Vector3.zero:s.Field[Mathf.Max(0,s.Who(p=>p.Rank==0 && p.Herd==904))].Position;
            IEnumerator Walk(float pace,Func<bool> until,float limit)
            {
                for(float t=0;t<limit && !until();t+=1f/30)
                {
                    at+=pace/30;
                    s.Sit(s.E(at,0),s.N(at,0));
                    var eye=s.At(s.E(at,0),s.N(at,0),1.65f);
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(Herd()+Vector3.up*.4f-eye));
                    yield return s.Frame(1f/30,lives);
                }
            }
            IEnumerator Take(string label)
            {
                Save($"sight-{hour}-{label}");
                Vector3 own=game.eyes.transform.position,way=Vector3.ProjectOnPlane(Herd()-own,Vector3.up).normalized;
                var turned=game.eyes.transform.rotation;
                var high=Herd()-way*30+Vector3.up*17;
                game.eyes.transform.SetPositionAndRotation(high,Quaternion.LookRotation(Herd()+way*4-high));
                for(int i=0;i<2;i++) { s.Field.Tick(0); yield return Frames(1); }
                Save($"sight-{hour}-{label}-high");
                game.eyes.transform.SetPositionAndRotation(own,turned);
                int calm=0,uneasy=0,seen=0;
                for(int i=0;i<s.Field.Count;i++) { float m=s.Field.Mood(i); if(m==0) calm++; else if(m==1) seen++; else uneasy++; }
                Debug.Log(FormattableString.Invariant($"LOOK sight {hour} {label}: walker {(Herd()-own).magnitude:F0} m from the old one, {calm} calm, {uneasy} uneasy, {seen} have seen him, {hud.AnimalMarks} marked, sun {s.Field.SunHeight:F0}"));
            }
            bool Called(float age) { foreach(var cry in s.Field.Cries) if(cry.id!=0 && cry.age>=age && cry.age<6) return true; return false; }
            try
            {
                stance.SetValue(game.Feet,1f);
                yield return Walk(1.45f,()=>at>14,40);
                yield return Walk(0,()=>false,2);
                yield return Take("calm");
                using(var draw=ProfilerRecorder.StartNew(ProfilerCategory.Gui,"GUI.Repaint",120))
                {
                    yield return Walk(0,()=>false,4);
                    double sum=0;
                    for(int i=0;i<draw.Count;i++) sum+=draw.GetSample(i).Value;
                    // The fields of view alone, without the names and tracks that were there before.
                    var tracks=(IDictionary)typeof(Instruments).GetField("tracks",Instance).GetValue(hud);
                    var fans=(IList)typeof(Instruments).GetField("fans",Instance).GetValue(hud);
                    var strokes=(IList)typeof(Instruments).GetField("lines",Instance).GetValue(hud);
                    var paint=typeof(Instruments).GetMethod("View",Instance);
                    var clock=new System.Diagnostics.Stopwatch();
                    int shown=0;
                    for(int k=0;k<100;k++)
                        for(int i=shown=0;i<s.Field.Count && shown<12;i++)
                        {
                            object track=tracks[(s.Field[i].Id,false)];
                            if(track==null) continue;
                            var input=new object[]{i,track,shown==0,1280f,720f};
                            clock.Start();
                            paint.Invoke(hud,input);
                            clock.Stop();
                            shown++;
                            if(shown==12) { fans.Clear(); strokes.Clear(); }
                        }
                    Debug.Log(FormattableString.Invariant($"LOOK sight {hour} IMGUI {sum*1e-6/Math.Max(1,draw.Count):F3} ms a frame with {hud.AnimalMarks} animals, of which the fields of view of {shown} take {clock.Elapsed.TotalMilliseconds/100:F3} ms"));
                }
                stance.SetValue(game.Feet,0f);
                yield return Walk(1.6f,()=>s.Who(p=>p.Act==FaunaAct.Watch && p.Focus!=Vector2.zero)>=0,40);
                yield return Walk(1.6f,()=>false,.7f);
                yield return Take("noticed");
                yield return Walk(2.65f,()=>Called(.45f),30);
                yield return Take("call");
                yield return Walk(0,()=>Called(1.7f),3);
                yield return Take("run");
            }
            finally { stance.SetValue(game.Feet,0f); Layer(false); owner.SetValue(game,before); }
        }

        [LookView("lives-drink")] static IEnumerator DrinkVesper(Vector3 spot,Vector3 light) => Drinking(0,0,"");
        [LookView("lives-drink-ochre")] static IEnumerator DrinkOchre(Vector3 spot,Vector3 light) => Drinking(1,0,"-ochre");
        [LookView("lives-drink-lumen")] static IEnumerator DrinkLumen(Vector3 spot,Vector3 light) => Drinking(2,0,"-lumen");
        [LookView("lives-drink-rime")] static IEnumerator DrinkRime(Vector3 spot,Vector3 light) => Drinking(3,0,"-rime");

        static IEnumerator Drinking(int world,int seed,string place)
        {
            deadline+=900;
            using var s=new Scene();
            yield return Settle(s,world,seed);
            var light=-RenderSettings.sun.transform.forward;
            Direct(s,LifeSeason.Plenty,new RunChecks.Leg(LifeStation.Feed,s.E(100,0),s.N(100,0),5,FaunaAct.Graze),new RunChecks.Leg(LifeStation.Water,s.E(2,0),s.N(2,0),9999,FaunaAct.Drink));
            RunChecks.Family(s.Field,904,s.Kind,s.E(100,0),s.N(100,0),7,1);
            yield return s.Until(()=>s.Who(p=>p.Act==FaunaAct.Drink && p.ActAge>.05f)>=0,400,lives);
            uint old=s.Field[Mathf.Max(0,s.Who(p=>p.Act==FaunaAct.Drink))].Id;
            var facing=s.Field[Find(s,old)].Forward;
            yield return Strip(s,"drink-side"+place,()=>Mid(s,Find(s,old),-1,.55f)+facing*.4f,()=>Beside(facing,light,4.4f),1.5f);
            yield return s.Until(()=>s.Who(p=>p.Act==FaunaAct.Drink && p.Rank==2 && p.ActAge>2)>=0,200,lives);
            yield return Strip(s,"drink-herd"+place,()=>s.At(s.E(1,0),s.N(1,0),.7f),()=>s.At(s.E(-9,9),s.N(-9,9))-s.At(s.E(1,0),s.N(1,0)),2.4f,54,1.9f);
        }

        [LookView("lives-nurse")]
        static IEnumerator Nursing(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            using var s=new Scene();
            yield return Settle(s,0,0);
            light=-RenderSettings.sun.transform.forward;
            Direct(s,LifeSeason.Plenty,new RunChecks.Leg(LifeStation.Feed,s.E(30,0),s.N(30,0),9999,FaunaAct.Graze));
            RunChecks.Family(s.Field,904,s.Kind,s.E(30,0),s.N(30,0),5,2);
            yield return s.Until(()=>s.Who(p=>p.Act==FaunaAct.Nurse && p.Maturity<1)>=0,500,lives);
            uint calf=s.Field[Mathf.Max(0,s.Who(p=>p.Act==FaunaAct.Nurse && p.Maturity<1))].Id;
            uint mother=s.Field[Find(s,calf)].Partner;
            Vector3 Out() { int c=Find(s,calf),m=Find(s,mother); return c<0 || m<0?Vector3.right*4:((s.Field[c].Position-s.Field[m].Position).normalized*.8f-s.Field[m].Forward).normalized*3.4f; }
            yield return Strip(s,"nurse",()=>Mid(s,Mathf.Max(0,Find(s,mother)),-1,.6f),Out,1.6f);
        }

        // Two bulls: side by side, then head to head.
        [LookView("lives-shove")]
        static IEnumerator Shoving(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            using var s=new Scene();
            yield return Settle(s,0,0);
            light=-RenderSettings.sun.transform.forward;
            Direct(s,LifeSeason.Rut,new RunChecks.Leg(LifeStation.Display,s.E(24,0),s.N(24,0),9999,FaunaAct.Display));
            RunChecks.Family(s.Field,904,s.Kind,s.E(24,0),s.N(24,0),7,0);
            yield return s.Until(()=>s.Who(p=>p.Act==FaunaAct.Parallel)>=0,600,lives);
            if(s.Who(p=>p.Act==FaunaAct.Parallel) is >=0 and int first)
            {
                uint a=s.Field[first].Id,b=s.Field[first].Partner;
                yield return Strip(s,"parallel",()=>Mid(s,Mathf.Max(0,Find(s,a)),Find(s,b)),()=>Beside(s.Field[Find(s,a)].Forward,light,7.5f),2.2f,40,1.7f,10,true);
            }
            yield return s.Until(()=>s.Who(p=>p.Act==FaunaAct.Shove)>=0,1200,lives);
            if(s.Who(p=>p.Act==FaunaAct.Shove) is >=0 and int second)
            {
                uint a=s.Field[second].Id,b=s.Field[second].Partner;
                yield return Strip(s,"shove",()=>Mid(s,Mathf.Max(0,Find(s,a)),Find(s,b),.65f),()=>Beside(s.Field[Find(s,a)].Forward,light,5.2f),1.1f,40,1.7f,10,true);
            }
        }

        [LookView("lives-frost")]
        static IEnumerator Frosts(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            using var s=new Scene();
            yield return Settle(s,3,0);
            light=-RenderSettings.sun.transform.forward;
            Direct(s,LifeSeason.Rut,new RunChecks.Leg(LifeStation.Display,s.E(45,0),s.N(45,0),9999,FaunaAct.Graze));
            RunChecks.Family(s.Field,904,s.Kind,s.E(45,0),s.N(45,0),8,2);
            yield return s.Until(()=>s.Who(p=>p.Act==FaunaAct.Clash && p.ActAge<.2f && p.Speed<.1f)>=0 || s.Who(p=>p.Act==FaunaAct.Clash && p.Speed>3)>=0,900,lives);
            if(s.Who(p=>p.Act==FaunaAct.Clash) is >=0 and int one)
            {
                uint a=s.Field[one].Id,b=s.Field[one].Partner;
                yield return Strip(s,"clash",()=>Mid(s,Mathf.Max(0,Find(s,a)),Find(s,b),.7f),()=>Beside(s.Field[Find(s,a)].Forward,light,9.5f),.45f,46,2.3f);
            }
            yield return s.Until(()=>s.Who(p=>p.Partner!=0)<0,200,lives);
            // A person walks up to seventeen metres, and that is near enough.
            int lead=Mathf.Max(0,s.Who(p=>p.Rank==0));
            var centre=Mid(s,lead,-1,0);
            var way=(s.At(s.E(9,13),s.N(9,13))-centre).normalized;
            for(float d=34;d>16.5f && s.Who(p=>p.Act==FaunaAct.Ring)<0;d-=1.4f/30)
            {
                game.transform.position=centre+way*d;
                yield return s.Frame(1f/30,lives);
            }
            yield return Strip(s,"ring",()=>centre+Vector3.up*.6f,()=>way*12.5f,1.1f,46,3.4f);
        }

        [LookView("lives-bask")]
        static IEnumerator Basking(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            using var s=new Scene();
            yield return Settle(s,1,0,LowSun(1));
            light=-RenderSettings.sun.transform.forward;
            Direct(s,LifeSeason.Rut,new RunChecks.Leg(LifeStation.Bask,s.E(35,0),s.N(35,0),9999,FaunaAct.Bask));
            RunChecks.Family(s.Field,904,s.Kind,s.E(35,0),s.N(35,0),6,1);
            yield return s.Until(()=>s.Who(p=>p.Act==FaunaAct.Bask && p.ActAge>14)>=0,200,lives);
            int one=Mathf.Max(0,s.Who(p=>p.Act==FaunaAct.Bask));
            uint a=s.Field[one].Id;
            yield return Strip(s,"bask",()=>Mid(s,Mathf.Max(0,Find(s,a)),-1,.6f),()=>(new Vector3(light.x,0,light.z).normalized+.5f*s.Field[Find(s,a)].Forward).normalized*6,3,46,1.3f);
            yield return s.Until(()=>s.Who(p=>p.Act==FaunaAct.Parallel)>=0,900,lives);
            if(s.Who(p=>p.Act==FaunaAct.Parallel) is >=0 and int first)
            {
                uint x=s.Field[first].Id,y=s.Field[first].Partner;
                yield return Strip(s,"bask-duel",()=>Mid(s,Mathf.Max(0,Find(s,x)),Find(s,y),.6f),()=>new Vector3(light.x,0,light.z).normalized*7.5f,2.4f,44);
            }
        }

        // Seconds from now until the sun stands low over the first landing.
        static float LowSun(int world)
        {
            float best=0,least=float.MaxValue;
            var random=new System.Random(400+world);
            RunChecks.Shore(random,out double e,out double n,out _);
            int was=OceanWorld.World;
            OceanWorld.World=world;
            for(float t=0;t<400000;t+=300)
            {
                float height=Mathf.Asin(SolarSystem.Surface(world,e/OceanWorld.Radius,n/OceanWorld.Radius,5,BinarySystem.Time+t).Direction.y)*Mathf.Rad2Deg;
                if(Mathf.Abs(height-13)>=least) continue;
                least=Mathf.Abs(height-13);
                best=t;
                if(least<.6f) break;
            }
            OceanWorld.World=was;
            return best;
        }

        [LookView("lives-wade")]
        static IEnumerator Wading(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            using var s=new Scene();
            yield return Settle(s,2,0);
            light=-RenderSettings.sun.transform.forward;
            Direct(s,LifeSeason.Plenty,new RunChecks.Leg(LifeStation.Water,s.E(2,0),s.N(2,0),9999,FaunaAct.Wade));
            RunChecks.Family(s.Field,904,s.Kind,s.E(10,0),s.N(10,0),7,0);
            yield return s.Until(()=>s.Field.CountOf(FaunaAct.Wade)>=4 && s.Who(p=>p.Act==FaunaAct.Wade && p.ActAge>25)>=0,500,lives);
            int one=Mathf.Max(0,s.Who(p=>p.Act==FaunaAct.Wade && !p.Sentinel && p.Hunger>.55f && p.ActAge<140));
            uint a=s.Field[one].Id;
            yield return Strip(s,"wade-line",()=>Mid(s,Mathf.Max(0,Find(s,a)),-1,.6f),()=>Beside(new Vector3(s.Inland.x,0,s.Inland.y),light,13),2.6f,46,2.6f);
            yield return Strip(s,"wade-near",()=>Mid(s,Mathf.Max(0,Find(s,a)),-1,.6f),()=>-5.2f*new Vector3(s.Inland.x,0,s.Inland.y),1.6f,40,1.5f);
        }

        // Twenty minutes from one seat. Nobody moves the camera but the eye,
        // which turns to what there is to see.
        [LookView("lives-sit")] static IEnumerator SitVesper(Vector3 spot,Vector3 light) => Sitting(0,"sit");
        [LookView("lives-sit-ochre")] static IEnumerator SitOchre(Vector3 spot,Vector3 light) => Sitting(1,"sit-ochre");
        [LookView("lives-sit-lumen")] static IEnumerator SitLumen(Vector3 spot,Vector3 light) => Sitting(2,"sit-lumen");
        [LookView("lives-sit-rime")] static IEnumerator SitRime(Vector3 spot,Vector3 light) => Sitting(3,"sit-rime");

        static IEnumerator Sitting(int world,string label)
        {
            deadline+=1800;
            using var s=new Scene();
            yield return Settle(s,world,0,world==1?LowSun(1):0);
            Direct(s,LifeSeason.Rut,new RunChecks.Leg(LifeStation.Feed,s.E(110,0),s.N(110,0),40,FaunaAct.Graze),new RunChecks.Leg(LifeStation.Water,s.E(2,0),s.N(2,0),470,FaunaAct.Drink),
                new RunChecks.Leg(LifeStation.Display,s.E(38,-14),s.N(38,-14),930,FaunaAct.Display),new RunChecks.Leg(LifeStation.Feed,s.E(60,-20),s.N(60,-20),9999,FaunaAct.Graze));
            RunChecks.Family(s.Field,904,s.Kind,s.E(110,0),s.N(110,0),7,1);
            s.Field.Put(77,FaunaPopulation.Riftstalker,0,s.E(70,-95),s.N(70,-95),0,false,.45f,-1,hungry:true);
            var sheet=new Sheet(20,5);
            var eye=s.At(s.E(9,13),s.N(9,13),1.6f);
            var gaze=s.At(s.E(60,0),s.N(60,0),1)-eye;
            game.eyes.fieldOfView=48;
            for(int minute=0;minute<20;minute++)
            {
                for(int i=0;i<1150;i++)
                {
                    RunChecks.Advance(s.Field,lives);
                    if(i%400==0) { game.weather.Simulate(game,1f/30); yield return Frames(1); }
                }
                // Where most of them are, and nearer ones count for more.
                var pull=Vector3.zero;
                for(int i=0;i<s.Field.Count;i++) { var to=s.Field[i].Position-eye; pull+=to.normalized/(4+to.magnitude); }
                if(pull!=Vector3.zero) gaze=pull.normalized;
                gaze.y=Mathf.Clamp(gaze.y,-.12f,.06f);
                for(int i=0;i<75;i++)
                {
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(gaze));
                    yield return s.Frame(1f/30,lives);
                }
                sheet.Add();
                if(minute is 4 or 5 or 6 or 9 or 12) Save($"{label}-{minute+1:00}");
                var acts=new Dictionary<FaunaAct,int>();
                for(int i=0;i<s.Field.Count;i++) acts[s.Field[i].Act]=acts.TryGetValue(s.Field[i].Act,out int n)?n+1:1;
                Debug.Log($"LOOK minute {minute+1}: {string.Join(", ",acts)}");
            }
            sheet.Write(label);
        }
    }
}
