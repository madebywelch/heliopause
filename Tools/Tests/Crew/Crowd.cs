using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // Several real players through bad links. Each only plays its part and
    // reports. run.py starts them, spoils their links and judges the numbers.
    public sealed partial class Crowd : MonoBehaviour
    {
        static readonly string Role=Environment.GetEnvironmentVariable("CREW_ROLE") ?? "";
        static readonly string Run=Environment.GetEnvironmentVariable("CREW_RUN");
        static int Size => int.Parse(Environment.GetEnvironmentVariable("CREW_COUNT"));
        static bool IsHost => Role=="crowd0";
        Expedition game;
        CrewSession crew;
        Keyboard keys;
        double clockAt;
        bool finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if(Role=="movement")
            {
                try
                {
                    Movement.Run(Environment.GetEnvironmentVariable("CREW_MOVEMENT"));
                    Debug.Log("CREW DONE movement");
                    Application.Quit(0);
                }
                catch(Exception e) { Debug.Log("CREW FAIL movement "+e); Application.Quit(1); }
                return;
            }
            if(Role=="soak")
            {
                int code=1;
                void Check(bool ok,string what) { if(!ok) throw new InvalidOperationException(what); Debug.Log("CREW PASS soak "+what); }
                try
                {
                    NetChecks.Run(Check);
                    NetChecks.Sockets(int.Parse(Environment.GetEnvironmentVariable("CREW_PORT")),Check);
                    NetSoak.Run(line=>Debug.Log("CREW "+line));
                    Debug.Log("CREW DONE soak");
                    code=0;
                }
                catch(Exception e) { Debug.Log("CREW FAIL soak "+e); }
                Application.Quit(code);
                return;
            }
            if(!Role.StartsWith("crowd",StringComparison.Ordinal) || FindAnyObjectByType<Crowd>()) return;
            var runner=new GameObject("Crowd probe");
            DontDestroyOnLoad(runner);
            runner.AddComponent<Crowd>();
        }

        void Say(string text) => Debug.Log(FormattableString.Invariant($"CROWD {Role} {Utc():F4} {text}"));
        static double Utc() => (DateTime.UtcNow-new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;
        bool Told(string what) => System.IO.File.Exists(System.IO.Path.Combine(Run,"go."+what));

        IEnumerator Wait(string label,Func<bool> ready,float limit=60)
        {
            double until=Time.realtimeSinceStartupAsDouble+limit;
            while(!ready())
            {
                if(Time.realtimeSinceStartupAsDouble>until)
                    throw new TimeoutException($"{label}; active={crew?.Active}, pilots={crew?.Pilots?.Length}, status={crew?.Status}");
                yield return null;
            }
            Say("REACHED "+label);
        }

        void Press(params Key[] pressed)
        {
            InputSystem.QueueStateEvent(keys,new KeyboardState(pressed));
            InputSystem.Update();
        }

        // Pair the shared clock with the machine's own once a second.
        float slowest;
        void LateUpdate()
        {
            slowest=Mathf.Max(slowest,Time.unscaledDeltaTime);
            if(crew is not { Active:true } || Time.unscaledTimeAsDouble<clockAt) return;
            clockAt=Time.unscaledTimeAsDouble+1;
            double age=0;
            foreach(var pilot in crew.Pilots) if(pilot.Peer!=crew.LocalPeer && pilot.Peer==0) age=BinarySystem.Time-pilot.Frame.Epoch;
            Say(FormattableString.Invariant($"CLOCK {BinarySystem.Time+Time.realtimeSinceStartupAsDouble-Time.unscaledTimeAsDouble:F5} trip {(IsHost?0:crew.Trip(0))*1000:F1} pilots {crew.Pilots.Length} number {crew.LocalPeer} host-age {age*1000:F0} frame {Time.unscaledDeltaTime*1000:F1} work {crew.Work:F3} returning {(crew.Returning?1:0)} slowest {slowest*1000:F0}"));
            slowest=0;
            for(int p=0;p<Math.Max(8,Size);p++) if(crew.TrafficReport(p) is { Length:>0 } report) Say($"TRAFFIC {p}{report}");
        }

        void Fault(string message,string trace,LogType type)
        {
            if(finished || type is not (LogType.Exception or LogType.Assert or LogType.Error)) return;
            finished=true;
            Say("FAIL "+message.Replace('\n',' ')+" "+trace.Replace('\n',' '));
            Application.Quit(1);
        }

        static readonly string Pictures=Environment.GetEnvironmentVariable("CREW_SEE");

        IEnumerator Picture(string label)
        {
            for(int i=0;i<20;i++) yield return null;
            yield return new WaitForEndOfFrame();
            var image=ScreenCapture.CaptureScreenshotAsTexture();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(Pictures,Role+"-"+label+".png"),image.EncodeToPNG());
            Destroy(image);
        }

        // The roster with its link readings. Parked pilots then step outside
        // and face the two that are hovering.
        IEnumerator Look()
        {
            crew.OpenMenu();
            yield return Picture("roster");
            crew.CloseMenu();
            if(Role is "crowd2" or "crowd3")
            {
                float side=Role=="crowd2"?9:12;
                var above=new Vector3(side,6,6);
                if(Physics.Raycast(above,Vector3.down,out var ground,20,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                {
                    var motor=game.GetComponent<CharacterController>();
                    motor.enabled=false;
                    game.transform.position=ground.point+Vector3.up*.08f;
                    motor.enabled=true;
                    Physics.SyncTransforms();
                }
                const System.Reflection.BindingFlags fields=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                foreach(int target in new[]{ 0,Role=="crowd2"?3:2 })
                {
                    yield return new WaitForSeconds(1);
                    var pilot=crew.Pilot(target);
                    if(!CrewCoordinates.Relative(crew.Berth,pilot.Frame,out var there,out _)) continue;
                    if(pilot.Frame.Grounded && CrewCoordinates.Relative(crew.Berth,pilot.Frame.Spot,out var spot,out _)) there=spot;
                    var view=Quaternion.LookRotation(there-game.eyes.transform.position).eulerAngles;
                    typeof(Expedition).GetField("yaw",fields).SetValue(game,view.y);
                    typeof(Expedition).GetField("pitch",fields).SetValue(game,Mathf.DeltaAngle(0,view.x));
                    yield return Picture("sees-"+target);
                }
            }
            Say("LOOKED");
        }

        const System.Reflection.BindingFlags Hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
        Action hold;
        void Update() { if(game) hold?.Invoke(); }
        CrewPilot Named(int n) => Array.Find(crew.Pilots,p=>p.Name=="Pilot "+n);
        // Both walkers reach a stage before either goes on.
        IEnumerator Together(string stage)
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(Run,Role+"."+stage),"");
            string other=System.IO.Path.Combine(Run,(Role=="crowd2"?"crowd3.":"crowd2.")+stage);
            yield return Wait("together "+stage,()=>System.IO.File.Exists(other));
        }

        // Flat, dry ground on a ring around pilot 2's ship. Both walkers survey
        // the same pose, so they choose the same place.
        static bool Clearing(in Place ship,double metres,out double east,out double north)
        {
            for(int i=0;i<32;i++)
            {
                double turn=i*Math.PI/16;
                east=ship.East+metres*Math.Cos(turn);
                north=ship.North+metres*Math.Sin(turn);
                if(OceanWorld.TryLand(east,north,out float h,out var up) && h>3 && up.y>.97f &&
                    OceanWorld.TryLand(east,north+4,out float g,out up) && Mathf.Abs(g-h)<.4f && up.y>.97f) return true;
            }
            east=north=0;
            return false;
        }

        // Pilots 2 and 3 meet far from both ships, first on foot and then with
        // pilot 3 on a trike. They must see each other, share one herd, and
        // have the host accept what they do to the ground they stand on.
        IEnumerator Meet(double metres)
        {
            bool third=Role=="crowd3";
            var friend=Named(third?2:3);
            if(!Clearing(Place.Of(Named(2).Frame),metres,out double east,out double north)) throw new InvalidOperationException("no clearing");
            var motor=game.GetComponent<CharacterController>();
            // Measured as the terrain is laid out, not with the code under test.
            Vector3 Ground(double n)
            {
                var berth=crew.Berth;
                return Quaternion.Inverse(berth.Rotation)*new Vector3((float)(east-berth.Latitude*OceanWorld.Radius),
                    OceanWorld.Height(east,n)-(float)berth.Altitude,(float)(n-berth.Longitude*OceanWorld.Radius));
            }
            void Stand()
            {
                motor.enabled=false;
                game.transform.position=Ground(north+(third?4:0));
            }
            hold=Stand;
            string at=metres.ToString("0");
            bool Suit(bool shown) => (GameObject.Find("Crew "+friend.Peer)?.activeInHierarchy==true)==shown;
            float Apart() => CrewCoordinates.Relative(crew.Berth,friend.Frame.Spot,out var p,out _) ? (p-game.transform.position).magnitude : -1;
            yield return Wait("both out at "+at,()=>{ friend=Named(third?2:3); return game.Outside && friend.Frame.Outside && Mathf.Abs(Apart()-4)<.5f; },20);
            yield return Together("out"+at);
            yield return Wait("friend drawn at "+at,()=>Suit(true),10);
            if(metres>2000) yield return TalkAfar(friend.Name);
            yield return Wait("one herd at "+at,()=>crew.Authority(Named(2).Peer,CrewWildlife.AuthorityRadius)==Named(2).Peer &&
                crew.Authority(Named(3).Peer,CrewWildlife.AuthorityRadius)==Named(2).Peer &&
                (!third || crew.Get<CrewWildlife>().Following),10);

            var plants=(ICollection)typeof(CrewPlants).GetField("confirmed",Hidden).GetValue(crew.Get<CrewPlants>());
            int felled=plants.Count;
            yield return Together("counted"+at);
            if(third)
            {
                const double spacing=FloraField.TreeSide/(double)FloraField.TreeRows;
                crew.Get<CrewPlants>().Fell(OceanWorld.World,OceanWorld.Seed(OceanWorld.World),(int)Math.Floor(east/spacing),(int)Math.Floor(north/spacing),
                    new TreeFall(Vector3.right,Quaternion.identity,1.5f,Vector3.zero,.3f,1,1){Scale=1});
            }
            yield return Wait("host confirms a tree felled at "+at,()=>plants.Count==felled+1,10);

            // Their boots rest on the ground this player draws, and mark it.
            float Hover() => GameObject.Find("Crew "+friend.Peer) is GameObject suit && Physics.Raycast(suit.transform.position+Vector3.up*5,Vector3.down,out var floor,20,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ? 5-floor.distance : float.NaN;
            Say(FormattableString.Invariant($"HOVER at {at} {Hover():F3}"));
            yield return Wait("friend stands on the ground at "+at,()=>Mathf.Abs(Hover())<.12f,10);
            int prints=game.GetComponent<Footprints>()?.Count??0;
            yield return Together("prints"+at);
            if(third)
                for(int i=0;i<6;i++)
                {
                    crew.Get<CrewTracks>().Strike(game.transform.position,Vector3.forward,true,false);
                    yield return new WaitForSeconds(.2f);
                }
            else yield return Wait("friend leaves a boot print at "+at,()=>(game.GetComponent<Footprints>()?.Count??0)>prints,10);
            yield return Together("stamped"+at);

            // The rider sits on the bike instead of standing beside it.
            var bike=game.Trike;
            var park=(position:Vector3.zero,rotation:Quaternion.identity);
            if(third)
            {
                park=(bike.Root.position,bike.Root.rotation);
                bike.Root.SetPositionAndRotation(Ground(north+5.5),Quaternion.identity);
                Physics.SyncTransforms();
                game.eyes.transform.LookAt(bike.Root.position+Vector3.up*.6f);
                game.Mount(game.Trike);
                if(!bike.Riding) throw new InvalidOperationException("could not mount");
                hold=()=>bike.Root.position=Ground(north+5.5);
            }
            Transform Bike() => GameObject.Find("Crew trike frame "+friend.Peer)?.transform.Find("Cargo trike");
            yield return Wait("rider at "+at,()=>third ? bike.Riding && crew.Me.Frame.Grounded : crew.Get<CrewTrikes>().Riding(friend.Peer) && Suit(false) &&
                Bike() is Transform seen && (seen.position-Ground(north+5.5)).magnitude<.3f && Mathf.Abs(Apart()-5.5f)<.5f,10);
            yield return new WaitForSeconds(1);
            yield return Wait("one herd with a rider at "+at,()=>crew.Nearby(crew.LocalPeer,friend.Peer,20) && (!third || crew.Get<CrewWildlife>().Following),10);
            yield return Together("rode"+at);
            hold=null;
            if(third)
            {
                bike.ReleaseRider();
                yield return null;
                yield return null;
                bike.Root.SetPositionAndRotation(park.position,park.rotation);
            }
            motor.enabled=false;
            game.transform.position=new Vector3(0,.09f,1);
            Physics.SyncTransforms();
            motor.enabled=true;
            yield return Wait("home from "+at,()=>!game.Outside && !Named(third?2:3).Frame.Outside,10);
            yield return Together("home"+at);
        }

        IEnumerator Start()
        {
            Application.logMessageReceived+=Fault;
            Application.runInBackground=true;
            Application.targetFrameRate=60;
            yield return null;
            yield return null;
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            keys=InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
            for(int visit=0;;visit++)
            {
                game=FindAnyObjectByType<Expedition>();
                crew=game.Crew;
                crew.Shelf=Role+".";
                crew.OpenMenu();
                crew.Name="Pilot "+Role[5..];
                crew.Address="127.0.0.1";
                if(IsHost) crew.Host(); else crew.Join();
                yield return Wait("joined",()=>crew.Active && !game.AtTitle,Size>4?240:60);
                if(crew.MenuOpen) crew.CloseMenu();
                if(IsHost) System.IO.File.WriteAllText(System.IO.Path.Combine(Run,"listening"),"");
                yield return Wait("crowd",()=>crew.Pilots.Length==Size,Size>4?900:120);
                if(Size>4) { yield return Gather(); yield break; }
                // Once for each of the four, not for somebody who is back.
                if(visit==0 && !System.IO.File.Exists(System.IO.Path.Combine(Run,Role+".chat-done"))) yield return Talk();
                // Pilots 0 and 1 hover. The others stay parked and quiet.
                bool flies=Role is "crowd0" or "crowd1" && visit==0;
                if(flies)
                {
                    yield return Wait("fly",()=>Told("fly"),120);
                    typeof(Expedition).GetMethod("SetStation",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                        .Invoke(game,new object[]{Expedition.Station.Helm});
                    if(!game.EngineOn) { Press(Key.I); yield return null; Press(); }
                    yield return Wait("drive",()=>game.DriveReady);
                    Press(Key.H); yield return null; Press();
                    yield return Wait("aloft",()=>!crew.Me.Frame.Landed);
                    yield return TalkAloft();
                }
                bool stalled=false,late=false;
                bool looked=visit!=0 || string.IsNullOrEmpty(Pictures);
                bool met=visit!=0 || Role is not ("crowd2" or "crowd3");
                while(crew.Active)
                {
                    if(!met && Told("meet")) { met=true; yield return Meet(1000); yield return Meet(2500); }
                    if(!stalled && Told("stall")) { stalled=true; yield return TalkStalled(); }
                    if(!late && Told("late")) { late=true; yield return TalkLate(); }
                    if(!looked && Told("look")) { looked=true; yield return Look(); }
                    if(Told("end")) { Say("DONE"); finished=true; Application.Quit(0); yield break; }
                    if(flies)
                    {
                        // A slow slalom, so every sample differs from the last.
                        bool left=(int)(Time.unscaledTime*.5f)%2==0;
                        Press(left?Key.A:Key.D);
                    }
                    yield return null;
                }
                Say("DROPPED "+crew.Status);
                yield return Wait("title",()=>FindAnyObjectByType<Expedition>() is {AtTitle:true} e && e.Crew!=null);
                yield return null;
            }
        }
    }
}
