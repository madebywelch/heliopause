#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // The pad as its owner plays it: his own eyes and keys, every frame of the game,
    // filmed from the first corner to the last plate. HELIOPAUSE_LOOK_VIEWS=home-owner-day,
    // home-owner-night, home-owner-snow, home-owner-ride (a ship with a trike) or home-owner-land (Kestrel).
    public static partial class HomeViews
    {
        internal static Func<RenderTexture> screen;
        internal static Action<string> keepsake;
        internal static string folder;
        const BindingFlags Deep=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;

        // Nine pictures on a sheet, a picture every so many seconds of the game.
        sealed class Reel
        {
            const int Wide=640, High=360;
            readonly string name;
            readonly float every;
            readonly Texture2D sheet=new(Wide*3,High*3,TextureFormat.RGB24,false);
            float left;
            int frame;
            internal Reel(string name,float every) => (this.name,this.every)=(name,every);
            internal IEnumerator Next()
            {
                yield return frames(1);
                if((left-=Time.captureDeltaTime)>0) yield break;
                left+=every;
                yield return new WaitForEndOfFrame();
                var source=screen();
                var small=RenderTexture.GetTemporary(Wide,High,0,RenderTextureFormat.ARGB32);
                source.filterMode=FilterMode.Bilinear;
                var prior=RenderTexture.active;
                if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(source,small,new Vector2(1,-1),Vector2.up); else Graphics.Blit(source,small);
                RenderTexture.active=small;
                int k=frame++%9;
                sheet.ReadPixels(new Rect(0,0,Wide,High),k%3*Wide,(2-k/3)*High);
                RenderTexture.active=prior;
                RenderTexture.ReleaseTemporary(small);
                if(k==8) Store();
            }
            void Store()
            {
                File.WriteAllBytes(Path.Combine(folder,$"{name}-{(frame-1)/9:D2}.png"),sheet.EncodeToPNG());
                sheet.SetPixels32(new Color32[Wide*3*High*3]);
            }
            internal void End() { if(frame%9!=0) Store(); UnityEngine.Object.Destroy(sheet); }
        }

        static Vector3 gaze;
        // A head that follows, not one that snaps.
        static void Follow(Vector3 at,float dt) { gaze=Vector3.Lerp(gaze,at,1-Mathf.Exp(-2.2f*dt)); Look(gaze); }

        static Vector3 Ground(HomeSite site,Vector3 local)
        {
            site.Plan(local,out double e,out double n);
            return World(site,new Vector3(local.x,game.Home.Ground(OceanWorld.World,e,n,out float y)?y-site.Anchor.Level:0,local.z));
        }

        static IEnumerator Owner()
        {
            if(only.Contains("home-owner-day")) yield return Whole("day",dusk()-2600);
            if(only.Contains("home-owner-near")) yield return Whole("near",dusk()-2600);
            if(only.Contains("home-owner-dusk")) yield return Whole("dusk",dusk()-700);
            if(only.Contains("home-owner-night")) yield return Whole("night",Dark());
            if(only.Contains("home-owner-ride")) yield return Ride();
            if(only.Contains("home-owner-land")) yield return Touchdown();
            if(only.Contains("home-owner-snow")) yield return InSnow();
            if(only.Contains("home-owner-dark")) yield return Powerless();
            if(only.Contains("home-owner-cost")) yield return Bill();
        }

        static HomeAnchor field;
        // Charger and pad with the tool in hand, as on the first evening.
        static IEnumerator Ask(string name,Vector3 middle,Reel film)
        {
            var draft=new HomeSite { Anchor=field };
            yield return Tap(RobotBuilderKey());
            Require(game.Pack.Held==Heliopause.Inventory.Tool.Builder,"the belt shortcut draws the Builder");
            yield return Take(HomeKind.Charger);
            yield return Aim(Ground(draft,middle+new Vector3(4.6f,0,-7.2f)));
            yield return frames(12);
            Require(game.Build.Ready,$"the charger fits, {game.Build.Why}");
            yield return Click();
            yield return frames(6);
            Twin(Yard);
            yield return Take(HomeKind.Pad);
            yield return Aim(Ground(draft,middle+new Vector3(-3,0,-3)));
            for(int i=0;i<15;i++) yield return film.Next();
            yield return Push();
            for(int i=1;i<=60;i++)
            {
                Look(Ground(draft,Vector3.Lerp(middle+new Vector3(-3,0,-3),middle+new Vector3(3,0,3),i/60f)));
                Pointer(true);
                yield return film.Next();
                if(i==36) keepsake($"play-{name}-pull");
            }
            Pointer(true);
            yield return frames(2);
            keepsake($"play-{name}-pulled");
            Pointer(false);
            for(int i=0;i<8;i++) yield return film.Next();
            Require(Ledger.Sites.Any(s=>s.Pads.Count>0),$"letting go leaves a pad, {game.Build.Last}");
            yield return Tap(RobotBuilderKey());
        }

        // From where he stands: watch both, now the one, now the other.
        static IEnumerator Watch(string name,HomeSite site,Reel film,float most,float still,bool step)
        {
            ushort id=site.Pads.Keys.Max();
            int crew=site.Crews.Keys.First();
            var f=site.Fittings[id];
            RobotCrew Crew() => site.Crews[(ushort)crew];
            float t=0, next=still, turn=0;
            int focus=0, count=0;
            bool blocked=!step, saved=!step;
            var stood=game.transform.position;
            gaze=World(site,f.Position);
            for(;t<most && !(site.Pads[id].Full && Crew().Idle);t+=Time.captureDeltaTime)
            {
                if((turn-=Time.captureDeltaTime)<0) { turn=9; focus=1-focus; }
                var c=Crew();
                var at=(c.At[focus]*2+c.At[1-focus])/3;
                Follow(World(site,new Vector3(at.x,f.Position.y+.4f,at.y)),Time.captureDeltaTime);
                yield return film.Next();
                if(site.Pads[id].Count!=count) { count=site.Pads[id].Count; Debug.Log($"LOOK play {name} plate {count} at {t:F0} s"); }
                if(t>=next) { keepsake($"play-{name}-{t:000}"); next+=still; Debug.Log($"LOOK play {name} {t:F0} s {Tell(site)}"); }
                // He walks into the lane, stands there and goes back.
                if(!blocked && t>58 && c.Units[0].Laden && c.Units[0].Leg<c.Units[0].Legs.Count && c.Units[0].Legs[c.Units[0].Leg].Kind==RobotLeg.Sort.Move)
                {
                    blocked=true;
                    var leg=c.Units[0].Legs[c.Units[0].Leg];
                    var lane=leg.To+(leg.To-leg.From).normalized*1.1f;
                    var goal=new Vector3(lane.x,f.Position.y,lane.y);
                    press(new[]{Key.W,Key.LeftShift});
                    for(int i=0;i<150 && new Vector2(game.transform.position.x-World(site,goal).x,game.transform.position.z-World(site,goal).z).magnitude>.5f;i++) { Look(World(site,goal)); yield return film.Next(); }
                    press(Array.Empty<Key>());
                    bool held=false;
                    for(int i=0;i<150;i++) { var r=Crew().At[0]; Follow(World(site,new Vector3(r.x,f.Position.y+.5f,r.y)),Time.captureDeltaTime); yield return film.Next(); held|=Crew().Units[0].Held; if(i==110) keepsake($"play-{name}-block"); }
                    var me=game.Home.Into(site,game.transform.position);
                    Debug.Log($"LOOK play {name} in its way: held {held}, {(Crew().At[0]-new Vector2(me.x,me.z)).magnitude:F2} m between us  {Tell(site)}");
                    press(new[]{Key.W});
                    for(int i=0;i<220 && (Flat(game.transform.position)-Flat(stood)).magnitude>.6f;i++) { Look(stood+Vector3.up*1.2f); yield return film.Next(); }
                    press(Array.Empty<Key>());
                }
                // Save and Continue in the middle of it.
                if(!saved && t>120)
                {
                    saved=true;
                    Debug.Log("LOOK play before "+Tell(site));
                    var text=JsonUtility.ToJson(HomeRecord.Capture(Ledger,0));
                    HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>(text),Ledger,0,game.Home);
                    site=Ledger.Sites.First(s=>s.Pads.Count>0);
                    yield return film.Next();
                    Debug.Log("LOOK play after "+Tell(site));
                }
            }
            Debug.Log($"LOOK play {name} over after {t:F0} s {Tell(site)}");
            Require(site.Pads[id].Full,"the pad is whole");
        }

        static IEnumerator Whole(string name,double hour)
        {
            Clear();
            BinarySystem.Reset(hour);
            yield return frames(10);
            Ledger.Provision(0,1200);
            field=Find(4,4,.6f,0,0,24,50);
            var middle=new Vector3(4.5f,0,4.5f);
            var draft=new HomeSite { Anchor=field };
            place(World(draft,middle+new Vector3(-2.5f,0,-11)),0);
            game.Pack.Reset();
            yield return Settle(60);
            var film=new Reel("film-"+name+"-ask",.25f);
            yield return Ask(name,middle,film);
            film.End();
            var site=Yard;
            // To the side of it, where one sees both.
            var spot=site.Fittings[site.Pads.Keys.First()];
            // Between the two stacks, or to the side of it, where one sees both.
            place(World(site,spot.Position+(name=="near"?new Vector3(.2f,0,-8.6f):new Vector3(-6.8f,0,-6.2f))),45);
            film=new Reel("film-"+name,name=="near"?.5f:1.5f);
            yield return Watch(name,site,film,420,name=="day"?11:20,name=="day");
            film.End();
            site=Yard;
            // Up onto it on foot.
            press(new[]{Key.W});
            var on=World(site,spot.Position+Vector3.up*.4f);
            for(int i=0;i<300 && (Flat(game.transform.position)-Flat(on)).magnitude>.5f;i++) { Look(on+Vector3.up); yield return frames(1); }
            press(Array.Empty<Key>());
            yield return frames(20);
            var feet=game.Home.Into(site,game.transform.position);
            Debug.Log($"LOOK play {name} boots {feet.y-site.Pads.Values.First().Face(spot,new Vector2(feet.x,feet.z)):F3} m over the plates");
            Look(World(site,spot.Position+new Vector3(-.75f,.2f,-1.5f)));
            yield return frames(20);
            keepsake($"play-{name}-on-it");
            Look(World(site,site.Fittings[site.Crews.Keys.First()].Position+Vector3.up*.5f));
            yield return frames(20);
            keepsake($"play-{name}-home");
        }

        static ushort Down(ref HomeSite site,HomeKind kind,double east,double north,float yaw,bool done)
        {
            var anchor=new HomeAnchor { World=OceanWorld.World, East=east, North=north, Heading=0 };
            game.Home.Ground(OceanWorld.World,east,north,out anchor.Level);
            var f=new HomeFitting { Kind=kind, Mount=HomeMount.Ground };
            if(site!=null) { var p=site.Local(east,north); f.Set(new Vector3(p.x,anchor.Level-site.Anchor.Level,p.y),yaw); }
            var no=Ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site?.Id??0, Revision=site?.Revision??0, Kind=kind, Spot=f, Anchor=anchor },Free,out var made);
            Require(no==HomeRefusal.None,$"{kind} stands, {no}");
            site=made;
            if(kind==HomeKind.Charger) Twin(site);
            ushort id=site.Fittings.Keys.Max();
            if(done) for(int i=0;i<16;i++) Ledger.Lay(site,id,i);
            return id;
        }

        // The trike, with keys, over the edge onto the plates, a turn on them and down again.
        static IEnumerator Ride()
        {
            Clear();
            BinarySystem.Reset(dusk()-2600);
            Ledger.Provision(0,5000);
            field=Find(4,4,.6f,0,0,24,50);
            HomeSite site=null, draft=new HomeSite { Anchor=field };
            draft.Plan(new Vector3(4.5f,0,4.5f),out double e,out double n);
            ushort pad=Down(ref site,HomeKind.Pad,e,n,0,true);
            var f=site.Fittings[pad];
            var bike=game.Vehicles[0];
            place(World(site,new Vector3(-3,0,-12)),0);
            yield return Settle(30);
            Require(bike.Park(World(site,new Vector3(.4f,.5f,-13)),0),"the trike stands on the grass");
            yield return frames(20);
            place(bike.Root.TransformPoint(-1.5f,0,0),0);
            yield return frames(5);
            yield return Aim(bike.Root.TransformPoint(0,.7f,0));
            yield return Tap(Key.F);
            Require(bike.Riding,$"F takes the seat, prompt {game.Prompt}");
            yield return Tap(Key.I); yield return frames(40); Require(bike.Powered,"I switches it on");
            var film=new Reel("film-ride",.2f);
            float worst=0;
            for(int i=0;i<330;i++)
            {
                var p=game.Home.Into(site,bike.Root.position);
                // Onto the middle, a circle there, then off on the far side.
                var keys=i<200?bike.Speed<(p.z>-4?1.6f:4)?new[]{Key.W}:Array.Empty<Key>():new[]{Key.Space};
                press(keys);
                yield return film.Next();
                if(i%15==0) Debug.Log(FormattableString.Invariant($"LOOK ride {i/30f:F1} s at {p.x:F2},{p.z:F2} up {p.y-site.Pads[pad].Face(f,new Vector2(p.x,p.z)):F3} over the face, speed {bike.Speed:F2}, tilt {Vector3.Angle(bike.Root.up,Vector3.up):F1}"));
                worst=Mathf.Max(worst,Vector3.Angle(bike.Root.up,Vector3.up));
                if(i==100 || i==200) keepsake($"play-ride-{i}");
                if(Mathf.Abs(p.z)<.5f+0 && i<200) i=200;
            }
            film.End();
            press(Array.Empty<Key>());
            yield return frames(10);
            Debug.Log($"LOOK ride worst tilt {worst:F1}, stands at {game.Home.Into(site,bike.Root.position)} pad {f.Position}");
            keepsake("play-ride-end");
            yield return Tap(Key.F);
            yield return frames(30);
            var c=World(site,f.Position);
            yield return shot("play-ride-stands",c+new Vector3(-4.6f,1.5f,-4.2f),bike.Root.position+Vector3.up*.3f,48);
            // At speed into a robot that is out.
            ushort home=Down(ref site,HomeKind.Charger,e+9,n-6,0,false);
            ushort second=Down(ref site,HomeKind.Pad,e+14,n+2,0,false);
            yield return Hurry(60,()=>site.Crews[home].Units.All(u=>u.Task==RobotTask.Plate));
            Debug.Log("LOOK ride "+Tell(site));
            var crew=site.Crews[home];
            var way=new Vector2(.12f,-1).normalized;
            var from=crew.At[0]+way*11;
            bike.Park(World(site,new Vector3(from.x,.6f,from.y)),Mathf.Atan2(-way.x,-way.y)*Mathf.Rad2Deg);
            yield return frames(10);
            place(bike.Root.TransformPoint(-1.5f,0,0),0);
            yield return frames(5);
            yield return Aim(bike.Root.TransformPoint(0,.7f,0));
            yield return Tap(Key.F);
            Require(bike.Riding,"in the seat again");
            yield return Tap(Key.I);
            yield return frames(20);
            film=new Reel("film-ram",.2f);
            bool over=false;
            for(int i=0;i<420;i++)
            {
                var p=game.Home.Into(site,bike.Root.position);
                var to=crew.At[0]-new Vector2(p.x,p.z);
                float head=Mathf.DeltaAngle(bike.Root.eulerAngles.y,Mathf.Atan2(to.x,to.y)*Mathf.Rad2Deg);
                over|=!crew.Units[0].Stands;
                press(over?new[]{Key.Space}:head>4?new[]{Key.W,Key.D}:head<-4?new[]{Key.W,Key.A}:new[]{Key.W});
                yield return film.Next();
                if(i%20==0) Debug.Log(FormattableString.Invariant($"LOOK ram {i/30f:F1} s {to.magnitude:F1} m apart at {bike.Speed:F1} m/s, over {over} {crew.Units[0].Fallen:F0}"));
            }
            film.End();
            press(Array.Empty<Key>());
            keepsake("play-ram-end");
            Debug.Log($"LOOK ram thrown over {over}  "+Tell(site));
        }

        // Down with C onto finished plates, while another pad is in the works beside it.
        static IEnumerator Touchdown()
        {
            Clear();
            BinarySystem.Reset(dusk()-2600);
            Ledger.Provision(0,5000);
            HomeSite site=null;
            var ground=Find(8,8,1.0f,0,0,40,58);
            double e=ground.East+6, n=ground.North+6;
            var turned=game.Rotation;
            var foot=game.Rotation*LandingGear.Feet[1];
            ushort pad=Down(ref site,HomeKind.Pad,e+foot.x,n+foot.z,0,true);
            ushort home=Down(ref site,HomeKind.Charger,e+foot.x+12,n+foot.z+2,0,false);
            ushort second=Down(ref site,HomeKind.Pad,e+foot.x+10,n+foot.z+11,0,false);
            var f=site.Fittings[pad];
            yield return Hurry(20);
            typeof(Expedition).GetMethod("SetStation",Deep).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return frames(5);
            if(!game.EngineOn) game.HelmAction("Engine");
            yield return frames(200);
            float high=site.Anchor.Level+f.Position.y+7;
            for(int k=0;k<2;k++)
            {
                game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,high,Vector3.zero);
                game.StopTurn(turned);
                for(int i=0;i<4;i++) game.weather.Simulate(game,1f/30);
                yield return frames(40);
            }
            if(!game.GearDown) yield return Tap(Key.L);
            for(int k=0;k<3;k++)
            {
                game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,high,Vector3.zero);
                game.StopTurn(turned);
                yield return frames(20);
            }
            Debug.Log($"LOOK land from {game.Altitude:F1} m gear {game.GearDown} active {game.Local.Active}");
            var film=new Reel("film-land",.3f);
            press(new[]{Key.C});
            int over=0;
            float rest=0;
            for(int i=0;i<1200 && rest<3;i++)
            {
                yield return film.Next();
                over=Mathf.Max(over,site.Crews[home].Units.Count(u=>!u.Stands));
                if(!game.Local.Active) rest+=1/30f;
                if(i%30==0) Debug.Log(FormattableString.Invariant($"LOOK land {i/30f:F0} s height {game.Local.Position.y-site.Anchor.Level:F2} v {game.Local.Velocity:F2} active {game.Local.Active} load {game.Local.StrutLoad:F2} tilt {Vector3.Angle(Quaternion.Inverse(game.Rotation)*Vector3.up,Vector3.up):F1} robots over {over}"));
            }
            press(Array.Empty<Key>());
            film.End();
            yield return frames(60);
            var gear=game.weather.GetComponentInChildren<LandingGear>(true);
            for(int i=0;i<4;i++) if(gear && gear.Sole(i,out var sole))
            {
                var p=game.Home.Into(site,sole);
                var at=new Vector2(p.x,p.z);
                site.Plan(p,out double pe,out double pn);
                game.Home.Ground(OceanWorld.World,pe,pn,out float earth);
                bool plate=PadWork.At(site.Pads[pad].In(f,at))>=0;
                Debug.Log(FormattableString.Invariant($"LOOK land foot {i} on plates {plate}: {p.y-(plate?site.Pads[pad].Face(f,at):earth-site.Anchor.Level):F3} m over them"));
            }
            Debug.Log($"LOOK land stands {!game.Local.Active}, legs {game.damage.LegsIntact}, hull {game.damage.Integrity:F0}%, robots over {over}  {Tell(site)}");
            var spot=World(site,f.Position);
            yield return shot("play-land-foot",spot+new Vector3(3.4f,1.2f,3.2f),spot+Vector3.up*.3f,46);
            yield return shot("play-land-ship",spot+new Vector3(9,2.2f,12),spot+new Vector3(-2,1.5f,-5),56);
            yield return Hurry(40);
            var robot=site.Crews[home].At[0];
            var see=World(site,new Vector3(robot.x,f.Position.y+.4f,robot.y));
            yield return shot("play-land-robots",see+new Vector3(3.5f,1.5f,4),see,50);
            Debug.Log($"LOOK land later {Tell(site)}");
        }

        // On Rime, where snow lies.
        static IEnumerator InSnow()
        {
            Clear();
            OceanWorld.World=3;
            LandingSite cold=default;
            for(uint seed=1;seed<400;seed++)
            {
                cold=LandingSite.Find(seed);
                float c=SnowReading.Temperature(3,cold.East,cold.North,Mathf.Max(0,OceanWorld.Height(cold.East,cold.North)),0);
                if(c is >-16 and <-7 && cold.Deck is >4 and <90) break;
            }
            BinarySystem.Reset(0);
            game.Local.Park(cold);
            game.StopTurn(cold.Pose);
            yield return frames(90);
            BinarySystem.Reset(dusk()-1500);
            Ledger.Provision(0,1200);
            Debug.Log($"LOOK snow lies {game.weather.Snow.Lying:F2}");
            field=Find(4,4,.9f,0,0,20,42);
            var middle=new Vector3(4.5f,0,4.5f);
            place(World(new HomeSite { Anchor=field },middle+new Vector3(-2.5f,0,-11)),0);
            game.Pack.Reset();
            yield return Settle(60);
            var film=new Reel("film-snow-ask",.25f);
            yield return Ask("snow",middle,film);
            film.End();
            var site=Yard;
            var spot=site.Fittings[site.Pads.Keys.First()];
            place(World(site,spot.Position+new Vector3(-6.8f,0,-6.2f)),45);
            game.weather.DebugPanel.Set(game,WeatherPreset.Rain);
            film=new Reel("film-snow",2);
            yield return Watch("snow",site,film,420,30,false);
            film.End();
            // It goes on snowing on the finished plates.
            for(int i=0;i<900;i++) yield return frames(1);
            keepsake("play-snow-lies");
            Debug.Log($"LOOK snow lies {game.weather.Snow.Lying:F2} hull {game.weather.Snow.Hull:F2}");
            yield return shot("play-snow-plates",World(site,spot.Position+new Vector3(-3.5f,1.5f,-4.5f)),World(site,spot.Position),55);
        }

        // The same view with robots and pad and without them.
        static IEnumerator Bill()
        {
            Clear();
            BinarySystem.Reset(dusk()-2600);
            Ledger.Provision(0,5000);
            HomeSite site=null;
            field=Find(4,4,.6f,0,0,24,50);
            var draft=new HomeSite { Anchor=field };
            draft.Plan(new Vector3(4.5f,0,4.5f),out double e,out double n);
            Down(ref site,HomeKind.Charger,e+4.6,n-7.2,0,false);
            ushort pad=Down(ref site,HomeKind.Pad,e,n,0,false);
            yield return Hurry(75);
            var eye=World(site,site.Fittings[pad].Position+new Vector3(-6,1.7f,-7));
            var at=World(site,site.Fittings[pad].Position+new Vector3(0,.4f,-1));
            for(int pass=0;pass<4;pass++)
            {
                bool with=pass%2==0;
                if(pass==1 || pass==3) Clear();
                if(pass==2) { site=null; Down(ref site,HomeKind.Charger,e+4.6,n-7.2,0,false); pad=Down(ref site,HomeKind.Pad,e,n,0,false); yield return Hurry(75); }
                yield return shot($"play-cost-{(with?"with":"without")}",eye,at,58);
                game.enabled=false;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(at-eye));
                var clock=new System.Diagnostics.Stopwatch();
                double worst=0, sum=0;
                int count=0;
                for(int i=0;i<300;i++)
                {
                    clock.Restart();
                    game.Home.Tick(1/60f);
                    double ms=clock.Elapsed.TotalMilliseconds;
                    if(i>30) { sum+=ms; count++; worst=Math.Max(worst,ms); }
                    if(i%5==0) yield return frames(1);
                }
                Debug.Log(FormattableString.Invariant($"LOOK cost {(with?"with robots":"without")} homes tick {sum/count:F3} ms, worst {worst:F2}"));
                game.enabled=true;
            }
        }

        // A charger that has lost its ship: the batteries run down, they come home and glow red.
        static IEnumerator Powerless()
        {
            Clear();
            BinarySystem.Reset(dusk()-700);
            Ledger.Provision(0,5000);
            HomeSite site=null;
            field=Find(4,4,.6f,0,0,40,58);
            ushort home=Down(ref site,HomeKind.Charger,field.East+9,field.North,270,false);
            Down(ref site,HomeKind.Pad,field.East+4.5,field.North+4.5,0,false);
            var crew=site.Crews[home];
            yield return Hurry(30);
            Debug.Log("LOOK dark "+Tell(site));
            foreach(var u in crew.Units) u.Charge=.112f;
            Require(site.Stock>0,"the plates lie on the ground, not in the ship");
            // The ship leaves, and with her the current.
            // A hundred metres off, so that the homes there still run.
            game.Local.ManualEntry(game.Latitude-90/OceanWorld.Radius,game.SurfaceAngle,60,Vector3.zero);
            Debug.Log("LOOK dark away "+Vector2.Distance(default,new Vector2((float)(field.East-game.Latitude*OceanWorld.Radius),(float)(field.North-game.SurfaceAngle*OceanWorld.Radius))));
            yield return Hurry(140,()=>crew.Idle && crew.Units[0].Help);
            Debug.Log($"LOOK dark {Tell(site)} on the ground {site.Stock} kg");
            Require(site.Stock>0 && site.Pads.Values.First().Pile.Any(p=>p>0),"the stacks stay when the ship leaves");
            Require(crew.Idle && crew.Units[0].Help && crew.Units[1].Help,"without power they come home and call");
        }
    }
}
#endif
