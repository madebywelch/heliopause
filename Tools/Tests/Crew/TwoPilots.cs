using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
#endif
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // The two standalones exchange game data exclusively via the production transport.
    // Empty files serve as test barriers to let both processes observe short-lived states.
    public sealed class TwoPilots : MonoBehaviour
    {
#if UNITY_EDITOR
        public static void Build()
        {
            var app=Environment.GetEnvironmentVariable("CREW_APP");
            if(string.IsNullOrEmpty(app)) throw new InvalidOperationException("Run through Tools/Tests/Crew/run.py");
            PlayerSettings.companyName="CrewFixture";
            PlayerSettings.productName="ExpeditionTest";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone,"test.crew.expedition");
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{"Assets/Scenes/Heliopause.unity"}, locationPathName=app,
                target=BuildTarget.StandaloneOSX, options=BuildOptions.None
            });
            if(result.summary.result!=BuildResult.Succeeded) throw new Exception("Crew fixture build failed");
        }
#endif
        const string Captain="Rowan", Visitor="Linden";
        const string A="4111111111114111a111111111111111", B="4222222222224222a222222222222222";
        static readonly string Role=Environment.GetEnvironmentVariable("CREW_ROLE");
        static readonly string Run=Environment.GetEnvironmentVariable("CREW_RUN");
        static bool installed;
        static bool IsHost=>Role=="host";
        static string RemoteName=>Kestrel.Active?"Remote Kestrel":"Remote survey vessel";
        Expedition game;
        CrewSession crew;
        Keyboard keys;
        string stage="initialization";
        bool finished;
        int host,guest;
        double now=>Time.realtimeSinceStartupAsDouble;
        int Other=>IsHost?guest:host;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Silence() => AudioListener.volume=0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if(installed || string.IsNullOrEmpty(Role)) return;
            installed=true;
            var runner=new GameObject("Two-pilot acceptance probe");
            DontDestroyOnLoad(runner);
            runner.AddComponent<TwoPilots>();
        }

        void Fail(string reason)
        {
            if(finished) return;
            finished=true;
            Debug.Log("CREW FAIL "+Role+" at "+stage+" "+reason+" "+(crew?.Status??""));
            Application.Quit(1);
        }
        void Fault(string message,string trace,LogType type)
        {
            if(type==LogType.Exception || type==LogType.Assert || type==LogType.Error)
                Fail(message+" "+trace);
        }
        void Verify(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
            Debug.Log("CREW PASS "+Role+" "+message);
        }
        IEnumerator Wait(string label,Func<bool> ready,float limit=22)
        {
            stage=label;
            var deadline=now+limit;
            while(!ready())
            {
                if(now>deadline) throw new TimeoutException($"{label}; active={crew?.Active}, title={(game && game.AtTitle)}, count={crew?.Pilots?.Length}, peer={crew?.LocalPeer}, status={crew?.Status}, menu={game?.Paused}, message={game?.Message}");
                yield return null;
            }
            Debug.Log("CREW PASS "+Role+" "+label);
        }
        IEnumerator Sync(string key)
        {
            File.WriteAllText(Path.Combine(Run,Role+"."+key),"");
            string flag=Path.Combine(Run,(IsHost?"guest":"host")+"."+key);
            yield return Wait("both observed "+key,()=>File.Exists(flag));
        }
        CrewPilot Find(int id) => Array.Find(crew.Pilots,p=>p!=null && p.Peer==id);
        void Act(CrewAction action,int destination)
        {
            Verify(crew.Can(action,destination),$"{action} to {destination} allowed");
            crew.Act(action,destination);
        }
        void KeyState(params Key[] pressed)
        {
            InputSystem.QueueStateEvent(keys,new KeyboardState(pressed));
            InputSystem.Update();
        }
        IEnumerator Tap(Key key)
        {
            KeyState(key); yield return null;
            KeyState(); yield return null;
        }

        IEnumerator Connect()
        {
            Verify(Application.identifier=="test.crew.expedition" && AudioListener.volume==0,
                $"isolated test preferences, volume {AudioListener.volume} before connection");
            // The two launches on one Mac would normally share a stored pilot identity.
            var id=typeof(CrewSession).GetField("identity",BindingFlags.Instance|BindingFlags.NonPublic);
            id.SetValue(crew,IsHost?A:B);
            crew.OpenMenu();
            Verify(crew.MenuOpen && game.AtTitle,"multiplayer menu opens at title");
            crew.Name=IsHost?Captain:Visitor;
            crew.Address="127.0.0.1";
            if(IsHost) crew.Host(); else crew.Join();
            yield return Wait("connected to loopback session",()=>crew.Active && !game.AtTitle && crew.Me!=null,45);
            Verify(AudioListener.volume==0,"silent after connection");
            if(crew.MenuOpen) crew.CloseMenu();
            var seed=typeof(CrewSession).GetField("seed",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(crew);
            Debug.Log($"CREW SESSION {Role} seed={seed} name={crew.Name} peer={crew.LocalPeer}");
            if(IsHost) File.WriteAllText(Path.Combine(Run,"listening"),"");
        }

        IEnumerator Roster()
        {
            yield return Wait("both pilots connected",()=>crew.Pilots?.Length==2,60);
            var leader=Array.Find(crew.Pilots,p=>p?.Name==Captain);
            var visitor=Array.Find(crew.Pilots,p=>p?.Name==Visitor);
            Verify(leader!=null && visitor!=null && leader.Identity==A && visitor.Identity==B,
                "two named pilots have distinct identities");
            host=leader.Peer; guest=visitor.Peer;
            Verify(host!=guest && crew.LocalPeer==(IsHost?host:guest) && crew.IsHost==IsHost &&
                crew.Me.Peer==crew.LocalPeer && crew.Me.Aboard==crew.LocalPeer,"local peer owns its initial ship");
            yield return Wait("independent dry parking",()=>Find(host).Frame.Landed && Find(guest).Frame.Landed);
            float separation=CrewCoordinates.Distance(Find(host).Frame,Find(guest).Frame);
            Verify(separation is >39 and <161 && leader.Dock!=visitor.Dock && leader.Frame.World==visitor.Frame.World,
                $"independent vessels at docks {leader.Dock}, {visitor.Dock} separated by {separation:F2} m");
        }

        IEnumerator Title()
        {
            yield return Wait("back at title",()=>FindAnyObjectByType<Expedition>() is {AtTitle:true} e && e.Crew!=null);
            game=FindAnyObjectByType<Expedition>();
            crew=game.Crew;
            Verify(!crew.Active && !crew.Connecting && crew.Pilots.Length==0 && !GameObject.Find(RemoteName),
                "fresh session has no stale crew or vessels");
        }

        IEnumerator Start()
        {
            Application.logMessageReceived+=Fault;
            Application.runInBackground=true;
            Application.targetFrameRate=36;
            Time.maximumDeltaTime=.08f;
            yield return null;
            yield return null;
            game=FindAnyObjectByType<Expedition>();
            crew=game.Crew;
            Verify(game && crew!=null && game.AtTitle && !crew.Active,"fresh session at title");
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            keys=InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
            yield return Connect();
            yield return Roster();
            yield return Wait("remote vessel materialized",()=>GameObject.Find(RemoteName));
            var other=GameObject.Find(RemoteName).transform;
            int jets=0;
            foreach(Transform t in other) if(t.name=="Plasma") jets++;
            bool rig=Kestrel.Active
                ? other.Find("Landing 0 Shoe") && other.Find("Landing 3 Shoe") &&
                    other.Find("Inboard stair/Outboard stair") && other.Find(game.hatch.name)?.childCount>0 &&
                    other.Find("Remote hull/"+game.seal.name)?.GetComponent<BoxCollider>()
                : other.Find("Hull") && other.Find("Gear") && other.Find("GearFLFoot") &&
                    other.Find("Boarding ramp") && other.Find("Hatch");
            Verify(rig && other.Find("Remote hull") && jets==4 &&
                Mathf.Abs(other.position.magnitude-CrewCoordinates.Distance(Find(host).Frame,Find(guest).Frame))<.35f && !other.GetComponentInChildren<Camera>(true),
                $"remote hull, landing gear, ramp, hatch and {jets} nozzles at measured range");
            Verify(!crew.Can(CrewAction.Board,Other) && !crew.Can(CrewAction.Invite,crew.LocalPeer),
                "boarding and self invitation blocked before joining");
            yield return Tap(Key.F2);
            Verify(crew.MenuOpen && !game.Paused,"crew roster opens without pausing");
            yield return Tap(Key.Escape);
            Verify(!crew.MenuOpen && !game.Paused,"Escape closes roster without pausing");
            var parked=crew.Me.Frame;
            yield return Sync("initial");
            if(!IsHost) Act(CrewAction.Invite,host);
            yield return Wait("guest invitation received",()=>Find(host).InvitedBy==guest);
            yield return Sync("first-invite");
            if(IsHost) Act(CrewAction.Decline,guest);
            yield return Wait("declined invitation leaves both solo",()=>Find(host).InvitedBy<0 && Find(host).Leader!=Find(guest).Leader);
            yield return Sync("declined");
            if(IsHost) Act(CrewAction.Invite,guest);
            yield return Wait("captain invitation received",()=>Find(guest).InvitedBy==host);
            yield return Sync("second-invite");
            if(!IsHost) Act(CrewAction.Accept,host);
            yield return Wait("joined the same party without boarding",()=>Find(host).Leader==host && Find(guest).Leader==host && Find(guest).Aboard==guest);
            yield return Sync("accepted");
            if(IsHost) typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Wait("captain at helm",()=>Find(host).Frame.Seated);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("visitor aboard captain ship",()=>Find(guest).Aboard==host && Find(host).Aboard==host);
            yield return null;
            yield return null;
            if(!IsHost)
                Verify(game.Seat==Expedition.Station.Walking && Mathf.Abs(game.transform.position.x)<.25f &&
                    Mathf.Abs(game.transform.position.z-Expedition.Aisle(Find(host).Frame.Feet).z)<.1f && !game.Outside,
                    $"guest starts inside host aisle at {game.transform.position:F2}");
            else yield return Wait("passenger suit visible on captain deck",()=>GameObject.Find("Crew "+guest));
            yield return Sync("boarded");
            yield return Wait("captain ramp ready",()=>Find(host).Frame.Ramp>.96f);
            if(!IsHost) Act(CrewAction.Hatch,host);
            yield return Wait("passenger opens actual shared hatch",()=>game.HatchAperture>.96f && Find(host).Frame.Door>.96f);
            yield return Sync("open");
            if(!IsHost) Act(CrewAction.Hatch,host);
            yield return Wait("passenger closes and reseals shared hatch",()=>!game.DoorOpen && Find(host).Frame.Door<.02f && game.seal.enabled);
            yield return Sync("closed");

            var start=Find(guest).Frame.Feet;
            yield return Sync("initial-feet");
            if(!IsHost)
            {
                KeyState(Key.W);
                yield return new WaitForSeconds(.58f);
                KeyState();
                yield return null;
            }
            yield return Wait("passenger walks in replicated deck coordinates",()=>Vector3.Distance(start,Find(guest).Frame.Feet)>.4f);
            if(IsHost)
            {
                var avatar=GameObject.Find("Crew "+guest);
                yield return Wait("crew suit follows received feet",()=>Vector3.Distance(avatar.transform.position,Find(guest).Frame.Feet)<.28f);
            }
            yield return Sync("walked");
            if(Kestrel.Active)
            {
                if(!IsHost)
                {
                    yield return Tap(Key.Digit3);
                    Verify(game.Pack.ScannerEquipped && game.Tools.Visible,"guest can hold the detector on the shared deck");
                    typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Window});
                }
                yield return Wait("guest takes the observer seat beside the captain",()=>
                    Find(guest).Frame.Seated && !Find(guest).Frame.Outside && Find(host).Frame.Seated &&
                    KestrelLounge.Same(Find(guest).Frame.Feet,KestrelHelm.Observer) &&
                    KestrelLounge.Same(Find(host).Frame.Feet,KestrelHelm.Seat));
                var equipped=game.Pack.Held;
                yield return Tap(Key.Digit2);
                Verify(crew.SeatBusy(KestrelHelm.Observer)==IsHost &&
                    game.Seat==(IsHost?Expedition.Station.Helm:Expedition.Station.Window) &&
                    !game.Pack.Open && game.Pack.Held==equipped && !game.Tools.Visible,
                    "the observer seat is reserved for the guest and both pilots have their hands free");
                yield return Sync("observer");
            }
            double prior=Find(host).Frame.Altitude;
            if(IsHost)
            {
                yield return Tap(Key.I);
                yield return Wait("pilot starts drive",()=>game.EngineOn && game.EngineSpool>.9f);
                game.SetThrottle(.2f);
                yield return Tap(Key.H);
            }
            yield return Wait("captain lifts with passenger",()=>Find(host).Frame.Altitude>prior+1.5 && game.Local.Position.y>prior+1.5 && !Find(host).Frame.Landed);
            Verify(Find(guest).Aboard==host && !game.Lost && !crew.Can(CrewAction.Hatch,host),
                $"riding altitude {game.Local.Position.y:F2} m from {prior:F2} m with hatch interlocked");
            yield return Sync("aloft");
            if(IsHost) KeyState(Key.C);
            yield return Wait("captain and passenger return to ground",()=>Find(host).Frame.Landed && game.Local.Position.y<prior+.5);
            if(IsHost) KeyState();
            yield return Sync("landed");
            if(!IsHost) Act(CrewAction.Return,guest);
            yield return Wait("passenger restored to original ship",()=>Find(guest).Aboard==guest && Find(host).Aboard==host);
            if(!IsHost)
                Verify(CrewCoordinates.Distance(parked,crew.Me.Frame)<.25f && Mathf.Abs(game.Local.Position.y-(float)parked.Altitude)<.25f &&
                    Mathf.Abs(game.damage.Pressure-parked.Pressure)<1,"original ship position and pressure restored");
            yield return Sync("returned");
            if(!IsHost) Act(CrewAction.Leave,guest);
            yield return Wait("leaving party restores independent leaders",()=>Find(guest).Leader!=Find(host).Leader);
            yield return Sync("left");
            if(IsHost)
            {
                yield return Wait("visitor departure clears vessel and suit",()=>crew.Pilots.Length==1 &&
                    !GameObject.Find(RemoteName) && !GameObject.Find("Crew "+guest));
                Verify(crew.Active && !game.AtTitle,"host continues after visitor disconnects");
            }
            else
            {
                crew.Disconnect();
                yield return Title();
            }
            yield return Sync("departure");
            if(!IsHost) yield return Connect();
            yield return Roster();
            Verify(!crew.Visiting && crew.Me.InvitedBy<0 && crew.Me.Leader==crew.LocalPeer,
                "rejoin restores identity without restoring party permissions");
            yield return Sync("rejoined");
            if(IsHost) Act(CrewAction.Invite,guest);
            yield return Wait("new invitation received",()=>Find(guest).InvitedBy==host);
            if(!IsHost) Act(CrewAction.Accept,host);
            yield return Wait("new party formed",()=>Find(guest).Leader==host);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("passenger aboard before host loss",()=>Find(guest).Aboard==host);
            // The supervisor terminates only this test's host after both markers exist.
            yield return Sync("drop");
            if(IsHost) { yield return Wait("host termination",()=>false); yield break; }
            yield return Title();
            Verify(AudioListener.volume==0,"silent after reload");
            game.BeginSession();
            yield return null;
            Verify(!game.AtTitle && !game.Paused && !crew.Active && !crew.Visiting,
                "passenger can start a solo session after sudden host loss");
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
