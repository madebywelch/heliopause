#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The star, its worlds, their climate and the map, looked at in the running
    // game. PILOT_PART is bare, tools, town, cold or both. Copied beside the runtime by run.py.
    public sealed class LifeTour : MonoBehaviour
    {
        const BindingFlags Any=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        const string Running="Heliopause.LifeTour";
        const float Frame=1f/30;
        static string Output => Environment.GetEnvironmentVariable("PILOT_OUTPUT");
        static string Meeting => Environment.GetEnvironmentVariable("PILOT_MEETING");
        static string Part => Environment.GetEnvironmentVariable("PILOT_PART");
        static ShipType Ship => ShipType.Kestrel;
        static bool Nuts => Environment.GetEnvironmentVariable("PILOT_NUTS")=="1";
        static bool ByPad => Part=="pad";

        Expedition game;
        EditorWindow view;
        Keyboard keys;
        Mouse mouse;
        Gamepad pad;
        readonly HashSet<Key> held=new();
        readonly HashSet<Btn> pressed=new();
        Vector2 look, left, right, point;
        float l2, r2;
        bool click;
        int faults, shots;
        float hottest;
        string doing="";

        public static void StartTests()
        {
            if(!Application.isBatchMode || string.IsNullOrEmpty(Output)) throw new InvalidOperationException("Run through Tools/Tests/Pilot/run.py.");
            if(Part=="nut-cost") Environment.SetEnvironmentVariable("HELIOPAUSE_SITE_SEED","160");
            if(Part=="lowmane")
            {
                LowmaneCensus();
                Debug.Log("PASS completed Lowmane census");
                EditorApplication.Exit(0);
                return;
            }
            if(Part=="pocketbill")
            {
                PocketbillProof();
                Debug.Log("PASS completed Pocketbill harvest");
                EditorApplication.Exit(0);
                return;
            }
            if(Part=="stitchcase")
            {
                StitchcaseProof();
                Debug.Log("PASS completed Stitchcase orbit");
                EditorApplication.Exit(0);
                return;
            }
            if(Part=="thatchcurl")
            {
                ThatchcurlProof();
                Debug.Log("PASS completed Thatchcurl survey");
                EditorApplication.Exit(0);
                return;
            }
            if(Part=="foldray")
            {
                FoldrayMeadows();
                Debug.Log("PASS completed Foldray meadows");
                EditorApplication.Exit(0);
                return;
            }
            if(Part=="ore-landings")
            {
                LandingSite.OreLandings();
                Debug.Log("PASS completed ore landings");
                EditorApplication.Exit(0);
                return;
            }
            if(Part=="obstacles")
            {
                Obstacles();
                Debug.Log("PASS completed Vesper animal crossings");
                EditorApplication.Exit(0);
                return;
            }
            if(Part=="landings")
            {
                Landings();
                Debug.Log("PASS completed landings");
                EditorApplication.Exit(0);
                return;
            }
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Application.runInBackground=true;
            SessionState.SetBool(Running,true);
            EditorApplication.EnterPlaymode();
        }

        // The same Tidewillow edge as Ecology's DistantHarvest. Run synchronously
        // so streaming cannot warm a second patch or advance a survey mid-sample.
        IEnumerator NutCost()
        {
            var field=game.weather.GetComponent<FloraField>();
            var plan=KeepnutPair.Plan;
            bool arrived=KeepnutPair.Arrived;
            int first=(int)Math.Floor(LifeClock.Year(0,0));
            uint seed=OceanWorld.Seed(0);
            try
            {
                KeepnutPair.Plan=PocketbillFood.Plan;
                KeepnutPair.Arrived=true;
                var watch=new System.Diagnostics.Stopwatch();
                foreach(int year in new[]{first,Enumerable.Range(first+1,128).First(y=>
                    Keepnut.Half(seed,y)!=Keepnut.Half(seed,first)),first+40})
                {
                    LifeAtlas.Forget();
                    if(PocketbillFood.Crop(field,-565,102,year)!=null)
                        throw new Exception("Pocketbill crop published before survey");
                    int slices=0;
                    double survey=0,longest=0;
                    int mature=0,full=0,lean=0,birds=0,buried=0;
                    double total=0,peak=0;
                    string worst="";
                    for(int z=102;z<=122;z++)
                    for(int x=-565;x<=-545;x++)
                    {
                        watch.Restart();
                        var crop=PocketbillFood.Crop(field,x,z,year);
                        while(crop==null)
                        {
                            if(++slices>20000) throw new Exception($"Survey stalled at {x},{z}");
                            watch.Restart();
                            LifeAtlas.Tick(-17748,3576,FaunaField.LandingSurveyMs);
                            double slice=watch.Elapsed.TotalMilliseconds;
                            survey+=slice;
                            longest=Math.Max(longest,slice);
                            watch.Restart();
                            crop=PocketbillFood.Crop(field,x,z,year);
                        }
                        double ms=watch.Elapsed.TotalMilliseconds;
                        total+=ms;
                        if(ms>peak) { peak=ms; worst=$"{x},{z}"; }
                        int roots=0;
                        for(int site=0;site<64;site++)
                            if(field.NutAge((x,z,site),year)>=2) roots++;
                        mature+=roots;
                        if(roots>=4) full++;
                        if(roots>=7) lean++;
                        int count=PocketbillFood.Birds(crop);
                        birds+=count;
                        buried+=crop.buried.Count;
                        if(count==0) continue;
                        double spacing=LifeClock.SeasonSeconds/(roots*Keepnut.Half(seed,year));
                        CheckTrips(crop);
                        Debug.Log($"PILOT Pocketbill {year} {x},{z} birds {count} roots {roots} meals {crop.eaten.Count} caches {crop.buried.Count} slot {spacing:F3}s");
                    }
                    Debug.Log($"PILOT Pocketbill year {year} survey {slices} slices total {survey:F2}ms peak {longest:F2}ms");
                    Debug.Log($"PILOT Pocketbill seed {seed} year {year} half {Keepnut.Half(seed,year)} 441 patches mature {mature} 4+ {full} 7+ {lean} birds {birds} buried {buried} NutCrop total {total:F2}ms peak {peak:F2}ms at {worst}");
                    if(mature==0 || birds==0 || buried==0)
                        throw new Exception($"Missing Tidewillow census on Vesper {ReliefMap.Revision} in {year}, mature {mature}, birds {birds}, stores {buried}");
                }
            }
            finally
            {
                KeepnutPair.Arrived=arrived;
                KeepnutPair.Plan=plan;
            }
            yield break;
        }

        // Reconstruct each carrier solely from the crop a late guest receives.
        static void CheckTrips(KeepnutCrop crop)
        {
            int birds=PocketbillFood.Birds(crop),meal=0,cache=0;
            var last=new KeepnutCrop.Trip[birds];
            var ready=new double[birds];
            while(meal<crop.eaten.Count || cache<crop.buried.Count)
            {
                bool store=cache<crop.buried.Count && (meal==crop.eaten.Count ||
                    crop.buried[cache].trip.when<crop.eaten[meal].when);
                int bird=PocketbillFood.Carrier(meal,store,birds);
                var trip=store?crop.buried[cache].trip:crop.eaten[meal++];
                if(ready[bird]!=0 && ready[bird]+PocketbillFood.Crossing(
                    PocketbillFood.Distance(last[bird].source,trip.source))>trip.when)
                    throw new Exception($"Pocketbill {bird} cannot reach {trip.source} at {trip.when}");
                last[bird]=trip;
                ready[bird]=trip.when+(store?PocketbillFood.Handling+2*PocketbillFood.Crossing(
                    PocketbillFood.Distance(trip.source,crop.buried[cache++].final)):PocketbillFood.Meal);
                if(ready[bird]>LifeClock.At(0,trip.year+LifeClock.Opening(LifeSeason.Hard)))
                    throw new Exception("Pocketbill still carrying at Hard");
            }
        }

        static void PocketbillProof()
        {
            OceanWorld.World=0;
            uint seed=OceanWorld.Seed(0);
            int full=Enumerable.Range(64,128).First(y=>Keepnut.Half(seed,y)==100);
            int lean=Enumerable.Range(64,128).First(y=>Keepnut.Half(seed,y)==50);
            var sites=Enumerable.Range(0,64).Select(i=>(-555,111,i)).ToArray();
            var roots=sites.Where(s=>s.Item3%8 is 2 or 5 && s.Item3/8 is 1 or 3 or 5 or 7).ToArray();
            var gaps=sites.Except(roots);
            KeepnutCrop Crop(int year,int count,int limit=int.MaxValue)
            {
                int n=0;
                return PocketbillFood.Reserve(year,roots.Take(count),gaps,t=>n++<limit);
            }
            foreach(var none in new[]{Crop(full,0),Crop(lean,6),Crop(full,8,319)})
                if(none.eaten.Count!=0 || none.buried.Count!=0 || roots.Sum(none.Taken)!=0)
                    throw new Exception("Unfunded Pocketbill");
            if(PocketbillFood.Cool(0,10) || PocketbillFood.Cool(.8f,25) || !PocketbillFood.Cool(.3f,15))
                throw new Exception("Pocketbill daylight or heat");
            var crop=Crop(full,8);
            var poor=Crop(lean,8);
            if(PocketbillFood.Birds(crop)!=2 || crop.eaten.Count!=480 || PocketbillFood.Birds(poor)!=1 ||
                poor.eaten.Count!=240 || Crop(full,8,320).eaten.Count!=0)
                throw new Exception("Pocketbill annual ration");
            CheckTrips(crop);
            CheckTrips(poor);
            var guest=PocketbillFood.Reserve(full,roots.Reverse(),sites.Reverse(),t=>true);
            if(!crop.eaten.SequenceEqual(guest.eaten) || !crop.buried.SequenceEqual(guest.buried) ||
                roots.Sum(crop.Taken)!=480+crop.buried.Count || roots.Any(r=>crop.Taken(r)>100) ||
                crop.buried.Select(c=>c.final).Distinct().Count()!=crop.buried.Count)
                throw new Exception("Pocketbill replay or duplicate debit");
            // A reachable crop can now have only a handful of caches.
            // Check both outcomes over several years of the same patch.
            int buried=0,missed=0;
            foreach(int year in Enumerable.Range(full,16))
            {
                var harvest=Crop(year,8);
                var forgotten=harvest.buried.Where(c=>double.IsPositiveInfinity(c.recovered)).Select(c=>c.final).ToArray();
                buried+=harvest.buried.Count;
                missed+=forgotten.Length;
                if(harvest.buried.Any(c=>!double.IsInfinity(c.recovered) && LifeClock.Season(0,c.recovered,out _)!=LifeSeason.Hard) ||
                    !harvest.Sprouts(year+1.05,s=>true).SequenceEqual(forgotten) || harvest.Sprouts(year+1.05,s=>false).Any())
                    throw new Exception("Pocketbill recovery or recruitment");
            }
            if(missed==0 || 2*missed>=buried) throw new Exception("Pocketbill cache balance");
            Debug.Log($"PILOT Pocketbill full {crop.eaten.Count} lean {poor.eaten.Count} buried over 16 years {buried} forgotten {missed}");
        }

        static void StitchcaseProof()
        {
            static bool Reach(double egg=.000846,double salt=.124658,double flow=.47108,
                double cold=4.66,bool connected=true,bool breakers=false) =>
                StitchcaseBed.Supports(
                    Pipereed.Site(0,2,true,.107f,10.03f,cold,flow,egg,breakers),
                    Pipereed.Site(0,2,true,.749f,10.03f,cold,flow,salt,breakers),
                    connected,egg,salt);
            static StitchcaseBed Bed(int clumps) => new(clumps,69604,-1045380);
            bool arrived=PipereedPair.Arrived;
            try
            {
                PipereedPair.Arrived=false;
                if(Reach() || Bed(30).Count!=0) throw new Exception("Pair disabled");
                PipereedPair.Arrived=true;
                if(Reach(.011) || Reach(salt:.251) || Reach(flow:0) || Reach(cold:0) ||
                   Reach(connected:false) || Reach(breakers:true) || Bed(0).Count!=0)
                    throw new Exception("Unsupported Stitchcase bed");
                if(!Reach() || !Reach(.01,.25) || Bed(1).Count!=100 || Bed(31).Count!=3000)
                    throw new Exception("Outlet control or litter capacity");
                var ranks=new HashSet<int>();
                for(int slot=2;slot<=5;slot++)
                for(int stem=0;stem<FaunaField.CasesPerRoot;stem++)
                {
                    int rank=FaunaField.CaseRank(slot,stem,600);
                    if(rank<0 || rank>=600 || !ranks.Add(rank)) throw new Exception("Duplicate or missing case");
                    var at=FaunaField.Crawl(slot,stem,1,0,1e9,out var a);
                    var guest=FaunaField.Crawl(slot,stem,1,0,1e9,out var b);
                    if(at!=guest || a.Id!=b.Id || a.Act!=b.Act || a.Phase!=b.Phase ||
                        Mathf.Abs(at.magnitude-.43f)>.00001f) throw new Exception("Late guest at a reed root");
                    double start=-(double)(a.Id%97);
                    var first=FaunaField.Crawl(slot,stem,1,0,start,out var moving);
                    var second=FaunaField.Crawl(slot,stem,1,0,start+StitchcaseMotion.Period,out _);
                    FaunaField.Crawl(slot,stem,1,0,start+7,out var sewing);
                    FaunaField.Crawl(slot,stem,1,0,start+16,out var feeding);
                    if(Mathf.Abs((second-first).magnitude-moving.Speed*StitchcaseMotion.Period)>.00001f ||
                        sewing.Act!=FaunaAct.Sew || feeding.Graze!=1) throw new Exception("Pull, sew or feed");
                }
                var host=Bed(30);
                double year=ReliefOutlet.Year;
                double Crossing(double from,double target)
                {
                    double lo=from,hi=from;
                    for(int i=0;i<600;i++)
                    {
                        hi+=year/512;
                        if(host.Phase(lo)<target && host.Phase(hi)>=target) break;
                        lo=hi;
                    }
                    if(lo==hi) throw new Exception($"No crossing of phase {target}");
                    for(int i=0;i<40;i++)
                    {
                        double mid=(lo+hi)/2;
                        if(host.Phase(mid)<target) lo=mid;
                        else hi=mid;
                    }
                    return hi;
                }
                double hatch=Crossing(0,.125),dusk=Crossing(hatch,.75),next=Crossing(dusk,.125);
                Debug.Log($"PILOT Stitchcase hatch {hatch/year:F6}, dusk {dusk/year:F6}, next hatch {next/year:F6}");
                long eaten=0;
                for(int i=0;i<512;i++)
                {
                    double t=hatch+(dusk-hatch)*i/511;
                    var state=host.At(t);
                    if(state!=Bed(30).At(t) || state.eatenMg<eaten ||
                       state.eatenMg+Pipereed.LitterMg(30,state.eatenMg)!=300000)
                        throw new Exception($"Stitchcase budget or late guest at {i}");
                    eaten=state.eatenMg;
                }
                if(host.At(hatch)!=(3000,0,0L) || host.At(dusk+30).empty!=0 || host.At(dusk+48).empty is <800 or >2200 ||
                   host.At(dusk+90)!=(0,3000,300000L) || eaten!=300000 ||
                   host.At(next-1)!=(0,3000,0L) || host.At(next)!=(3000,0,0L))
                    throw new Exception("Stitchcase hatch, emergence or renewal");
            }
            finally { PipereedPair.Arrived=arrived; }
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            if(Part=="nut-cost") ReliefMap.NewFlight=1;
            else if(Part is "host" or "guest") ReliefMap.NewFlight=Nuts ? 1 : 2;
            EditorApplication.playModeStateChanged+=state=>
            {
                if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running,false)) return;
                SessionState.EraseBool(Running);
                var check=new GameObject("Life tour").AddComponent<LifeTour>();
                DontDestroyOnLoad(check);
                Application.logMessageReceived+=check.Heard;
                check.StartCoroutine(check.Run());
            };
        }

        readonly HashSet<string> told=new();
        void Heard(string message,string stack,LogType type)
        {
            if(type is not (LogType.Exception or LogType.Assert or LogType.Error)) return;
            if(!told.Add(message)) return;
            faults++;
            Debug.Log($"PILOT ERROR while {doing}: {message}\n{stack}");
        }

        // ------------------------------------------------------------- hands

        void Send()
        {
            InputSystem.QueueStateEvent(keys,new KeyboardState(held.ToArray()));
            if(!ByPad)
            {
                var state=new MouseState { delta=game ? look/game.Settings.look : look, position=point };
                InputSystem.QueueStateEvent(mouse,click?state.WithButton(MouseButton.Left):state);
            }
            else
            {
                var state=new GamepadState { leftStick=left, rightStick=right, leftTrigger=l2, rightTrigger=r2 };
                foreach(var (b,g) in new[]{ (Btn.Cross,GamepadButton.South),(Btn.Circle,GamepadButton.East),(Btn.Square,GamepadButton.West),(Btn.Triangle,GamepadButton.North),
                    (Btn.L1,GamepadButton.LeftShoulder),(Btn.R1,GamepadButton.RightShoulder),(Btn.L3,GamepadButton.LeftStick),(Btn.R3,GamepadButton.RightStick),
                    (Btn.Up,GamepadButton.DpadUp),(Btn.Down,GamepadButton.DpadDown),(Btn.Left,GamepadButton.DpadLeft),(Btn.Right,GamepadButton.DpadRight),
                    (Btn.Options,GamepadButton.Start),(Btn.Touch,GamepadButton.Select) }) if(pressed.Contains(b)) state=state.WithButton(g);
                InputSystem.QueueStateEvent(pad,state);
            }
            InputSystem.Update();
            look=Vector2.zero;
        }

        object Step()
        {
            Send();
            view.Repaint();
            if(game && !game.Lost && !game.AtTitle) hottest=Mathf.Max(hottest,Heat);
            return null;
        }
        float Heat => Object.FindAnyObjectByType<EntryHeat>() is EntryHeat h ? h.Flux : 0;

        void Rest()
        {
            held.Clear();
            pressed.Clear();
            look=left=right=Vector2.zero;
            l2=r2=0;
            click=false;
        }

        IEnumerator Frames(int n) { for(int i=0;i<n;i++) yield return Step(); }
        IEnumerator Wait(float seconds) => Frames(Mathf.CeilToInt(seconds/Frame));

        void Press(Key key,Btn button,bool on)
        {
            if(!ByPad) { if(on) held.Add(key); else held.Remove(key); }
            else if(button==Btn.L2) l2=on?1:0;
            else if(button==Btn.R2) r2=on?1:0;
            else if(on) pressed.Add(button);
            else pressed.Remove(button);
        }

        IEnumerator Tap(Key key,Btn button,int frames=2)
        {
            // A button that wants to be held counts the time on the wall.
            double end=Time.realtimeSinceStartupAsDouble+(ByPad && frames>=30?1.1:0);
            Press(key,button,true);
            yield return Frames(frames);
            while(Time.realtimeSinceStartupAsDouble<end) yield return Step();
            Press(key,button,false);
            yield return Frames(2);
        }

        // Some keys have only a line in the controller's list.
        IEnumerator Listed(Key key,Act act)
        {
            if(!ByPad) { yield return Tap(key,Btn.None); yield break; }
            yield return Tap(Key.None,Btn.Down);
            int at=game.Hands.Lines.ToList().FindIndex(i => Hands.Rows[i].Act==act);
            if(!Note(at>=0,$"{act} is in the controller's list")) { yield return Tap(Key.None,Btn.Circle); yield break; }
            for(int i=0;i<at;i++) yield return Tap(Key.None,Btn.Down);
            yield return Tap(Key.None,Btn.Cross);
        }

        IEnumerator Click(Vector2 at)
        {
            if(ByPad) { game.Hands.Put(at); yield return Frames(3); yield return Tap(Key.None,Btn.Cross); yield break; }
            point=at;
            yield return Frames(3);
            click=true;
            yield return Frames(2);
            click=false;
            yield return Frames(3);
        }

        Vector2 Turn(Vector3 direction)
        {
            var level=Quaternion.Inverse(game.Feet.Facing(0));
            var current=Quaternion.LookRotation(level*game.eyes.transform.forward).eulerAngles;
            var wanted=Quaternion.LookRotation(level*direction).eulerAngles;
            return new(Mathf.DeltaAngle(current.y,wanted.y),Mathf.DeltaAngle(wanted.x,current.x));
        }
        static Vector2 Tilt(Vector2 error) => error.magnitude<.25f ? Vector2.zero : error.normalized*Mathf.Clamp(error.magnitude/16,.17f,1);

        IEnumerator Aim(Vector3 at)
        {
            for(int i=0;i<(ByPad?160:5);i++)
            {
                var error=Turn(at-game.eyes.transform.position);
                if(error.magnitude<.6f) break;
                if(ByPad) right=Tilt(error); else look=error;
                yield return Step();
            }
            right=Vector2.zero;
            yield return Frames(2);
        }

        IEnumerator Walk(float x,float z,float near=.12f)
        {
            Vector3 Course() => new(x-game.transform.position.x,0,z-game.transform.position.z);
            int budget=(int)(Course().magnitude/(1.1f*Frame))+(ByPad?260:110);
            while(Course().magnitude>near && --budget>0 && !game.Lost)
            {
                var error=Turn(Course()+Vector3.down*Course().magnitude*.15f);
                if(ByPad)
                {
                    right=Tilt(error);
                    left=Mathf.Abs(error.x)>14?Vector2.zero:new Vector2(0,Course().magnitude<.5f?.45f:1);
                }
                else { look=error; held.Add(Key.W); }
                yield return Step();
            }
            Rest();
            yield return Frames(2);
            Note(Course().magnitude<near+.2f,$"walks to {x:F1}, {z:F1}",true);
        }

        IEnumerator Until(Func<bool> done,float seconds,string what)
        {
            for(float t=0;t<seconds && !done();t+=Frame) yield return Step();
            Note(done(),what);
        }

        // Loading runs on the clock on the wall.
        IEnumerator Real(Func<bool> done,float seconds,string what)
        {
            double end=Time.realtimeSinceStartupAsDouble+seconds;
            while(!done() && Time.realtimeSinceStartupAsDouble<end) yield return Step();
            Must(done(),what);
        }

        IEnumerator Use(Vector3 at,string prompt)
        {
            yield return Aim(at);
            if(Note(game.Prompt.Contains(prompt) || game.Target?.Contains(prompt)==true,$"the hand finds '{prompt}'",true)) yield return Tap(Key.E,Btn.Square);
        }

        // ----------------------------------------------------------- records

        string State() => !game?"no game":$"at {game.transform.position:F2} look {game.eyes.transform.forward:F2} seat {game.Seat} prompt '{game.Prompt}' target '{game.Target}' message '{game.Message}' " +
            $"lost {game.Lost} paused {game.Paused} title {game.AtTitle} world {OceanWorld.World} engine {game.EngineOn} spool {game.EngineSpool:F2} hover {game.Hovering} orbit {game.InOrbit} altitude {game.Altitude:F0} speed {game.PilotSpeed:F0} climb {game.VerticalSpeed:F1} clear {game.Local.Clearance:F1} " +
            $"attitude {game.Rotation.eulerAngles:F1} gear {game.GearDown} legs {game.damage.LegsIntact} integrity {game.damage.Integrity:F0} afloat {game.Afloat} seated {game.Local.Seated} outside {game.Outside} air {game.AirRoom} {game.damage.Pressure:F0} suit {game.OnSuit} power {game.PowerPercent:F0} " +
            $"stairs {game.steps.HatchHint} {game.steps.Deployment:F2} hatch {game.HatchAperture:F2} ramp {game.CargoRamp?.Progress:F2} cell {game.Bay?.Door?.Aperture:F2} hold {game.Bay?.CargoDoor?.Aperture:F2} fall {game.Fall?.Active} walk {game.Walk?.State} recovery {game.Recovery:F1} " +
            $"route active {game.Route.Active} assist {game.Route.Assisting} wait {game.Route.Waiting} clear {game.Route.Clear} set {game.Route.DestinationSet}";

        bool Note(bool ok,string what,bool quiet=false)
        {
            if(ok) { if(!quiet) Debug.Log("PASS "+what); return true; }
            faults++;
            Debug.Log($"PILOT MISSED while {doing}: {what}. {State()}");
            return false;
        }
        void Must(bool ok,string what) { if(!ok) throw new InvalidOperationException(what+". "+State()); Debug.Log("PASS "+what); }
        void Say(string what) => Debug.Log("PILOT "+what);

        void SetView()
        {
            view=EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"),false,null,false);
            view.ShowTab();
            var sizes=Type.GetType("UnityEditor.GameViewSizes,UnityEditor");
            var instance=typeof(ScriptableSingleton<>).MakeGenericType(sizes).GetProperty("instance",Any|BindingFlags.Static|BindingFlags.FlattenHierarchy).GetValue(null);
            var group=sizes.GetProperty("currentGroup",Any).GetValue(instance);
            var labels=(string[])group.GetType().GetMethod("GetDisplayTexts",Any).Invoke(group,null);
            view.GetType().GetProperty("selectedSizeIndex",Any).SetValue(view,Array.FindIndex(labels,s=>s.Contains("1920x1080")));
        }

        IEnumerator Shot(string label,int settle=5)
        {
            for(double end=Time.realtimeSinceStartupAsDouble+900;ShaderUtil.anythingCompiling && Time.realtimeSinceStartupAsDouble<end;) yield return Step();
            yield return Frames(settle);
            var type=Type.GetType("UnityEditor.PlayModeView,UnityEditor");
            var target=(RenderTexture)type.GetField("m_TargetTexture",Any).GetValue(view);
            if(!target) { Say("no picture for "+label); yield break; }
            var copy=RenderTexture.GetTemporary(target.width,target.height,0,RenderTextureFormat.ARGB32);
            var prior=RenderTexture.active;
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(target,copy,new Vector2(1,-1),Vector2.up);
            else Graphics.Blit(target,copy);
            RenderTexture.active=copy;
            pixels.ReadPixels(new Rect(0,0,copy.width,copy.height),0,0);
            File.WriteAllBytes(Path.Combine(Output,$"{Part}-{++shots:00}-{label}.jpg"),pixels.EncodeToJPG(90));
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(copy);
            Destroy(pixels);
        }

        // One stage of the voyage. A fault ends the stage and not the run.
        IEnumerator Stage(string name,IEnumerator body)
        {
            doing=name;
            double began=Time.realtimeSinceStartupAsDouble;
            var stack=new Stack<IEnumerator>();
            stack.Push(body);
            while(stack.Count>0)
            {
                object next=null;
                try
                {
                    if(Time.realtimeSinceStartupAsDouble-began>2400) throw new TimeoutException("Ten minutes in one stage. "+State());
                    if(!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    next=stack.Peek().Current;
                }
                catch(Exception error)
                {
                    faults++;
                    Debug.Log($"PILOT STOPPED while {name}: {error.Message}\n{error.StackTrace}");
                    break;
                }
                if(next is IEnumerator inner) stack.Push(inner);
                else yield return next;
            }
            Rest();
            yield return Step();
            if(faults>0 && game) yield return Stand();
            Say($"stage {name} took {Time.realtimeSinceStartupAsDouble-began:F0} s, {faults} faults so far");
        }
        IEnumerator Stand() { if(game.Paused && !game.AtTitle) game.SetPaused(false); yield return Step(); }

        IEnumerator Run()
        {
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            keys=InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            mouse=InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            if(ByPad) { pad=InputSystem.AddDevice<Gamepad>(); pad.MakeCurrent(); }
            QualitySettings.vSyncCount=0;
            Time.captureDeltaTime=Frame;
            ShaderUtil.allowAsyncCompilation=false;
            SetView();
            yield return null;
            game=Object.FindAnyObjectByType<Expedition>();
            yield return Frames(20);
            if(Part is "host" or "guest") yield return Stage(Nuts?"Pocketbill harvest":"reed bed",CrewPair());
            else yield return Stage("menu",Begin());
            if(Part is "bare" or "both") yield return Stage("bare",Bare());
            if(Part=="nut-cost") yield return Stage("Pocketbill census",NutCost());
            if(Part=="town") yield return Stage("town",Town());
            if(Part=="walk") yield return Stage("walk",Plant());
            if(Part=="cold") yield return Stage("cold",Cold());
            if(Part is "tools" or "both") { yield return Stage("plant",Plant()); yield return Stage("town",Town()); }
            Say($"{faults} faults");
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }

        void Put(string name,object value) => typeof(Expedition).GetProperty(name,Any).SetValue(game,value);
        void Sit(Expedition.Station seat) => typeof(Expedition).GetMethod("SetStation",Any).Invoke(game,new object[]{seat});

        // PILOT_PART=crew. Connect before loading the survey, then sample the
        // same epochs on both machines so a frame of transport lag cannot mask a mismatch.
        IEnumerator CrewPair()
        {
            game.OpenTitle();
            yield return Real(()=>game.Crew!=null && game.AtTitle,60,"crew menu");
            var crew=game.Crew;
            bool host=Part=="host";
            string ready=Path.Combine(Meeting,"ready");
            crew.Shelf=Part+".";
            crew.OpenMenu();
            crew.Name=Part;
            crew.Address="127.0.0.1";
            if(host) crew.Host();
            else
            {
                yield return Real(()=>File.Exists(ready),180,"host ready");
                crew.Join();
            }
            yield return Real(()=>crew.Active && !game.AtTitle && crew.Me!=null,120,"connected");
            if(crew.MenuOpen) crew.CloseMenu();
            if(host && Nuts)
            {
                yield return Real(()=>!game.Boarding,180,"host landed");
                NutReport(true);
            }
            if(host) File.WriteAllText(ready,"");
            yield return Real(()=>crew.Pilots?.Length==2 && !game.Boarding,180,"two pilots");
            string peer=host?"guest":"host";
            File.WriteAllText(Path.Combine(Meeting,Part+".landed"),"");
            yield return Real(()=>File.Exists(Path.Combine(Meeting,peer+".landed")),180,"both ready to pause");
            game.enabled=false;
            OceanWorld.World=0;
            if(Nuts)
            {
                string nuts=NutReport(false);
                var saved=game.weather.GetComponent<FloraField>();
                saved.RestoreDamage(saved.CaptureDamage());
                Must(NutReport(false)==nuts,"same harvest and flock after restoring plants");
                Say(nuts.Split('\n')[0]);
                yield return CompareCrew(peer,nuts,"same harvest, meals, carriers and caches");
                yield break;
            }
            const double x=FloraField.ReedEast,z=FloraField.ReedNorth;
            game.Local.ManualEntry(x/OceanWorld.Radius,(z-10)/OceanWorld.Radius,4,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            for(int i=0;i<200;i++) { game.weather.Simulate(game,Frame); yield return Step(); }
            var plants=game.weather.GetComponent<FloraField>();
            var bed=new StitchcaseBed(6,x,z);
            double year=ReliefOutlet.Year,lo=year,hi=1.1*year;
            for(int i=0;i<50;i++)
            {
                double mid=(lo+hi)/2;
                if(bed.Phase(mid)<.75) lo=mid; else hi=mid;
            }
            var report=new System.Text.StringBuilder();
            foreach(double offset in new[]{-100d,20,48,110,500,.25*year})
            {
                BinarySystem.Reset(hi+offset);
                var roots=plants.ReedRoots(out var cases,out long litter);
                if(roots?.Count!=6 || cases.eatenMg+litter!=60000)
                    throw new Exception($"Reed survey revision {ReliefMap.Revision}, roots {roots?.Count}, litter {litter}");
                double seconds=StitchcaseBed.SinceDusk(plants.ReedPhase);
                int adults=0,empty=0;
                for(int slot=0;slot<roots.Count;slot++)
                {
                    var root=roots[slot];
                    report.Append($"{root.At:F6} {root.Turn:R} {root.Form} {root.Scale:R} ");
                    if(slot<2) continue;
                    for(int stem=0;stem<FaunaField.CasesPerRoot;stem++)
                    {
                        var id=FaunaField.CaseId(slot,stem);
                        if(!FaunaField.OnReed(root,stem,root.At,Quaternion.identity,id,out var life))
                            throw new Exception($"Missing floor {slot}/{stem}");
                        int rank=FaunaField.CaseRank(slot,stem,600);
                        float age=StitchcaseBed.Age(seconds,rank,600);
                        bool visible=life.Pose(age,out var shell,out var adult);
                        if(shell.Id!=id || visible && adult.Id!=id || (age>=life.Out)!=(rank<cases.empty))
                            throw new Exception($"Stage mismatch {slot}/{stem} at {seconds}");
                        if(visible) adults++;
                        if(age>=life.Out) empty++;
                        report.Append($"{id} {shell.Position:F5} {shell.Split:F5} {adult.Position:F5} ");
                    }
                }
                string line=$"{offset:F1}s {cases} litter {litter} visible adults {adults} empty {empty} eggs {StitchcaseBed.Eggs(plants.ReedPhase)}";
                Say(line);
                report.AppendLine(line);
                if(offset==48 && (empty is 0 or 28 || adults!=28) || offset==500 && (empty!=28 || adults!=0))
                    throw new Exception("Unexpected emergence");
            }
            yield return CompareCrew(peer,report.ToString(),"same roots, litter, cases and adults");
        }

        string NutReport(bool pick)
        {
            var plants=game.weather.GetComponent<FloraField>();
            int year=(int)LifeClock.Year(0,0)+1;
            var crop=plants.NutCrop(-545,116,year);
            CheckTrips(crop);
            int birds=PocketbillFood.Birds(crop);
            Must(birds==2 && crop.buried.Count>0,"funded Tidewillow flock");
            var trip=crop.buried[0].trip;
            var (x,z,site)=trip.source;
            uint seed=OceanWorld.Seed(0);
            var take=new CrewPlants.Change{kind=CrewPlants.Change.Nuts,seed=seed,x=x,z=z,site=site,time=year};
            BinarySystem.Reset(trip.when);
            int half=Keepnut.Half(seed,year);
            if(pick) Must(plants.Pick(take,out int count) && count==half,"host harvest before join");
            Must(plants.takes.ContainsKey(trip.source) && !plants.Pick(take,out _),"no repeat harvest");
            int left=half-crop.TakenBy(trip.source,trip.when);
            Must(Math.Abs(200*plants.CropLeft(x,z,site,year)-left)<.001,"one shared crop");
            var report=new System.Text.StringBuilder();
            report.AppendLine($"{birds} birds, {crop.eaten.Count} meals, {crop.buried.Count} stores, picked {half}, left {left}");
            for(int i=0;i<crop.eaten.Count;i++)
            {
                var meal=crop.eaten[i];
                report.AppendLine($"{PocketbillFood.Carrier(i,false,birds)} {meal.source} {meal.ordinal} {meal.when:R}");
            }
            foreach(var cache in crop.buried)
                report.AppendLine($"{cache.trip.source} {cache.trip.ordinal} {cache.trip.when:R} {cache.final} {cache.recovered:R}");
            return report.ToString();
        }

        IEnumerator CompareCrew(string peer,string report,string label)
        {
            string own=Path.Combine(Meeting,Part+".txt"),other=Path.Combine(Meeting,peer+".txt");
            File.WriteAllText(own+".tmp",report);
            File.Move(own+".tmp",own);
            yield return Real(()=>File.Exists(other),120,"peer survey");
            Must(File.ReadAllText(other)==report,label);
        }

        IEnumerator Begin()
        {
            game.OpenTitle();
            yield return Real(() => !TitleView.Current || TitleView.Current.Shown>=1,60,"the menu is up");
            yield return Frames(20);
            yield return Tap(Key.Enter,Btn.None);
            yield return Real(() => { if(!game) game=Object.FindAnyObjectByType<Expedition>(); return game && game.Crew!=null && !game.AtTitle && !game.Boarding && !game.Paused; },400,"the world opens");
            yield return Frames(30);
        }

        static string C(FormattableString s) => FormattableString.Invariant(s);

        // A level clearing where the star stands at this height, morning or evening.
        bool Clearing(int world,float sine,bool evening,out LandingSite site)
        {
            var light=SolarSystem.AtWorld(world,BinarySystem.Time).PlanetDirection;
            var pole=new Vector3((float)BinarySystem.Pole.x,(float)BinarySystem.Pole.y,(float)BinarySystem.Pole.z);
            var side=Vector3.Cross(pole,light).normalized*(evening?1:-1);
            var up=light*sine-side*Mathf.Sqrt(1-sine*sine);
            double r=OceanWorld.RadiusOf(world),east=Math.Asin(up.x)*r,north=Math.Atan2(up.z,up.y)*r;
            for(int i=0;i<40000;i++)
            {
                double range=40+i*(1+.01*i),turn=i*2.39996323;
                int x=(int)Math.Round((east+Math.Cos(turn)*range)/4)*4,z=(int)Math.Round((north+Math.Sin(turn)*range)/4)*4;
                float h=OceanWorld.IntactHeight(world,x,z,0);
                if(h<4 || h>40) continue;
                if(LandingSite.Survey(world,x,z,h,out site,out _)) return true;
            }
            site=default;
            return false;
        }

        IEnumerator Settle(LandingSite site)
        {
            game.InOrbitOff();
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            yield return Frames(90);
        }

        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        void Face(float yaw,float pitch) { typeof(Expedition).GetField("yaw",Hidden).SetValue(game,yaw); typeof(Expedition).GetField("pitch",Hidden).SetValue(game,pitch); }

        // Stand on the ground at a place in metres from the ship, east and north.
        Vector3 Stand(float x,float z)
        {
            var inverse=Quaternion.Inverse(game.Rotation);
            var at=inverse*new Vector3(x,0,z);
            Physics.SyncTransforms();
            foreach(var hit in Physics.RaycastAll(at+inverse*Vector3.up*60,inverse*Vector3.down,140,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(GroundBed.Terrain(hit.collider)) at=hit.point;
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false; game.transform.position=at+Vector3.up*.05f; motor.enabled=true;
            return at;
        }
        void LookAt(Vector3 at)
        {
            var d=Quaternion.LookRotation(at-game.eyes.transform.position).eulerAngles;
            Face(d.y,Mathf.DeltaAngle(0,d.x));
        }

        IEnumerator Afoot(LandingSite site)
        {
            game.enabled=true;
            if(game.EngineOn) game.IsolateDrive();
            Sit(Expedition.Station.Walking);
            yield return Settle(site);
        }

        // Build 0293 (10d5d60c2), three 21 by 21 squares of Lumen per seed.
        // Pin the old beds and FeedB coordinates as well as family and seat counts.
        static void LowmaneCensus()
        {
            ReliefMap.Use(ReliefMap.NewFlight);
            OceanWorld.World=2;
            Check(1282841323,47,"5730233e38508a26c7a2b0bc534d83bb23c8a85dd1bf5c811e04e3a9cda13cfa");
            Check(17,0,"e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
            Check(83,22,"cadceb8599909a5da66edacc7621cc1dfb626ef087aa77aea5c877e326299b67");

            void Check(uint seed,int families,string expected)
            {
                OceanWorld.SetPreviewSeed(2,seed);
                var rows=new List<string>();
                int seats=0;
                foreach(uint centre in new uint[]{463751136,3668717792,1322541024})
                for(int x=-10;x<=10;x++)
                for(int z=-10;z<=10;z++)
                {
                    uint deme=(uint)(LifeAtlas.DemeOf(centre)+128*x+524288*z);
                    LifeAtlas.Survey(deme);
                    foreach(var h in LifeAtlas.Herds(deme))
                    {
                        if(h.species!=FaunaKinds.Lowmane) continue;
                        var bed=h.summer.sites[HerdHome.Bed];
                        var second=h.summer.sites[HerdHome.FeedB];
                        seats+=h.seats;
                        rows.Add(FormattableString.Invariant($"{h.key} {h.seats} {bed.East:R} {bed.North:R} {second.East:R} {second.North:R}"));
                    }
                }
                using var sha=System.Security.Cryptography.SHA256.Create();
                var bytes=System.Text.Encoding.UTF8.GetBytes(string.Join("\n",rows));
                string actual=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
                if(rows.Count!=families || seats!=10*families || actual!=expected)
                    throw new Exception($"Lowmane seed {seed} expected {families} families of ten, got {rows.Count} with {seats} seats, census {actual}\n{string.Join("\n",rows)}");
                Debug.Log($"PASS Lowmane seed {seed} matched 0293 with {rows.Count} families and {seats} seats");
            }
        }

        static void FoldrayMeadows()
        {
            ReliefMap.Use(ReliefMap.NewFlight);
            OceanWorld.World=0;
            const int side=FloraField.RaySide,reach=400;
            int near=0,total=0;
            foreach(uint seed in new uint[]{LandingSite.First,1,2,3,4,5,6,7})
            {
                OceanWorld.SetPreviewSeed(0,seed is >=5 and <=7 ? seed : (uint?)null);
                var site=LandingSite.Find(seed);
                int x=(int)Math.Floor(site.East/side),z=(int)Math.Floor(site.North/side);
                int[] sizes=new int[7];
                var occupied=new HashSet<(int,int)>();
                bool pair=false;
                double best=double.PositiveInfinity;
                for(int i=x-reach/side;i<=x+reach/side;i++)
                for(int j=z-reach/side;j<=z+reach/side;j++)
                {
                    double dx=(i+.5)*side-site.East,dz=(j+.5)*side-site.North;
                    double distance=Math.Sqrt(dx*dx+dz*dz);
                    if(distance>reach) continue;
                    var home=FloraField.FoldrayMeadow(i,j);
                    if(home.roots==0) continue;
                    sizes[home.size]++;
                    if(home.size==0) continue;
                    if(home.size<2 || home.size*40>home.roots*6 || home!=FloraField.FoldrayMeadow(i,j))
                        throw new Exception($"Invalid Foldray family at {i},{j}");
                    occupied.Add((i,j));
                    if(!pair && (occupied.Contains((i-1,j)) || occupied.Contains((i,j-1))))
                    {
                        pair=true;
                        Debug.Log($"PILOT Foldray neighbours at {home.east},{home.north} toward {(occupied.Contains((i-1,j))?"west":"south")}, size {home.size}");
                    }
                    best=Math.Min(best,distance);
                }
                if(best<=reach) near++;
                total++;
                Debug.Log($"PILOT Foldray terrain {OceanWorld.Seed(0)} landing {seed} meadows {sizes.Sum()} sizes 0..6 {string.Join(",",sizes)} nearest {best:F1} m");
            }
            if(near<=total/2) throw new Exception($"Only {near}/{total} landings within {reach} m of Foldrays");
        }

        // Cross each obstacle from clear ground to clear ground. The ship is
        // at the origin of the same relative frame used by FaunaField.
        static void Obstacles()
        {
            ReliefMap.Use(ReliefMap.NewFlight);
            OceanWorld.World=0;
            var landing=LandingSite.Find(1);
            double x=landing.East+90,z=landing.North+40;
            float turf=OceanWorld.Height(x,z);
            GroundLedger.Apply(0,new GroundChange(GroundKind.Dig,x,turf-.5f,z,default,1.5f),true);
            if(OceanWorld.Height(x,z)>turf-.5f) throw new Exception("No open pit");
            var home=new HomeSite { Id=1,Anchor=new HomeAnchor { East=x,North=z+16,Level=turf } };
            ushort floor=HomeShape.Key(HomeShape.First,HomeShape.First,HomeShape.Ground,HomeShape.Floor);
            ushort wall=HomeShape.Key(HomeShape.First,HomeShape.First,HomeShape.Ground,HomeShape.West);
            home.Parts[floor]=new HomePart(floor,HomeKind.FieldFloor);
            home.Parts[wall]=new HomePart(wall,HomeKind.FieldWall);
            home.Fittings[1]=new HomeFitting { Id=1,Kind=HomeKind.Furnace,Mount=HomeMount.Ground,Z=320 };
            home.Survey();
            Homes.Ledger=new HomeLedger();
            ((List<HomeSite>)Homes.Ledger.Sites).Add(home);
            foreach(int kind in new[]{FaunaKinds.Reedhart,FaunaKinds.Ferndiver,FaunaKinds.Frostback,
                FaunaKinds.Riftstalker,FaunaKinds.Ledgehorn,FaunaKinds.Stonepip,FaunaKinds.Pocketbill,
                FaunaKinds.Thimbleback,FaunaKinds.Stitchcase})
            {
                var body=FaunaBuild.All[kind];
                float size=kind==FaunaKinds.Stonepip?.25f:body.Size;
                bool Cross(int row)
                {
                    var start=new Vector3(-12,-1,row+16);
                    if(kind is FaunaKinds.Pocketbill or FaunaKinds.Thimbleback or FaunaKinds.Ledgehorn)
                        return FaunaField.ClearRun(x-12,z+row,new Vector2(24,0),size,start);
                    for(int i=1;i<=120;i++)
                    {
                        var from=start+Vector3.right*((i-1)*.2f);
                        var to=start+Vector3.right*(i*.2f);
                        if(FaunaField.SiteBlocked(x+to.x,z+row,size,to,from.sqrMagnitude,from)) return false;
                    }
                    return true;
                }
                if(Cross(-16) || Cross(0) || Cross(16) || Cross(32) || !Cross(48))
                    throw new Exception("Unexpected crossing for "+body.Name);
                Debug.Log($"PASS {body.Name} stopped at Swift, pit, wall and furnace, clear alongside");
            }
        }

        // New landings on Vesper beside a herd, and a crew that finds its old one again.
        static void Landings()
        {
            ReliefMap.Use(ReliefMap.NewFlight);
            OceanWorld.World=0;
            const int Seeds=40;
            var squares=new Dictionary<uint,int>();
            int near=0,later=0;
            for(uint seed=1;seed<=Seeds;seed++)
            {
                var watch=System.Diagnostics.Stopwatch.StartNew();
                var site=LandingSite.Find(seed);
                double took=watch.Elapsed.TotalSeconds;
                LifeAtlas.Tick(site.East,site.North,float.PositiveInfinity);
                float Herd(double now,out string who)
                {
                    float best=9999;
                    who="none";
                    for(int i=-1;i<=1;i++) for(int j=-1;j<=1;j++)
                        foreach(var h in LifeAtlas.Herds(LifeAtlas.DemeAt(site.East+i*LifeAtlas.Breadth,site.North+j*LifeAtlas.Breadth)))
                        {
                            if(h.species is FaunaKinds.Ferndiver or FaunaKinds.Riftstalker || !LifeScript.Where(h,now,out var plan)) continue;
                            double x=plan.East-site.East,z=LifeLand.Nearest(plan.North,site.North)-site.North;
                            float far=(float)Math.Sqrt(x*x+z*z);
                            if(far<best) (best,who)=(far,FaunaBuild.All[h.species].Name+" of "+h.seats);
                        }
                    return best;
                }
                float at=Herd(1.3,out string name),soon=Herd(600,out _);
                uint deme=LifeAtlas.DemeAt(site.East,site.North);
                squares[deme]=squares.GetValueOrDefault(deme)+1;
                if(at<=400) near++;
                if(soon<=400) later++;
                Debug.Log(FormattableString.Invariant($"PASS LANDING seed {seed} at {site.East:F0} {site.North:F0} herd {at:F0} m, after ten minutes {soon:F0} m, {name}, {took:F2} s"));
                if(seed%8!=0) continue;
                var port=new Mooring { World=0,East=site.East,North=site.North,Deck=site.Deck,Pose=site.Pose };
                var again=LandingSite.ForCrew(seed+1000,0,port);
                if(again.East!=site.East || again.North!=site.North || again.Deck!=site.Deck) throw new Exception($"The crew of seed {seed} lost its landing");
            }
            Debug.Log($"PASS LANDINGS in {squares.Count} squares, at most {squares.Values.Max()} in one: {near} of {Seeds} with a herd within 400 m, {later} after ten minutes");
            if(near<=Seeds/2) throw new Exception("Most landings have no herd");
            if(squares.Values.Max()>Seeds/2) throw new Exception("Most landings are in one place");
        }

        static void ThatchcurlProof()
        {
            OceanWorld.World=2;
            bool cold=false,dry=false,found=false;
            int families=0;
            for(int j=0;j<256;j++) for(int i=0;i<256;i++)
            {
                int x=1322+i-128,z=13980+j-128;
                if(!HearthRange.Find(x,z,out var site)) continue;
                families++;
                if(site.Thatchcurls(-1,0)!=0 || site.Thatchcurls(4,0)!=0)
                    throw new Exception("Living heap or bud admitted");
                for(int slot=0;slot<4;slot++)
                {
                    if(!site.Relic(slot,out var p)) continue;
                    double east=site.East+p.x,north=site.North+p.z;
                    float ground=site.Height+p.y;
                    var bed=Habitat.Sample(east,north,ground,Vector3.up);
                    int count=site.Thatchcurls(slot,0);
                    string where=$"cell {x},{z} slot {slot} E {east} N {north} mean {bed.Zone.Celsius:F2} C moisture {bed.Moisture:F3}";
                    if(bed.Zone.Celsius<6 || bed.Moisture<.55f)
                    {
                        if(count!=0) throw new Exception("Unsuitable ring occupied "+where);
                        if(!cold && bed.Zone.Celsius<6 && bed.Moisture>.56f)
                        {
                            Debug.Log("PASS cold refused "+where);
                            cold=true;
                        }
                        if(!dry && bed.Zone.Celsius>=6 && bed.Moisture<.55f)
                        {
                            Debug.Log("PASS dry refused "+where);
                            dry=true;
                        }
                    }
                    else if(!found && count>0)
                    {
                        if(count>3 || !HearthRange.Find(x,z,out var again) || again.Thatchcurls(slot,0)!=count)
                            throw new Exception("Population or repeat failed "+where);
                        Debug.Log($"PASS {count} Thatchcurl at epoch 0, local hour {site.Hour(0):F2}, {where}");
                        found=true;
                    }
                    if(cold && dry && found)
                    {
                        Debug.Log($"PASS living hearths and buds refused in {families} families");
                        return;
                    }
                }
            }
            throw new Exception($"Survey incomplete in {families} families, cold {cold}, dry {dry}, occupied {found}");
        }

        // Repeat on a fresh bank as a joining pilot would. This writes
        // only to memory, never to a journey or the live ground journal.
        void HearthProof()
        {
            int world=OceanWorld.World;
            OceanWorld.World=2;
            try
            {
                if(!Note(HearthRange.Find(1322,13980,out var a),"Lumen hearth in the Duskmantle belt",true)) return;
                if(!Note(HearthRange.Find(1322,13980,out var b),"Same bank found twice",true)) return;
                var roof=new HearthShell(a);
                var second=new HearthShell(b);
                bool match=a.Seed==b.Seed && a.East==b.East && a.North==b.North && a.Height==b.Height;
                bool clear=true, doors=true;
                int loads=0;
                for(int i=0;i<8;i++) for(float at=0;at<a.Length(i);at+=.5f)
                {
                    var p=a.Trail(i,at);
                    match&=p==b.Trail(i,at);
                    clear&=a.Height+p.y>1.79f;
                }
                for(int minute=0;minute<308*60;minute++)
                {
                    uint found=0;
                    float hour=minute/60f;
                    for(int i=0;i<8;i++)
                    {
                        if(!a.Keeper(i,minute*60,hour,4,out _,out var pose,out _,out int id)) continue;
                        if((found&(1u<<id))!=0 || a.Plug(i,hour)>.0001f) doors=false;
                        found|=1u<<id;
                        if(pose==KeeperPose.Carry) loads++;
                    }
                }
                Note(clear && doors && loads>0,"Dry trails and unique shifts under open plugs over 308 h");
                // Two observers arrive at different points in the same eclipse.
                if(HearthRange.Find(-883,9842,out var bank) && HearthRange.Find(-883,9842,out var late))
                {
                    var sun=SolarSystem.Surface(2,bank.East/OceanWorld.Radius,bank.North/OceanWorld.Radius,bank.Height,100000);
                    Note(sun.Direction.y>0 && sun.Visibility==0 &&
                        bank.Keeper(1,99533,bank.Hour(99533),8,out float before,out var carry,out _,out int worker) &&
                        bank.Keeper(1,99600,bank.Hour(99600),8,out float stop,out var held,out _,out int same) &&
                        late.Keeper(1,101550,late.Hour(101550),8,out float still,out var joined,out _,out int guest) &&
                        bank.Keeper(1,101630,bank.Hour(101630),8,out float after,out var back,out _,out int resumed) &&
                        worker==same && same==guest && guest==resumed && before>stop && stop==still && still>after &&
                        carry==KeeperPose.Carry && held==KeeperPose.Hold && joined==held && back==carry,
                        "A returning keeper sits through totality with its load and resumes the same trip");
                }
                else Note(false,"Eclipse bank in the Duskmantle belt");
                int[] limits={30000,2000,200};
                for(int i=0;i<3;i++)
                {
                    var mesh=roof.Body(i);
                    var repeat=second.Body(i);
                    match&=mesh.vertices.SequenceEqual(repeat.vertices) && mesh.triangles.SequenceEqual(repeat.triangles);
                    Note(mesh.GetIndexCount(0)/3<=limits[i],$"Hearth LOD {i}: {mesh.GetIndexCount(0)/3} triangles");
                    Object.Destroy(mesh);
                    Object.Destroy(repeat);
                }
                Note(match,"Second survey reproduces terrain, trails, vents and thatch");
                var entries=new List<GroundRecord>();
                var wound=new HearthWound();
                entries.Add(new GroundRecord(2,new GroundChange(GroundKind.Dig,a.East+1,a.Height,a.North,default,.25f,100)));
                wound.Read(a,roof,entries);
                Note(wound.Burst(100)==1 && wound.Burst(200)==0 && wound.Mending(150) &&
                    wound.Hole(150)>0 && wound.Hole(1900)==0,"A small hole vents first and closes within half an hour");
                entries.Add(new GroundRecord(2,new GroundChange(GroundKind.Dig,a.East,a.Height,a.North,default,4,2200)));
                wound.Read(a,roof,entries);
                using var bytes=new MemoryStream();
                var output=new BinaryWriter(bytes);
                foreach(var row in entries) row.Write(output);
                output.Flush();
                bytes.Position=0;
                using var input=new BinaryReader(bytes);
                var peer=new List<GroundRecord>();
                var marks=new int[OceanWorld.WorldCount];
                while(bytes.Position<bytes.Length && GroundRecord.Read(input,marks,out var entry)) peer.Add(entry);
                var replay=new HearthWound();
                replay.Read(b,second,peer);
                Note(peer.Count==2 && replay.At==wound.At && replay.Heat(2200)==1 &&
                    replay.Heat(2200+216000)==.5f && replay.Heat(2200+432000)==0,
                    "Crew terrain bytes replay five days of cooling");
            }
            finally { OceanWorld.World=world; }
        }

        IEnumerator Bare()
        {
            HearthProof();
            Note(PlantLine.Mantle(-7)==0 && PlantLine.Mantle(-3)==1 && PlantLine.Mantle(15)==1 &&
                PlantLine.Mantle(18)==0 && Mathf.Abs(PlantLine.Mantle(-5)-.5f)<.001f,
                "Duskmantle follows the mean climate at both limits of its range");
            for(int variant=0;variant<3;variant++)
            {
                var line=FloraLineage.For(2,3,variant);
                var plant=FloraEcology.At(in line,54,.8f,.75f,.5f);
                Note(line.SpeciesName=="Duskmantle" && plant.Role==FloraRole.PeatFormer && plant.Forage==0,
                    $"Lumen form {variant} is peat-forming moss");
            }
            foreach(int w in new[]{1,2,3,0})
            foreach(var (name,sine,evening) in new[]{("noon",.9f,false),("low",.13f,true)})
            for(int k=0;k<(w==0?1:2);k++)
            {
                OceanWorld.World=w;
                if(!Note(Clearing(w,sine-.03f*k,evening^(k==1),out var site),$"ground on {OceanWorld.Name(w)} at {name}",true)) continue;
                yield return Afoot(site);
                yield return Wait(2);
                Stand(26,18);
                float sun=Mathf.Atan2(game.Sun.Direction.x,game.Sun.Direction.z)*Mathf.Rad2Deg;
                var place=Habitat.Sample(site.East,site.North,site.Deck,Vector3.up);
                var flora=game.weather.GetComponent<FloraField>();
                if(w!=0)
                {
                    Note(game.Fauna.Count==0 && game.Fauna.Rendered==0 && game.Fauna.Colonies.Count==0 &&
                        !(game.Marine?.Count>0),$"{OceanWorld.Name(w)} is free of Vesper animals");
                    Note(Enumerable.Range(0,5).All(i=>(w==2 && i is 0 or 1 or 2 or 3) || flora.Count(i)==0),
                        $"{OceanWorld.Name(w)} has no foreign vegetation");
                }
                Say(C($"{OceanWorld.Name(w)} {name} {k}: zone {place.Zone.Celsius:F1} now {game.Elements.Open:F1} biome {place.BiomeName} grass {place.Grass:F2} fertile {place.Fertile:F2} rain {game.weather.LocalAir.Rain:F2} severity {game.weather.LocalAir.Severity:F2} plants {(flora.Foraging?Enumerable.Range(0,5).Sum(i=>flora.Count(i)):-1)} animals {game.Fauna.Count} fish {game.Marine?.Count} towns {game.Fauna.Colonies.Count}"));
                Face(sun+70,3); yield return Shot($"{OceanWorld.Name(w)}-{name}-{k}-side",40);
                if(k==0) { Face(sun+200,14); yield return Shot($"{OceanWorld.Name(w)}-{name}-{k}-back",20); }
            }
            foreach(int w in new[]{1,2,3})
            {
                OceanWorld.World=w;
                var sun=SolarSystem.AtWorld(w,BinarySystem.Time).PlanetDirection;
                var up=(sun+new Vector3(.5f,.6f,-.3f)).normalized;
                Sit(Expedition.Station.Helm);
                game.Local.ManualEntry(Math.Asin(up.x),Math.Atan2(up.z,up.y),600000,Vector3.zero);
                Put("Path",game.Local.Exit()); Put("InOrbit",true);
                game.StopTurn(Quaternion.Euler(48,40,0));
                if(!game.Exterior) yield return Tap(Key.V,Btn.None);
                yield return Shot($"{OceanWorld.Name(w)}-orbit",60);
                yield return Tap(Key.V,Btn.None);
            }
        }

        // Vesper from the green to the white: the same kind of ground, colder each time.
        IEnumerator Cold()
        {
            BinarySystem.Reset(20000);
            OceanWorld.World=0;
            var light=SolarSystem.AtWorld(0,BinarySystem.Time).PlanetDirection;
            double r=OceanWorld.RadiusOf(0);
            foreach(float aim in new[]{9f,5.5f,3f,.5f,-2f,-5f,-10f,-18f})
            {
                LandingSite best=default;
                for(int turn=0;turn<6 && !best.Valid;turn++)
                {
                    var up=(light+new Vector3(turn%2==0?.25f*turn:-.25f*turn,.05f*turn,.35f)).normalized;
                    double east=Math.Asin(up.x)*r,north=Math.Atan2(up.z,up.y)*r;
                    for(int i=0;i<30000;i++)
                    {
                        double range=40+i*(1.5+.012*i),a=i*2.39996323;
                        int x=(int)Math.Round((east+Math.Cos(a)*range)/4)*4,z=(int)Math.Round((north+Math.Sin(a)*range)/4)*4;
                        float y=OceanWorld.IntactHeight(0,x,z,0);
                        if(y<3 || y>45) continue;
                        var p=OceanWorld.PointOn(0,x/r,z/r);
                        var zone=WorldClimate.Zone(0,x/r,z/r,y);
                        if(Mathf.Abs(PlantLine.Warmth(0,in zone,p)-aim)>.7f) continue;
                        var h=Habitat.Sample(x,z,y,Vector3.up);
                        if(h.Fertile<.5f || h.Region.Woodland<.35f || !LandingSite.Survey(0,x,z,y,out var site,out _)) continue;
                        best=site;
                        break;
                    }
                }
                if(!Note(best.Valid,$"ground at warmth {aim}",true)) continue;
                yield return Afoot(best);
                yield return Wait(3);
                Stand(26,18);
                yield return Wait(1);
                var flora=game.weather.GetComponent<FloraField>();
                var place=Habitat.Sample(best.East,best.North,best.Deck,Vector3.up);
                var day=WorldClimate.DayAt(0,best.Latitude,best.Longitude,best.Deck,BinarySystem.Time);
                Say(C($"cold {aim}: mean {place.Zone.Celsius:F1} now {day.Now:F1} low {day.Low:F1} high {day.High:F1} frost {place.Zone.Frost:F2} grass {place.Grass:F2} of {place.Fertile:F2}, trees {flora.Count(0)} ferns {flora.Count(1)} broad {flora.Count(2)} sedge {flora.Count(3)} fungi {flora.Count(4)}, animals {game.Fauna.Count} at E {best.East:F0} N {best.North:F0}"));
                float sun=Mathf.Atan2(game.Sun.Direction.x,game.Sun.Direction.z)*Mathf.Rad2Deg;
                string label=aim.ToString("F0",System.Globalization.CultureInfo.InvariantCulture).Replace("-","minus");
                Face(sun+75,4); yield return Shot("warm-"+label+"-a",40);
                Face(sun+190,8); yield return Shot("warm-"+label+"-b",20);
            }
            foreach(var (name,height,tilt) in new[]{("low",6000f,30f),("high",60000f,42f),("orbit",600000f,48f)})
            foreach(float cold in new[]{.0f,.55f})
            {
                var up=(light+new Vector3(cold+.2f,.1f,.3f)).normalized;
                Sit(Expedition.Station.Helm);
                game.Local.ManualEntry(Math.Asin(up.x),Math.Atan2(up.z,up.y),height,Vector3.zero);
                Put("Path",game.Local.Exit()); Put("InOrbit",true);
                game.StopTurn(Quaternion.Euler(tilt,90,0));
                if(!game.Exterior) yield return Tap(Key.V,Btn.None);
                yield return Shot($"above-{name}-{(cold>0?"cold":"mild")}",60);
                yield return Tap(Key.V,Btn.None);
            }
        }

        // Where many wet lantern mats must stand, in daylight on Vesper.
        bool Hollow(float sine,out LandingSite site,out double e,out double n)
        {
            e=n=0;
            for(int tries=0;tries<60;tries++)
            {
                if(!Clearing(0,sine-.006f*tries,tries%2==1,out site)) continue;
                for(int k=0;k<500;k++)
                {
                    double r=20+k*.12,a=k*2.39996323;
                    (e,n)=(site.East+r*Math.Cos(a),site.North+r*Math.Sin(a));
                    int good=0;
                    for(int i=-2;i<=2;i++) for(int j=-2;j<=2;j++)
                    {
                        double x=e+i*1.4,z=n+j*1.4;
                        float y=OceanWorld.IntactHeight(x,z);
                        if(y<1.5f || OceanWorld.IntactHeight(x,z)-OceanWorld.Waterline(x,z)<.5f) continue;
                        var h=Habitat.Sample(x,z,y,Vector3.up);
                        if(h.Suitable(2) && h.Variety==2 && h.Abundance(2)>.55f && h.Abundance(0)<.5f) good++;
                    }
                    if(good>=22) return true;
                }
            }
            site=default;
            return false;
        }

        IEnumerator Plant()
        {
            BinarySystem.Reset(20000);
            OceanWorld.World=0;
            if(!Note(Hollow(.55f,out var site,out double e,out double n),"a wet hollow")) yield break;
            yield return Afoot(site);
            var flora=game.weather.GetComponent<FloraField>();
            yield return Wait(4);
            float X=(float)(e-site.East),Z=(float)(n-site.North);
            Stand(X-1.6f,Z-1.6f);
            var target=Quaternion.Inverse(game.Rotation)*new Vector3(X,0,Z);
            LookAt(new Vector3(target.x,game.transform.position.y+.1f,target.z));
            // Its own landing shook the ground. Wait until all stand again.
            yield return Wait(90);
            LookAt(new Vector3(target.x,game.transform.position.y+.1f,target.z));
            Say(C($"hollow {X:F1},{Z:F1}: plants {flora.Count(2)} openings {flora.Openings} closed {flora.Closed} sun {game.Sun.Direction.y:F2}"));
            yield return Shot("plant-up",10);
            double w=game.Latitude*OceanWorld.Radius+X,v=game.SurfaceAngle*OceanWorld.Radius+Z;
            // The nearest of them, seen from its edge.
            float px=0,pz=0,near=99;
            for(int i=-40;i<=40;i++) for(int j=-40;j<=40;j++)
                if(flora.Opening(w+i*.1,v+j*.1,out _,out _) && i*i+j*j<near*near) { near=Mathf.Sqrt(i*i+j*j); (px,pz)=(i*.1f,j*.1f); }
            Note(near<99,"an opening is found by its place");
            IEnumerator Close(string label)
            {
                Stand(X+px-.75f,Z+pz-.55f);
                for(int k=0;k<4;k++) { yield return Step(); LookAt(new Vector3(target.x+px,game.transform.position.y+.03f,target.z+pz)); }
                yield return Shot(label,3);
            }
            yield return Close("plant-up-close");
            var mouths=typeof(FloraField).GetMethod("Mouths",Hidden);
            var arguments=new object[]{game.Rotation*game.eyes.transform.position,Quaternion.Inverse(game.Rotation),game.EcologyTime};
            var watch=System.Diagnostics.Stopwatch.StartNew(); for(int i=0;i<200;i++) mouths.Invoke(flora,arguments);
            Say(C($"mouths and lids cost {watch.Elapsed.TotalMilliseconds/200:F3} ms for {flora.Openings}"));
            Stand(X-1.6f,Z-1.6f); yield return Frames(3); LookAt(new Vector3(target.x,game.transform.position.y+.1f,target.z)); yield return Frames(3);
            // Somebody comes on foot, with the keys and nothing else.
            Stand(X-7,Z-7); yield return Wait(75);
            LookAt(new Vector3(target.x,game.transform.position.y+.1f,target.z));
            yield return Shot("walk-far",5);
            for(int i=0;i<150;i++)
            {
                var on=new Vector3(target.x-game.transform.position.x,0,target.z-game.transform.position.z);
                if(on.magnitude<2.4f) break;
                look=Turn(on+Vector3.down*on.magnitude*.25f);
                held.Add(Key.W);
                if(i%22==21) yield return Shot($"walk-{i/22}",0); else yield return Step();
            }
            Rest();
            yield return Shot("walk-there",24);
            // Every opening on that side of the ship, whether the eye sees it or not.
            (int all,int gone) Round(float from,float to)
            {
                var feet=game.Rotation*game.transform.position;
                var met=new HashSet<(int,int)>();
                int all=0,gone=0;
                for(float a=-to;a<=to;a+=.12f) for(float b=-to;b<=to;b+=.12f)
                {
                    float d=Mathf.Sqrt(a*a+b*b);
                    if(d<from || d>to || !flora.Opening(game.Latitude*OceanWorld.Radius+feet.x+a,game.SurfaceAngle*OceanWorld.Radius+feet.z+b,out _,out bool closed)) continue;
                    var cell=(Mathf.RoundToInt(a/.3f),Mathf.RoundToInt(b/.3f));
                    if(met.Contains(cell) || met.Contains((cell.Item1-1,cell.Item2)) || met.Contains((cell.Item1,cell.Item2-1)) || met.Contains((cell.Item1-1,cell.Item2-1))) continue;
                    met.Add(cell);
                    all++;
                    if(closed) gone++;
                }
                return (all,gone);
            }
            var here=Round(0,2.4f); var there=Round(5,8);
            Say($"within 2.4 m of the feet {here.gone} of {here.all} are gone, from 5 to 8 m {there.gone} of {there.all}");
            Note(here.all==0 || here.gone>=.7f*here.all,"mats at the feet have hidden");
            if(Part=="walk")
            {
                LookAt(game.transform.position+game.eyes.transform.forward*1.1f); yield return Shot("walk-feet",3);
                Say($"light {game.Sun.Direction.y:F2}");
                yield break;
            }
            Say(C($"walked up: openings {flora.Openings} closed {flora.Closed}, {new Vector2(target.x-game.transform.position.x,target.z-game.transform.position.z).magnitude:F1} m off"));
            yield return Wait(80);
            Tremor.Feel(w,v,5);
            for(int i=0;i<8;i++) { yield return Shot($"plant-sinks-{i}",0); yield return Frames(3); }
            yield return Wait(2);
            Say(C($"after a step: openings {flora.Openings} closed {flora.Closed}"));
            Note(flora.Closed>0,"lids are shut after a step");
            yield return Shot("plant-down",0);
            yield return Close("plant-lid-close");
            yield return Wait(40); yield return Shot("plant-rises",0);
            yield return Wait(60); yield return Shot("plant-back",0);
            Say(C($"later: openings {flora.Openings} closed {flora.Closed}"));
            // Dusk by the clock.
            var clock=SunClock.At(w,v,2,BinarySystem.Time);
            Say(C($"sun sets in {clock.UntilSet(BinarySystem.Time)/3600:F2} h, rises in {clock.UntilRise(BinarySystem.Time)/3600:F2} h, light {clock.Light/3600:F1} of {clock.Length/3600:F1} h"));
            double set=BinarySystem.Time+clock.UntilSet(BinarySystem.Time);
            Stand(X-1.6f,Z-1.6f);
            foreach(var (name,at) in new[]{("dusk-40min",-2400.0),("dusk-20min",-1200.0),("dusk-0",0.0)})
            {
                BinarySystem.Reset(set+at);
                yield return Wait(3);
                LookAt(new Vector3(target.x,game.transform.position.y+.1f,target.z));
                Say(C($"{name}: closed {flora.Closed} of {flora.Openings}, sun {game.Sun.Direction.y:F3}"));
                yield return Shot("plant-"+name,10);
            }
            BinarySystem.Reset(20000);
        }

        IEnumerator Town()
        {
            BinarySystem.Reset(20000);
            OceanWorld.World=0;
            // On turf, where a town would settle by itself.
            LandingSite site=default;
            for(int k=0;k<60 && !(site.Valid && Habitat.Sample(site.East,site.North,site.Deck,Vector3.up) is { Turf:>.95f } h && h.Abundance(0)<.2f);k++) Clearing(0,.6f-.008f*k,k%2==0,out site);
            if(!Note(site.Valid,"ground for a town")) yield break;
            yield return Afoot(site);
            game.Fauna.Colonies.Clear();
            var s=new LifeSite{East=site.East+52,North=site.North+52,Kind=LifeStation.Den,Species=FaunaKinds.Stonepip};
            game.Fauna.Colonies.Settle(s);
            yield return Until(() => game.Fauna.Colonies.Count>0,40,"the town is found");
            if(game.Fauna.Colonies.Count==0) yield break;
            var town=game.Fauna.Colonies[0];
            int Down() { int n=0; for(int i=0;i<town.pips;i++) if(town.pip[i].sink>.9f) n++; return n; }
            // The hole with the most animals about it.
            int door=0;
            Vector3 See(float back)
            {
                var h=town.hole[door];
                var c=new Vector2((float)(town.east-site.East),(float)(town.north-site.North));
                var g=Stand(c.x+h.x-back,c.y+h.y-back);
                var to=Quaternion.Inverse(game.Rotation)*new Vector3(c.x+h.x,0,c.y+h.y);
                return new Vector3(to.x,g.y+.15f,to.z);
            }
            var set=BinarySystem.Time+town.sun.UntilSet(BinarySystem.Time);
            foreach(var (name,at) in new[]{("day",-9000.0),("dusk-25min",-1500.0),("dusk-5min",-300.0),("night",1500.0),("dawn",0.0)})
            {
                BinarySystem.Reset(name=="dawn"?set+town.sun.Length-town.sun.Light+900:set+at);
                // Far enough that nobody is afraid.
                Stand(-20,-20);
                yield return Wait(35);
                int down=Down(),stopped=Enumerable.Range(0,town.holes).Count(h=>ColonyField.Stopped(town,h,LifeClock.Now)>.5f);
                Say(C($"town {name}: {down} of {town.pips} below, {stopped} of {town.holes} holes stopped, sun {game.Sun.Direction.y:F3}"));
                var aim=See(1.5f); yield return Frames(3); LookAt(aim); yield return Shot("town-"+name,2);
                // Near turf needs a second to stream in after such a jump.
                yield return Shot("town-"+name+"-later",60);
                Say(C($"sedge {game.weather.GetComponent<FloraField>().Count(3)} broad {game.weather.GetComponent<FloraField>().Count(2)}"));
            }
            BinarySystem.Reset(set-9000);
            Stand(-20,-20); yield return Wait(150);
            int before=Down();
            Tremor.Feel(town.east,town.north,4,true);
            yield return Wait(5);
            Say(C($"digging: below {before} before, {Down()} after, afraid {town.ground}"));
            Note(town.ground && Down()>before && Down()>=.8f*town.pips,"digging sends the town down");
            // And a real hole through one of the mouths.
            double he=town.east+town.hole[0].x,hn=town.north+town.hole[0].y;
            Note(game.Fauna.Colonies.Opening(he,hn,out _),"a mouth is found by its place");
            GroundLedger.Submit(new GroundChange(GroundKind.Dig,he,OceanWorld.Height(he,hn)-.1,hn,new Unity.Mathematics.float3(0,-.3f,0),.8f));
            yield return Wait(8);
            Say(C($"dug one mouth away: lost {town.lost.Count(l=>l)}, disturbed {GroundLedger.Disturbed(he,hn)}"));
            Note(town.lost[0],"the mouth that was dug away is gone");
            door=0; var pit=See(2.2f); yield return Frames(3); LookAt(pit); yield return Shot("town-dug",10);
        }
    }

    static class LifeTourTools
    {
        internal static void InOrbitOff(this Expedition game)
        {
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
            game.Route.LeaveOrbit();
        }
    }
}
#endif
