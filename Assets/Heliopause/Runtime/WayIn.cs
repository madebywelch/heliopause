using System;
#if ENABLE_MONO && !UNITY_EDITOR
using System.Reflection;
using System.Threading.Tasks;
#endif
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Heliopause
{
    // One way out of the menu: which flight, and what has to be finished before
    // the player may see it. It outlives a change of scene. Every part counts
    // real work, so a part that waits also stands still on the screen.
    [AutoStaticsCleanup]
    internal sealed partial class WayIn
    {
#if ENABLE_MONO && !UNITY_EDITOR
        // Mono compiles a method the first time it runs, up to 20 ms in the
        // frame of a first step, dig or build. Compile the whole game while the
        // title and the loading screen are up. A worker only lists the methods:
        // compiling can run static initializers, which belong on the main thread.
        static Task<RuntimeMethodHandle[]> code;
        static int compiled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ListCode()
        {
            const BindingFlags flags=BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.Static|
                BindingFlags.Public|BindingFlags.NonPublic;
            bool windows=Application.platform==RuntimePlatform.WindowsPlayer;
            compiled=0;
            code=Task.Run(()=>
            {
                var first=new System.Collections.Generic.List<RuntimeMethodHandle>();
                var rest=new System.Collections.Generic.List<RuntimeMethodHandle>(20000);
                foreach(var type in typeof(WayIn).Assembly.GetTypes())
                {
                    if(type.ContainsGenericParameters) continue;
                    // A quick Windows start may only reach part of the list.
                    // Keep walk, dig and placement together ahead of the rest.
                    var found=windows && (type==typeof(Footing) || type==typeof(Footfalls) ||
                        type==typeof(GravityMotor) || type==typeof(SoilMotor) ||
                        type==typeof(GroundTool) || type==typeof(GroundJudge) || type==typeof(GroundStream) ||
                        type==typeof(MoverRig) || type==typeof(HeldTools) ||
                        type==typeof(HomeBuild) || type==typeof(HomeAim)) ? first : rest;
                    foreach(var method in type.GetMethods(flags))
                        if(!method.ContainsGenericParameters && !method.IsAbstract) found.Add(method.MethodHandle);
                    foreach(var maker in type.GetConstructors(flags))
                        if(!maker.IsStatic) found.Add(maker.MethodHandle);
                }
                if(first.Count==0) return rest.ToArray();
                first.AddRange(rest);
                return first.ToArray();
            });
        }

        internal static void CompileUntil(double end)
        {
            if(code==null || !code.IsCompleted || Time.realtimeSinceStartupAsDouble>=end) return;
            try
            {
                var methods=code.Result;
                while(compiled<methods.Length && Time.realtimeSinceStartupAsDouble<end) methods[compiled++].GetFunctionPointer();
                if(compiled<methods.Length) return;
                Debug.Log(FormattableString.Invariant($"Compiled {compiled} methods by {Time.realtimeSinceStartup:F1} s"));
            }
            catch(Exception error) { Debug.LogWarning($"The rest of the code will compile on first use: {error}"); }
            code=null;
        }
#else
        internal static void CompileUntil(double end) { }
#endif

        internal enum Step { Flight, Ship, Ground, Plants, Animals, Shaders, Sounds, Sky, Cabin }

        internal sealed class Part
        {
            public readonly Step Step;
            public readonly string Name;
            public float Progress {get;private set;}
            public bool Done {get;private set;}
            // Seconds after the click when the work began and ended.
            public float Began {get;private set;}=-1;
            public float Ended {get;private set;}

            internal Part(Step step,string name) => (Step,Name)=(step,name);

            // More work can turn up on the way, as when a patch brings a new
            // plant. The bar then waits and never runs back.
            internal bool Count(float done,float all,bool finished,float now)
            {
                if(Done) return false;
                float before=Progress;
                Progress=finished ? 1 : Mathf.Max(Progress,Mathf.Min(.99f,done/Mathf.Max(1,all)));
                if(Began<0 && (Progress>0 || finished)) Began=now;
                if(finished) (Done,Ended)=(true,now);
                return finished || Progress>before;
            }

            // A change of scene or of place can undo what was finished.
            internal void Reopen()
            {
                if(Done) (Done,Progress)=(false,0);
            }
        }

        // Seconds without any progress before the player is told. Frames count
        // for a tenth at most, or one long shader would use them up.
        const float Patience=45;
        // What the next scene continues.
        internal static WayIn Carried;

        internal readonly Expedition.Departure Flight;
        internal readonly ShipType Ship;
        internal readonly uint Seed;
        internal readonly Part[] Parts;
        internal Expedition Owner;
        internal AsyncOperation Load;
        // Recordings that the next scene wants again. Nothing else holds them while
        // the scenes change, and reading them back takes half a second.
        internal AudioClip[] Recordings;
        // A player who looks at another window meanwhile finds the flight ready.
        readonly bool background=Application.runInBackground;
        // The session has begun behind the screen, and how long ago.
        internal bool Left, MoveLanding, BoardingParked;

        // After the first flight Hurry also queues the full graphics survey.
        // Leave that to the idle menu and pauses while changing parked ships.
        internal void PrepareShaders()
        {
            if(!BoardingParked || !Pipelines.Ready) Pipelines.Hurry();
        }

        internal float AboardAt {get;private set;}=-1;
        internal bool Aboard
        {
            get => AboardAt>=0;
            set => AboardAt=value ? Now : -1;
        }
        internal (bool aboard,int built,bool missing,(int,int,int,int,int,bool) voices)? LastSounds;
        internal float PendingSince=-1;
        internal (HomeSite site,Vector3 feet)? Floor;
        internal float Settling, Resting;
        internal int Frames, Steady;
        // What a frame takes here, so that a pause stands out on any machine.
        internal float Pace=1/60f;
        internal string Fault {get;private set;}
        internal float Limit=Patience;
        readonly double start=Time.realtimeSinceStartupAsDouble;
        float idle;

        internal float Now => (float)(Time.realtimeSinceStartupAsDouble-start);
        internal Part this[Step step] => Array.Find(Parts,part=>part.Step==step);

        internal WayIn(Expedition.Departure flight,ShipType ship,uint seed,bool scene)
        {
            (Flight,Ship,Seed)=(flight,ship,seed);
            var parts=new System.Collections.Generic.List<Part>(9)
            {
                new(Step.Flight,flight switch
                {
                    Expedition.Departure.Resume=>"Reading your flight",
                    Expedition.Departure.Crew=>"Joining your crew",
                    _=>"Choosing a landing"
                })
            };
            if(scene) parts.Add(new(Step.Ship,"Bringing "+ship.Name));
            foreach(var (step,name) in new[]{(Step.Ground,"Shaping the ground"),(Step.Plants,"Growing the plants"),
                (Step.Animals,"Settling the animals"),(Step.Shaders,"Preparing shaders"),(Step.Sounds,"Loading sounds"),
                (Step.Sky,"Filling the sky"),(Step.Cabin,"Waking the ship")}) parts.Add(new(step,name));
            Parts=parts.ToArray();
        }

        internal bool Finished(Step until)
        {
            foreach(var part in Parts) if(part.Step<until && !part.Done) return false;
            return true;
        }
        internal bool Complete => Array.TrueForAll(Parts,part=>part.Done);

        internal void Count(Step step,float done,float all,bool finished)
        {
            if(this[step]?.Count(done,all,finished,Now)==true) idle=0;
        }

        // False once nothing has moved for too long.
        internal bool Wait(float dt) => (idle+=Mathf.Min(dt,.1f))<Limit;

        // What was under way, for a message.
        internal string Doing
        {
            get
            {
                foreach(var part in Parts) if(!part.Done) return char.ToLowerInvariant(part.Name[0])+part.Name[1..];
                return "starting the flight";
            }
        }

        internal string Stalled
        {
            get
            {
                foreach(var part in Parts) if(!part.Done) return part.Name+" did not finish.";
                return "The flight did not start.";
            }
        }

        internal void Fail(string message) => Fault??=message;
        internal void Close() => Application.runInBackground=background;

        internal string Report()
        {
            var text=new System.Text.StringBuilder();
            foreach(var part in Parts)
                text.Append(FormattableString.Invariant($"{(text.Length>0?", ":"")}{part.Name} {part.Began:F2} to {part.Ended:F2}"));
            return FormattableString.Invariant($"Ready after {Now:F2} s. {text}");
        }

        // What still has to happen, for a test that has waited long enough.
        internal string Open()
        {
            var text=new System.Text.StringBuilder(Fault ?? FormattableString.Invariant($"After {Now:F1} s"));
            foreach(var part in Parts) if(!part.Done) text.Append(FormattableString.Invariant($", {part.Name} {part.Progress:P0}"));
            return text.Append(FormattableString.Invariant($", aboard {Aboard}, frames {Frames}, steady {Steady}, rested {Resting:F1}")).ToString();
        }
    }

    // What turned up beside the player after the screen lifted. The checks
    // expect nothing here for as long as the player stays near the ship.
    [AutoStaticsCleanup]
    internal static partial class Latecomers
    {
        internal static int Tiles, Plants, Meshes;
        internal static void Clear() => Tiles=Plants=Meshes=0;
    }

    public sealed partial class Expedition
    {
        WayIn way;
        RobotModel rehearsal, retiredRobot;
        CameraResponse iris;
        HelmetMirror dome;

        void EndRobotRehearsal()
        {
            if(rehearsal==null) return;
            // A mirror can still submit the resident drawer's previous batches
            // in LateUpdate. Hide the robot for a frame before freeing its
            // hose meshes and lamp materials.
            rehearsal.Visible(false);
            retiredRobot=rehearsal;
            rehearsal=null;
        }

        // The player has asked for a flight and does not see it yet.
        public bool Boarding => way!=null;
        internal WayIn Way => way;

        // Menu clicks and Enter share these paths. Automated launches start at
        // once instead.
        public void RequestNew() => Depart(Departure.Solo,Fleet.Starter,siteSeed);
        public void RequestJourney() => Depart(Departure.Settle,Fleet.Starter,JourneySeed());
        public void RequestContinue()
        {
            if(Journey.Available) Depart(Departure.Resume,Journey.SavedShip,Journey.Seed);
        }

        void Depart(Departure flight,ShipType ship,uint seed)
        {
            if(!AtTitle || Boarding || nextSite.HasValue || Crew.Connecting || Crew.MenuOpen) return;
            JourneyError=null;
            // Only another scene can hold another ship or a second session.
            bool scene=ship!=Fleet.Active || spent || TerrainFor(flight)!=ReliefMap.Revision;
            bool move=false;
            if(flight==Departure.Settle)
            {
                if(!scene && (atPort || siteSeed!=seed))
                {
                    if(Application.platform==RuntimePlatform.WindowsPlayer) move=true;
                    else MoveSite(seed);
                }
            }
            else if(flight==Departure.Solo && (atPort || seed==LandingSite.First))
            {
                seed=FreshSeed();
                if(!scene) MoveSite(seed);
            }
            else if(flight==Departure.Resume && !atPort && !scene) StandAtPort();
            Embark(new WayIn(flight,ship,seed,scene){ MoveLanding=move },scene);
        }

        void Embark(WayIn next,bool scene)
        {
            way=next;
            way.Owner=this;
            Application.runInBackground=true;
            if(view) view.Present(way);
            // Everything else that was read behind the menu makes room.
            try
            {
                ShipPack.Ahead.Keep(scene ? way.Ship : null);
                if(!scene) return;
                // A scene that waits for its turn holds up every later request, so ask
                // for the ship's files first.
                if(way.Ship.Model!=null) ShipPack.Ahead.Fetch(way.Ship,0);
                way.Recordings=Resources.FindObjectsOfTypeAll<AudioClip>();
                way.Load=SceneManager.LoadSceneAsync(gameObject.scene.buildIndex);
                if(way.Load==null) throw new InvalidOperationException("The flight scene could not be requested.");
                way.Load.allowSceneActivation=false;
                Order(way.Flight,way.Ship,way.Seed);
                WayIn.Carried=way;
            }
            catch(Exception error)
            {
                Debug.LogException(error);
                way.Fail("The ship could not be loaded.");
            }
        }

        internal bool TestFlight { get; private set; }
        internal bool CanTestShip => CanChangeShip && !Crew.Active;
        bool CanChangeShip => !AtTitle && !Boarding && !nextSite.HasValue && !Lost &&
            !Route.Active && Crew is { Connecting:false, Visiting:false, MenuOpen:false };

        internal bool TestShip(ShipType ship)
        {
            if(!CanTestShip || ship?.Model==null || ShipType.Find(ship.Id)!=ship) return false;
            if(!TestFlight && !Journey.ParkForTest(this))
            {
                Notify("Could not save this flight. Test ship cancelled.",5);
                return false;
            }
            ChangeShip(Departure.Test,ship,LandingSite.First);
            return true;
        }

        void BoardParked()
        {
            if(Crew.Active)
            {
                foreach(var pilot in Crew.Pilots)
                    if(pilot!=Crew.Me && pilot.Aboard==Crew.LocalPeer)
                    {
                        Notify("A guest is aboard. Wait for them to leave before changing ships.");
                        return;
                    }
                if(!Crew.IsHost) { Notify("Only the host can change ships."); return; }
            }
            if(!CanChangeShip || TestFlight) { Notify("Wait until your journey resumes."); return; }
            if(!FreightLanded) { Notify("Land on dry ground before changing ships."); return; }
            if(EngineOn || EngineSpool>0) { Notify("Stop the engines before changing ships."); return; }
            if(Full || Home.Carried!=null) { Notify("Put down what you are carrying first."); return; }
            if(Home.Fed(FreightPeer)!=null) { Notify("Unplug the ship from home first."); return; }
            var ship=Crew.AtParkedDoor(new Ray(eyes.transform.position,eyes.transform.forward),ReachFor(Use.Parked));
            if(ship==null) { Notify("Move closer to the ship door."); return; }
            bool nearby=Journey.PlacedPair(this,ship);
            foreach(var site in Home.Ledger.Sites)
            {
                var home=site.Anchor;
                if(!site.Standing && site.Pads.Count==0 || home.World!=ship.Port.World || !Home.ShipNear(FreightPeer,home.World,home.East,home.North) ||
                    FreightRoute.Offset(home.World,home.East/OceanWorld.Radius,home.North/OceanWorld.Radius,
                        ship.Port.East,ship.Port.North).magnitude>HomeLedger.Hose) continue;
                nearby=true;
                break;
            }
            if(nearby)
            {
                if(Crew.Active)
                {
                    if(!Crew.BoardParked(ship)) Notify("Could not save both ships. Still flying "+Hull.Name+".");
                    return;
                }
                if(!Journey.Board(this,ship)) { Notify("Could not save both ships. Still flying "+Hull.Name+"."); return; }
                ChangeShip(Departure.Resume,Journey.SavedShip,Journey.Seed);
                return;
            }
            Notify($"Park both ships within {HomeLedger.Hose:0} m of home.");
        }

        internal bool ReturnFromTest()
        {
            if(!TestFlight || !CanTestShip) return false;
            if(Journey.Available) ChangeShip(Departure.Resume,Journey.SavedShip,Journey.Seed);
            else
            {
                Order(Departure.Title,Fleet.Starter,LandingSite.First);
                SceneManager.LoadScene(gameObject.scene.buildIndex);
            }
            return true;
        }

        void ChangeShip(Departure flight,ShipType ship,uint seed)
        {
            SetPointer(true);
            view=TitleView.Open(ship);
            eyes.enabled=false;
            AudioListener.pause=true;
            if(view) view.Volume=Settings.volume;
            Embark(new WayIn(flight,ship,seed,true){ BoardingParked=flight==Departure.Resume && !TestFlight },true);
        }

        // A lost ship comes back where it last stood safely.
        void ReturnFromLoss()
        {
            if(TestFlight)
            {
                ChangeShip(Departure.Test,Hull,LandingSite.First);
                return;
            }
            var ship=Journey.Available ? Journey.SavedShip : null;
            if(ship==null || Crew.Active || !(view=TitleView.Open(ship)))
            {
                SceneManager.LoadScene(gameObject.scene.buildIndex);
                return;
            }
            Journey.ComeAshore();
            eyes.enabled=false;
            AudioListener.pause=true;
            view.Volume=Settings.volume;
            Embark(new WayIn(Departure.Resume,ship,Journey.Seed,true),true);
        }

        // The scene has changed on the way.
        void Adopt(WayIn carried)
        {
            way=carried;
            way.Owner=this;
            way.Load=null;
            way.Count(WayIn.Step.Ship,1,1,true);
            if(way.Flight==Departure.Resume && !atPort && !StandAtPort()) way.Fail("Your saved flight could not be restored.");
        }

        // The requested scene still opens, but only its menu should start.
        internal static void CancelDeparture()
        {
            WayIn.Carried=null;
            nextDeparture=Departure.Title;
        }

        // Escape, or the way back after something failed.
        internal void LeaveWay()
        {
            if(!Boarding) return;
            EndRobotRehearsal();
            var left=way;
            left.Close();
            if(view) view.Back();
            if(left.Load!=null)
            {
                // A requested scene cannot be called off. Open its menu instead,
                // and keep still until it is there.
                CancelDeparture();
                left.Load.allowSceneActivation=left.Left=true;
                return;
            }
            way=null;
            TestFlight=false;
            if(!left.Aboard && AtTitle) return;
            if(left.Flight==Departure.Crew) Crew.Dispose();
            // The session behind the screen is over before it was seen or saved.
            if(!AtTitle) OpenTitle();
            spent=true;
        }

        bool AdvanceWay()
        {
            retiredRobot?.Dispose();
            retiredRobot=null;
            if(way==null) return false;
            if(way.Fault!=null) EndRobotRehearsal();
            if(way.Left) return true;
            float dt=Mathf.Min(.1f,Time.unscaledDeltaTime);
            bool cut=view && view.Cutting;
            var k=Hands;
            bool back=k.Down(Act.Menu) || way.Fault!=null && k.Down(Act.Enter);
            if(back && !cut) LeaveWay();
            if(back && !cut || way.Fault!=null) return true;
            try
            {
                if(way.Load!=null) Travel();
                else if(!way.Aboard) Prepare(dt);
                else Settle(dt,cut);
            }
            catch(Exception error)
            {
                Debug.LogException(error);
                way?.Fail("Something went wrong while "+way.Doing+".");
            }
            if(way!=null && !cut && !way.Wait(dt)) way.Fail(way.Stalled);
            return true;
        }

        void Travel()
        {
            way.PrepareShaders();
            CountShaders();
            bool packed=way.Ship.Model==null || ShipPack.Ahead.Fetch(way.Ship,Time.realtimeSinceStartupAsDouble+.009);
            way.Count(WayIn.Step.Ship,way.Load.progress+ShipPack.Ahead.Progress,2,false);
            // The menu leaves first. The change itself is one long frame.
            if(packed && way.Load.progress>=.9f && (!view || view.Listed)) way.Load.allowSceneActivation=true;
        }

        void Prepare(float dt)
        {
            // Let Windows present the loading list before any site work.
            // A replacement landing gets a frame of its own.
            if(Application.platform==RuntimePlatform.WindowsPlayer && view && !view.Listed) return;
            if(way.MoveLanding)
            {
                MoveSite(way.Seed);
                way.MoveLanding=false;
                return;
            }
            bool shadersWereReady=Pipelines.Ready;
            PrepareSite(dt);
            way.Count(WayIn.Step.Flight,1,1,true);
            CountSite();
            CountShaders();
            CountSounds();
            if(sounds && sounds.Prepared) way.Recordings=null;
            // The rest needs the session itself. It begins out of sight, and the
            // old save stays until the player sees the new flight.
            if(!way.Finished(WayIn.Step.Sounds) || sounds && !sounds.Prepared || view && !(view.Listed && view.Silent)) return;
            // Keep the last cold shader job out of the first draw.
            if(!shadersWereReady && Pipelines.Cold) return;
            eyes.enabled=true;
            // Give the render thread two covered frames with the full view.
            if(way.Frames++<2) return;
            way.Frames=0;
            if(view) view.Mute();
            way.Aboard=true;
            BeginSession();
            if(way.Flight==Departure.Resume && !Journey.PrepareResume(this))
            {
                JourneyError="Could not restore the last flight";
                way.Fail("Your saved flight could not be restored.");
            }
        }

        void CountSite()
        {
            way.Count(WayIn.Step.Ground,ground.ready,ground.all,GroundLaid);
            var grown=Plants.Raised;
            way.Count(WayIn.Step.Plants,grown.ready*(float)ground.ready/Mathf.Max(1,ground.all),grown.all,GroundLaid && quiet>=4);
            var rigs=Fauna.Rigs;
            way.Count(WayIn.Step.Animals,patches+rigs.ready,Patches+rigs.all,patches>=Patches && Fauna.Rigged);
        }

        // The recordings outside are chosen by the world once the session is live.
        void CountSounds()
        {
            double start=Time.realtimeSinceStartupAsDouble;
            var voices=weather.Voices;
            double ms=(Time.realtimeSinceStartupAsDouble-start)*1000;
            int built=sounds ? sounds.Built : VesselAudio.Groups;
            bool complete=way.Aboard && built==VesselAudio.Groups && voices.ready==voices.all;
            way.Count(WayIn.Step.Sounds,built+voices.ready,VesselAudio.Groups+voices.all,complete);
            // The first poll aboard may itself be a long frame. Only count
            // time from an observed pending request, never from the click.
            var state=(way.Aboard,built,missing:weather.Surroundings==null,voices);
            if(way.LastSounds==state && ms<10) return;
            way.LastSounds=state;
            float now=way.Now;
            if(way.Aboard && !state.missing && voices.ready<voices.all && way.PendingSince<0) way.PendingSince=now;
            float pending=way.PendingSince<0 ? 0 : now-way.PendingSince;
            if(voices.ready==voices.all) way.PendingSince=-1;
            int loaded=voices.ready-voices.failed-voices.refused;
            int unloaded=voices.all-voices.ready-voices.loading;
            Debug.Log(FormattableString.Invariant($"Audio poll at {start:F3} s took {ms:F2} ms, {now:F3} s after click, aboard at {way.AboardAt:F3}, groups {built}, missing soundscape {state.missing}, slots {voices.all}, loaded {loaded}, failed {voices.failed}, refused {voices.refused}, loading {voices.loading}, unloaded {unloaded}, disabled {voices.disabled}, pending aboard {pending:F3} s"));
        }

        public string Waiting => way==null ? "nothing" : way.Open()+$", ground {ground}, plants {Plants.Raised}, growing {Plants.Growing}, quiet {quiet}, patches {patches}, sky {weather.Sky}";

        void CountShaders() => way.Count(WayIn.Step.Shaders,Pipelines.Progress,1,Pipelines.Ready);

        void StandAtHome(HomeSite site,Vector3 feet)
        {
            Home.Locate(site,out var at,out var turn);
            var place=at+turn*feet;
            if(place!=transform.position) Feet.Stay(place);
        }

        // The flight runs behind the screen, without its pilot, until its image
        // is the one that the player will go on seeing.
        void Settle(float dt,bool cut)
        {
            if(CrewInput(null) && !Boarding) return;
            // A crew comes straight from the title and never passes Prepare, so
            // the required shaders may still be missing. Once they are there, no
            // more: a survey job can stall the first visible frame.
            if(!Pipelines.Ready)
            {
                Pipelines.Hurry();
                way.Settling=0;
            }
            if(Lost) throw new InvalidOperationException("The ship was lost before the pilot arrived.");
            way.Settling+=dt;
            way.Frames++;
            WayIn.CompileUntil(Time.realtimeSinceStartupAsDouble+.012);
            // Unpack the tracks and synthesize the four loops on separate
            // covered frames. Neither belongs on the first robot placement.
            if(way.Frames==1) RobotKit.Load();
            if(way.Frames==2) RobotSound.Prepare();
            // Look round once, so that nothing behind the player is new to the GPU.
            const int turn=4;
            bool turning=way.Frames<=turn && !cut;
            // Spread the first builder preview and wheel textures
            // over covered frames. Each loader also serves direct rehearsal starts.
            if(!cut && way.Frames<=6 && SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                if(way.Frames==3) HomeParts.Load();
                if(way.Frames is 4 or 5 && TitleView.Covers && SystemInfo.supportsInstancing)
                    HomeField.RehearseShelter(eyes,glass:way.Frames==5);
                if(way.Frames is 1 or 2 or 4 or 6) GetComponent<Instruments>()?.PrepareWheel();
                if(way.Frames==1) Map.PrepareChart(this);
                if(way.Frames==2) Tools.Portrait(Inventory.Tool.Grip);
                if(way.Frames==4) Map.Signs.Prepare();
                if(way.Frames==5) GetComponent<Instruments>()?.PrepareToolRing();
                // Collect the multi-tool if ready and give the Builder priority over later tools.
                if(way.Frames==6) Tools.Portrait(Inventory.Tool.Grip);
                if(way.Frames==6 && BeltTool(Inventory.Tool.Builder)>=0)
                    Tools.Portrait(Inventory.Tool.Builder);
            }
            // The same pose that the pilot's first look around starts from.
            // Whoever lies, drives, falls or floats is posed by what holds them.
            bool held=Seat is Station.Berth or Station.Riding || Walk.Floating || Fall.Active;
            if(!held)
            {
                transform.rotation=Seat==Station.Walking ? Feet.Facing(yaw) : Quaternion.Euler(0,yaw,0);
                eyes.transform.localRotation=Quaternion.Euler(pitch,turning ? 90*way.Frames : 0,0);
            }
            eyes.fieldOfView=ViewAngle;
            Hasten();
            // The body finds its stance on the deck or the ground before it is seen.
            // Keep the saved position even before a home has its shell.
            if(!held && way.Flight==Departure.Resume && Seat==Station.Walking && GroundLaid)
            {
                var place=transform.position;
                Feet.Walk(Vector3.zero,false,false,Feet.Crouched,Calm(Time.deltaTime),false);
                Feet.Stay(place);
            }
            Simulate(null,Time.deltaTime);
            if(!held && Seat==Station.Walking && way.Floor is { } floor) StandAtHome(floor.site,floor.feet);
            if(held && turning) eyes.transform.rotation*=Quaternion.Euler(0,90*way.Frames,0);
            // Warm the robot on the display for two covered frames. Redirecting
            // the whole scene to an sRGB texture stalls Metal for seconds.
            if(turning && TitleView.Covers && way.Frames==2)
            {
                rehearsal=RobotModel.Build(eyes.transform);
                rehearsal.Rehearse();
            }
            else if(!turning || !TitleView.Covers || way.Frames!=3) EndRobotRehearsal();
            // Metal needs the instanced burrow in the display camera's depth and colour passes.
            if(turning && way.Frames==turn && TitleView.Covers && SystemInfo.supportsInstancing)
                Fauna.Colonies.RehearseMound(eyes);
            // The first outside view can stall on Metal. Draw the glass once under cover.
            // From inside it only casts a shadow, so the colour pass stays cold.
            if(turning && way.Frames==turn && TitleView.Covers && BubbleHelmet.Worn.Count!=0)
            {
                var glass=BubbleHelmet.Worn[0].Dome;
                var mesh=glass.GetComponent<MeshFilter>().sharedMesh;
                var offset=eyes.transform.position+eyes.transform.forward*.7f-glass.bounds.center;
                Graphics.RenderMesh(new RenderParams(glass.sharedMaterial){ camera=eyes },
                    mesh,0,Matrix4x4.Translate(offset)*glass.localToWorldMatrix);
            }
            if(cut) { if(!view || view.Blacked) Arrive(); return; }
            // A crew lands beside its host and a saved order clears its own
            // ground, so the site can need more work than the title has done.
            if(!Groundless) weather.LayGround(Time.realtimeSinceStartupAsDouble+.006);
            ground=weather.Ground;
            quiet=GroundLaid && !Plants.Growing ? quiet+1 : 0;
            if(!GroundLaid) foreach(var step in new[]{WayIn.Step.Ground,WayIn.Step.Plants}) way[step].Reopen();
            else if(patches<Patches) Fauna.WarmLanding(ref patches);
            else Fauna.Rig();
            CountSite();
            CountShaders();
            way.Count(WayIn.Step.Flight,1,1,true);
            CountSounds();
            if(!iris) { iris=eyes.GetComponent<CameraResponse>(); dome=GetComponent<HelmetMirror>(); }
            // A test run without a window draws nothing, so nothing has to settle.
            // A window behind others may stop drawing on the way. Once the site
            // stands, an image that never comes to rest cannot keep the player out.
            // In an orbit the clouds below pass by too fast to ever come to rest.
            float rest=Groundless ? 1 : 6;
            if(way.Finished(WayIn.Step.Sky) && way.Resting<rest && (way.Resting+=dt)>=rest && !Groundless)
                Debug.LogWarning(FormattableString.Invariant($"The first image did not settle. Clouds {weather.Sky}, exposure {!iris || iris.Settled}, helmet {!dome || dome.Ready}"));
            bool blind=way.Resting>=rest || way.Frames>30 && iris && iris.Images==0;
            var sky=weather.Sky;
            // Whoever is set down beside the host begins under another sky.
            if(sky.ready<sky.all && !blind) way[WayIn.Step.Sky].Reopen();
            way.Count(WayIn.Step.Sky,sky.ready,sky.all,sky.ready==sky.all || blind);
            // The eye adapts at once while nobody looks through it.
            if(iris && !turning) iris.Snap();
            const int calm=6;
            float frame=Time.unscaledDeltaTime;
            way.Steady=frame<1.4f*way.Pace+.002f ? way.Steady+1 : 0;
            way.Pace=Mathf.Lerp(way.Pace,Mathf.Min(frame,.1f),.25f);
            bool even=way.Steady>=calm || way.Settling>2.5f;
            bool eye=!iris || iris.Settled || blind, mirrors=!dome || dome.Ready || blind;
            way.Count(WayIn.Step.Cabin,Mathf.Min(calm,way.Steady)+(eye?calm:0)+(mirrors?calm:0),3*calm,
                Arrived && even && eye && mirrors && way.Finished(WayIn.Step.Cabin));
            if(!way.Complete) return;
            // Keep the loading screen and its way back until the copy is safe.
            if((way.Flight is Departure.Solo or Departure.Settle or Departure.Test) && !Journey.PrepareStart(this))
            {
                way.Fail(Journey.CopyFailure);
                return;
            }
            if(view) view.Cut(); else Arrive();
        }

        // The screen is dark. What follows belongs to the player.
        void Arrive()
        {
            EndRobotRehearsal();
            var done=way;
            // A subsequent Continue needs a fresh owner for the saved flight.
            // A crew can still be building its site while BeginSession runs.
            spent=true;
            way=null;
            ahead=0;
            hasten=Time.timeScale=1;
            Quieten();
            done.Close();
            appeared=Time.time;
            if(done.Flight==Departure.Resume) Journey.FinishResume(this);
            else if(done.Flight is Departure.Solo or Departure.Settle or Departure.Test) Journey.StartPrepared(this,siteSeed,done.Flight==Departure.Settle);
            if(done.Flight==Departure.Settle || done.Flight==Departure.Crew && firstCrewMorning) WakeInSwift();
            firstCrewMorning=false;
            if(iris) iris.Release();
            Latecomers.Clear();
            ClosePicture();
            SetPointer(false);
            Greet();
            if(TestFlight) Notify(Hull==ShipType.Turnstone ?
                "Test flight. Choose WELL at the helm to drill for oil." : "Test flight. Changes will not be saved.",8);
            else if(Creative && (done.Flight is Departure.Solo or Departure.Settle)) CreativeWelcome();
            // Nobody was there to see it begin.
            if(!Application.isFocused && !Application.isEditor) SetPaused(true);
            Pipelines.Arrive();
            Debug.Log(done.Report());
        }
    }
}
