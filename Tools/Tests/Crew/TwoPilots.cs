using System;
using System.Collections;
using System.Collections.Generic;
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
    internal sealed partial class CrewServer
    {
        internal CrewSession Session => session;
    }

    public sealed partial class CrewTransport
    {
        // A closed socket can still have a goodbye waiting for the next game tick.
        internal string PendingDeparture(int socket,byte bye)
        {
            lock(gate)
            {
                bool open=active.TryGetValue(socket,out var connection);
                bool leaving=false;
                string closed=null;
                foreach(var e in events)
                {
                    if(e.Link!=socket) continue;
                    if(e.Kind==CrewEventKind.Data && e.Payload.Length==1 && e.Payload[0]==bye) leaving=true;
                    if(e.Kind==CrewEventKind.Disconnected) closed=e.Error;
                }
                return $"worker={worker?.IsAlive} open={open} in={connection?.Traffic.BytesIn} out={connection?.Traffic.BytesOut} pending={events.Count} bye={leaving} closed={closed??"none"}";
            }
        }
    }

    public sealed partial class CrewSession
    {
        internal CrewMeter ParkedMeter => core.members.TryGetValue(IsHost?1:0,out var m)?m.Meter:null;
        internal int ParkedSlot => CrewMeter.Channels+Get<CrewParked>().Channel;
        internal void CutGuest() => link.Disconnect(core.members[1].Socket);
        internal bool SavePair(ShipRecord dray)
        {
            if(!Keep(true)) return false;
            own.Parked=new[]{dray};
            SetParked(own.Parked);
            return Keep(true);
        }
        internal bool ParkedSwift => parked.Count==1 && parked[0].Type==ShipType.Swift && parked[0].View!=null;
        internal bool MissingFoot => parked.Count==1 && parked[0].View is CrewShip view && !view.Shoe(0) && view.Shoe(1);

        internal string DepartureLink(int peer) => link!=null && core.members.TryGetValue(peer,out var member)
            ? link.PendingDeparture(member.Socket,(byte)CrewHost.Kind.Bye)
            : $"active={Active} returning={Returning} absent={Absent(peer)} no member";
    }

    // The two standalones exchange game data exclusively via the production transport.
    // Empty files serve as test barriers to let both processes observe short-lived states.
    public sealed partial class TwoPilots : MonoBehaviour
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
                extraScriptingDefines=new[]{"HELIOPAUSE_CREW_TEST"},
                target=BuildTarget.StandaloneOSX, options=BuildOptions.None
            });
            if(result.summary.result!=BuildResult.Succeeded) throw new Exception("Crew fixture build failed");
        }
#endif
        const string Captain="Rowan", Visitor="Linden";
        static readonly string Role=Environment.GetEnvironmentVariable("CREW_ROLE");
        static readonly string Run=Environment.GetEnvironmentVariable("CREW_RUN");
        static readonly string Part=Environment.GetEnvironmentVariable("CREW_PART") ?? "";
        static bool installed;
        static bool ServerRun=>Part is "server" or "serverpair";
        static bool IsHost=>Role=="host";
        static bool LandedTest=>Environment.GetEnvironmentVariable("CREW_LANDED")=="1";
        static bool Matched=>Environment.GetEnvironmentVariable("CREW_MATCHED")=="1";
        static string RemoteName=>"Remote "+(IsHost?GuestHull:HostHull).Name;
        static bool Reverse=>Environment.GetEnvironmentVariable("CREW_REVERSE")=="1";
        static bool Freighter=>Hauls(OwnerHull);
        bool Helper=>IsHost==Reverse;
        int Owner=>Reverse?guest:host;
        int Handler=>Reverse?host:guest;
        Expedition game;
        CrewSession crew;
        Keyboard keys;
        string stage="initialization";
        bool finished;
        int host,guest;
        double now=>Time.realtimeSinceStartupAsDouble;
        int Other=>IsHost?guest:host;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Silence()
        {
            AudioListener.volume=0;
            // The title and loading screens restore volume from flight preferences.
            if(Application.isBatchMode || Application.identifier!="test.crew.expedition") return;
            var settings=FlightSettings.Read();
            settings.volume=0;
            settings.Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if(installed || Role is not ("host" or "guest" or "first")) return;
            installed=true;
            // A fresh crew inherits its terrain from the captain's solo shelf.
            if(IsHost && CavePhase=="save") SaveFlight(2);
            else if(LandedTest) SaveFlight(IsHost ? 2 : 1);
            else if(IsHost && !ServerRun && Part!="wick" && !PlantRun && !BoardingRun && !FreightRun && !LadderRestart && !CaveRun && HeronRun==null) SaveFlight();
            var runner=new GameObject("Two-pilot acceptance probe");
            DontDestroyOnLoad(runner);
            runner.AddComponent<TwoPilots>();
        }

        void Fail(string reason)
        {
            if(finished) return;
            finished=true;
            if(crew!=null)
                Debug.Log($"CREW LINK {Role} {crew.DepartureLink(Other)}");
            Debug.Log("CREW FAIL "+Role+" at "+stage+" "+reason+" "+(crew?.Status??""));
            Application.Quit(1);
        }
        void Fault(string message,string trace,LogType type)
        {
            if(type==LogType.Exception || type==LogType.Assert || type==LogType.Error)
                Fail(message+" "+trace);
        }
        static void Verify(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
            Debug.Log("CREW PASS "+Role+" "+message);
        }
        static bool RenderedLanding => LandedTest && SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null;

        IEnumerator Wait(string label,Func<bool> ready,float? limit=null,Func<string> details=null)
        {
            stage=label;
            // With two windows, building the landing site and reloading the title can each take over 22 seconds.
            var started=now;
            var budget=limit??(RenderedLanding?90:22);
            double elapsed=0;
            // Pair checks can cross a paused title. Count unscaled frames, capped like the simulation
            // so a Studio stall cannot spend the whole wait. run.py bounds wall time for the pair.
            bool pair=Part is "homes" or "deck" or "walks" or "freight" or "transit" or "hold";
            while(!ready())
            {
                if(elapsed>budget)
                {
                    var timeout=$"{label} after {elapsed:F1}s of {now-started:F1}s wall time";
                    if(details!=null && game) timeout+=$"; {details()}";
                    if(!game) throw new TimeoutException($"{timeout}; expedition unavailable");
                    throw new TimeoutException($"{timeout}; boarding={game.Way?.Open()}, landed={crew?.Me?.Frame.Landed}, active={crew?.Active}, title={game.AtTitle}, count={crew?.Pilots?.Length}, peer={crew?.LocalPeer}, status={crew?.Status}, menu={game.Paused}, message={game.Message}, prompt={game.Prompt}, feet={game.transform.position}, stern={game.ObservedRamp?.Progress}, hatch={game.HatchAperture}, walk={game.Walk?.State} on {game.Walk?.Line.On}, blocked={game.HatchBlocked}, others={string.Join(";",Array.ConvertAll(crew?.Pilots??Array.Empty<CrewPilot>(),p=>$"{p.Peer} floats {p.Frame.Floating} outside {p.Frame.Outside} rail {p.Frame.Rail} feet {p.Frame.Feet}"))}");
                }
                yield return null;
                elapsed=pair?elapsed+Math.Min(Time.unscaledDeltaTime,Time.maximumDeltaTime):now-started;
            }
            Debug.Log("CREW PASS "+Role+" "+label);
        }
        readonly Dictionary<string,int> observations=new();
        IEnumerator Sync(string key)
        {
            // A repeated step needs fresh markers. Keep the first names for run.py's drop and interrupt.
            observations.TryGetValue(key,out int previous);
            observations[key]=previous+1;
            if(previous>0) key+="."+(previous+1);
            stage="both observed "+key;
            File.WriteAllText(Path.Combine(Run,Role+"."+key),"");
            string partner=Role=="guest" ? (Part=="serverpair"?"first":"host") : "guest";
            string flag=Path.Combine(Run,partner+"."+key);
            // One player can keep ticking through the other's synchronous reload.
            // Only run.py sees both processes and owns the deadline for their rendezvous.
            if(!File.Exists(flag))
            {
                Debug.Log("CREW WAIT "+Role+" observed "+key+", waiting for "+Path.GetFileName(flag));
                while(!File.Exists(flag)) yield return null;
            }
            Debug.Log("CREW PASS "+Role+" "+stage);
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

        IEnumerator Connect(bool continuing=false,bool announce=true)
        {
            Verify(Application.identifier=="test.crew.expedition" && AudioListener.volume==0,
                $"isolated test preferences, volume {AudioListener.volume} before connection");
            // The two launches on one Mac share stored preferences. Keep each
            // pilot's own secret between visits, as two Macs would.
            crew.Shelf=Part+Role+".";
            crew.OpenMenu();
            Verify(crew.MenuOpen && game.AtTitle,"multiplayer menu opens at title");
            crew.Name=Role=="guest"?Visitor:Captain;
            crew.Address="127.0.0.1";
            if(continuing)
            {
                Verify(crew.CanContinue,"saved host flight available");
                crew.Continue();
            }
            else if(IsHost) crew.Host(); else crew.Join();
            yield return Wait("connected to loopback session",()=>crew.Active && !game.AtTitle && crew.Me!=null,45);
            Verify(AudioListener.volume==0,"silent after connection");
            if(crew.MenuOpen) crew.CloseMenu();
            var seed=typeof(CrewSession).GetField("seed",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(crew);
            Debug.Log($"CREW SESSION {Role} seed={seed} name={crew.Name} peer={crew.LocalPeer} terrain={ReliefMap.Revision}");
            if(IsHost && Part=="parked" && !continuing)
                crew.SetParked(new[]{new ShipRecord { Ship=ShipType.Dray.Id,Port=TestPort(),LostGear=1 }});
            if(IsHost && announce) File.WriteAllText(Path.Combine(Run,"listening"),"");
        }

        // A host can resume a landed flight before the first guest calls.
        IEnumerator LandedHost()
        {
            NetChecks.Terrain(Verify);
            const int terrain=2;
            if(IsHost)
            {
                yield return Connect(announce:false);
                // A cold windowed player can spend minutes preparing shaders after Connect.
                yield return Wait("host ready to leave on land",()=>!game.Boarding && crew.Me.Frame.Landed,240);
                var sites=LandingSite.Berths;
                crew.Disconnect();
                Verify(Journey.Shelf(Role+".Host")?.Latest?.Terrain==terrain,"the crew save keeps its original terrain");
                yield return Title();
                game.SelectTerrain(1);
                yield return Connect(continuing:true);
                Verify(sites.AsSpan().SequenceEqual(LandingSite.Berths),"continued flight keeps its original landing clearings");
                var home=LandingSite.Current;
                var epoch=LandingSite.ReservationEpoch;
                var other=new Mooring { World=home.World, East=sites[1].x, North=sites[1].y, Pose=Quaternion.identity, Buried=true };
                var moved=LandingSite.Recover(other,keepBerths:true);
                Verify(moved.East==other.East && moved.North==other.North && LandingSite.Current.Equals(home) &&
                    LandingSite.ReservationEpoch==epoch,"recovering a ship elsewhere keeps the shared terrain claims");
            }
            else
            {
                game.SelectTerrain(1);
                yield return Connect();
            }
            Verify(ReliefMap.Revision==terrain,"the continued crew returns to its saved terrain from a different title");
            yield return Wait("both pilots admitted after Continue",()=>crew.Pilots.Length==2,60);
            var captain=Find(0);
            var visitor=Find(1);
            Verify(captain.Dock!=visitor.Dock && LandingSite.Berths.Length>=LandingSite.FirstBerths &&
                !LandingSite.Blocks(visitor.Dock,captain.Frame),"guest has a clear, separate berth");
            if(RenderedLanding)
            {
                foreach(var hull in new[]{captain.Hull,visitor.Hull})
                    yield return Wait($"crowd ready for {hull} after Continue",()=>game.Throng?.Ready(Throng.Vessel(hull))==true,60);
            }
            // During boarding a lost host opens a failure screen that waits for input.
            // Only a pilot already in play returns to the title automatically.
            yield return Wait("in play before host loss",()=>!game.Boarding,120);
            yield return Sync("drop");
            if(IsHost) yield return Wait("host termination",()=>false);
            else
            {
                yield return Title();
                Verify(Journey.Terrain==1 && ReliefMap.Revision==1,"the guest returns to solo terrain 1");
                finished=true;
                Debug.Log("CREW DONE "+Role);
                Application.Quit(0);
            }
        }

        static Mooring TestPort()
        {
            var site=LandingSite.Host;
            return new Mooring { World=site.World,East=site.East+65,North=site.North,Deck=site.Deck,Pose=Quaternion.Euler(0,37,0) };
        }

        IEnumerator ParkedPair()
        {
            CrewMeter prior=null;
            int slot=crew.ParkedSlot;
            long Bytes() => crew.ParkedMeter is CrewMeter meter ? (IsHost?meter.Out:meter.In)[slot] : 0;
            for(int pass=0;pass<2;pass++)
            {
                yield return Wait("parked Dray delivered",()=>crew.ParkedMeter!=prior && Bytes()>0 && crew.MissingFoot);
                prior=crew.ParkedMeter;
                var port=TestPort();
                var place=new Heliopause.Place(port.World,port.East,port.North,port.Deck);
                var root=GameObject.Find("Remote Dray").transform;
                Verify(CrewCoordinates.Relative(crew.Berth,place,out var at,out var basis) &&
                    Vector3.Distance(root.position,at)<.02f && Quaternion.Angle(root.rotation,basis*port.Pose)<.1f,
                    "parked Dray at host berth and attitude");
                yield return new WaitForSeconds(1);
                Verify(Bytes()==83,$"parked bytes on connection {pass}: {Bytes()}");
                yield return Sync("parked"+pass);
                if(pass==0 && IsHost) crew.CutGuest();
            }
            if(IsHost) crew.SetParked(null);
            yield return Wait("empty list clears the Dray",()=>!GameObject.Find("Remote Dray") && Bytes()==95);
            yield return Sync("empty");
            if(game.Seat!=Expedition.Station.Walking) yield return Tap(Key.E);
            yield return Wait("walking",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
            if(!IsHost) Place(new Vector3(12,0,0));
            else
            {
                var port=game.CaptureFlight().Mark;
                var home=new HomeAnchor { World=port.World,East=port.East,North=port.North+25,Level=5.2f };
                Verify(Land.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor,
                    Anchor=home,Amount=2 },new Flat(),out _)==HomeRefusal.None,"home beside Swift");
                port.East+=26;
                Verify(OceanWorld.TryLand(port.World,port.East,port.North,out float deck,out var normal),"dry Dray berth");
                port.Deck=deck+LandingGear.Feet[0].y-ShipType.Dray.Gear.Feet[0].y;
                port.Pose=Quaternion.FromToRotation(Vector3.up,normal);
                Verify(crew.SavePair(new ShipRecord { Ship=ShipType.Dray.Id,Port=port,Integrity=100,Charge=900,Tanks=WaterState.Full,
                    Cargo=Array.Empty<Shipment>(),Strikes=Array.Empty<HullDamage.StrikeRecord>() }),"saved Swift with parked Dray");
            }
            yield return Wait("guest on ground beside ship",()=>Find(guest)?.Frame.Grounded==true && GameObject.Find("Remote Dray"));
            yield return Sync("at-home");
            if(IsHost)
            {
                var root=GameObject.Find("Remote Dray").transform;
                var entry=ShipType.Dray.Entry;
                Place(root.TransformPoint(new Vector3(entry.Out*(entry.Seal+1.3f),ShipType.Dray.Gear.Feet[0].y,entry.Z)));
                var door=root.TransformPoint(new Vector3(entry.Out*entry.Seal,1.2f,entry.Z));
                LookAt(door);
                yield return null;
                LookAt(door);
                yield return Wait("at Dray door",()=>game.Prompt=="E   Board Dray");
                var visitor=Find(guest);
                visitor.Aboard=host;
                game.SendMessage("Interact");
                Verify(game.Message.Contains("A guest is aboard") && crew.Active,"wait while a guest is aboard");
                visitor.Aboard=guest;
                yield return Tap(Key.E);
                Verify(!crew.Active,"host changes hull at the door: "+game.Message);
            }
            yield return Wait("new flight scene",()=>!game,60);
            yield return Swapped();
            yield return Sync("changed");
            if(IsHost) crew.Disconnect();
            yield return Title();
            yield return Sync("titles");
            if(!IsHost) yield return Wait("host continued",()=>File.Exists(Path.Combine(Run,"continued")));
            yield return Connect(continuing:IsHost,announce:false);
            if(IsHost) File.WriteAllText(Path.Combine(Run,"continued"),"");
            yield return Swapped();
        }

        IEnumerator Swapped()
        {
            yield return Wait("new crew ready",()=>FindAnyObjectByType<Expedition>() is { Crew: { Active:true }, Boarding:false },60);
            game=FindAnyObjectByType<Expedition>();
            crew=game.Crew;
            yield return Wait("Dray active and Swift parked",()=>Find(0)?.Hull==ShipType.Dray && Find(1)?.Frame.Grounded==true &&
                crew.ParkedSwift && GameObject.Find("Remote Swift") && (IsHost ? game.Hull==ShipType.Dray : GameObject.Find("Remote Dray")),60);
        }

        IEnumerator Roster()
        {
            yield return Wait("both pilots connected",()=>crew.Pilots?.Length==2,60);
            Verify(crew.Get<CrewTerrain>()!=null && crew.Get<CrewPlants>()!=null &&
                crew.Get<CrewWildlife>()!=null && crew.Get<CrewMortality>()!=null &&
                crew.Get<CrewMarine>()!=null && crew.Get<CrewGear>()!=null && crew.Get<CrewHomes>()!=null &&
                crew.Get<CrewSystems>()!=null && crew.Get<CrewDamage>()!=null &&
                crew.Get<CrewTracks>()!=null && crew.Get<CrewTrikes>()!=null && crew.Get<CrewCells>()!=null &&
                crew.Get<CrewPlaces>()!=null && crew.Get<CrewChat>()!=null,
                "world, suit, vessel and vehicle replication active on this connection");
            var leader=Array.Find(crew.Pilots,p=>p?.Name==Captain);
            var visitor=Array.Find(crew.Pilots,p=>p?.Name==Visitor);
            Verify(leader!=null && visitor!=null && leader.Peer==0 && visitor.Peer==1,
                "the host is pilot 0 and the guest is pilot 1, however often they rejoin");
            host=leader.Peer; guest=visitor.Peer;
            Verify(host!=guest && crew.LocalPeer==(IsHost?host:guest) && crew.IsHost==IsHost &&
                crew.Me.Peer==crew.LocalPeer && crew.Me.Aboard==crew.LocalPeer,"local peer owns its initial ship");
            Verify(leader.Trike==Hauls(HostHull) && visitor.Trike==Hauls(GuestHull) && game.Model.Type==(IsHost?HostHull:GuestHull),
                "ship classes match each pilot's own rig");
            Verify(leader.Hull==HostHull && visitor.Hull==GuestHull &&
                crew.Me.Hull==game.Hull && game.Hull==Fleet.Active,"every pilot is listed with the number of their ship");
            CheckShipNumbers(crew);
            // A roster can arrive before the first flight snapshot.
            yield return Wait("independent dry parking",()=>Find(host).Frame.Landed && Find(guest).Frame.Landed);
            var frame=leader.Frame;
            Verify(CrewFrame.Valid(frame),"valid captain frame");
            var deck=frame;
            deck.Grounded=deck.Outside=deck.Seated=deck.Floating=false;
            deck.Feet=deck.Walking=Vector3.zero;
            deck.Facing=Quaternion.identity;
            Verify(CrewFrame.Valid(deck),"valid pilot on deck");
            deck.Walking.x=float.NaN;
            Verify(!CrewFrame.Valid(deck),"non-finite walking velocity on deck rejected");
            deck.Walking=Vector3.zero;
            deck.Feet.z=float.PositiveInfinity;
            Verify(!CrewFrame.Valid(deck),"invalid boarding position rejected");
            deck.Feet=Vector3.zero;
            deck.Outside=true;
            deck.Stand(frame,false);
            Verify(deck.Grounded && CrewFrame.Valid(deck),"valid pilot on the ground");
            deck.Stride.x=float.NaN;
            Verify(!CrewFrame.Valid(deck),"non-finite stride on the ground rejected");
            frame.RampSlope=36;
            Verify(!CrewFrame.Valid(frame),"impossible slope rejected");
            frame.RampSlope=35;
            frame.RampProgress=float.NaN;
            Verify(!CrewFrame.Valid(frame),"non-finite stern stroke rejected");
            frame.RampProgress=1;
            frame.BayProgress=-.1f;
            Verify(!CrewFrame.Valid(frame),"negative engineering door stroke rejected");
            frame=leader.Frame;
            frame.CargoDoorProgress=1.1f;
            Verify(!CrewFrame.Valid(frame),"excess cargo door stroke rejected");
            frame=leader.Frame;
            frame.WetProgress=float.NaN;
            Verify(!CrewFrame.Valid(frame),"invalid wet door stroke rejected");
            frame=leader.Frame;
            frame.Air.CargoPressure=float.PositiveInfinity;
            Verify(!CrewFrame.Valid(frame),"invalid compartment pressure rejected");
            frame=leader.Frame;
            frame.Air.WetPressure=0;
            frame.Air.WetOxygen=100;
            Verify(!CrewFrame.Valid(frame),"oxygen in vacuum rejected");
            frame=leader.Frame;
            frame.Water.Grey+=1;
            Verify(!CrewFrame.Valid(frame),"unbalanced tank snapshot rejected");
            frame=leader.Frame;
            frame.Plumbing=0xc0;
            Verify(!CrewFrame.Valid(frame),"unknown shower preset rejected");
            Verify(leader.Frame.TargetWorld==-1 && !game.Route.DestinationSet,"a parked ship announces no destination");
            frame=leader.Frame;
            frame.InTransfer=frame.Orbit=true;
            frame.Landed=false;
            frame.TransferDuration=12;
            Verify(!CrewFrame.Valid(frame),"warp without a destination rejected");
            frame.TargetWorld=frame.World;
            frame.Altitude=ProximityFlight.OrbitHeight;
            frame.TransferDuration=12;
            frame.ArrivalLatitude=frame.Latitude;
            frame.ArrivalLongitude=frame.Longitude;
            Verify(!CrewFrame.Valid(frame),"zero-length orbital warp rejected");
            frame.ArrivalLongitude=Math.IEEERemainder(frame.Longitude+1,2*Math.PI);
            frame.ArrivalLatitude=0;
            Verify(CrewFrame.Valid(frame),"orbital warp admitted above atmosphere");
            frame.Altitude=Squall.TopFor(frame.World)-5;
            Verify(!CrewFrame.Valid(frame),"orbital warp below atmosphere rejected");
            frame.Altitude=ProximityFlight.DeepAltitude+100;
            Verify(CrewFrame.Valid(frame),"same-world return admitted in deep space");
            float separation=CrewCoordinates.Distance(Find(host).Frame,Find(guest).Frame);
            Verify(separation is >39 and <161 && leader.Dock!=visitor.Dock && leader.Frame.World==visitor.Frame.World,
                $"independent vessels at docks {leader.Dock}, {visitor.Dock} separated by {separation:F2} m");
            // Survey indexes the received positions on the next network tick.
            yield return Wait("both pilots resolve nearby wildlife to the captain and separate distant observers",()=>
                crew.Authority(guest,200)==host && crew.Authority(guest,30)==guest &&
                !crew.Nearby(host,guest,30) && crew.Nearby(host,guest,200));
            var damage=crew.Get<CrewDamage>();
            yield return Wait("both hull damage histories available",()=>
                damage.For(host)?.Revision>0 && damage.For(guest)?.Revision>0);
            if(Find(Other).Trike)
                yield return Wait("remote Dray carries a collidable trike",()=>
                    GameObject.Find($"Crew trike frame {Other}/Cargo trike")?.GetComponent<BoxCollider>()?.enabled==true);
        }

        IEnumerator SharedWeather()
        {
            var weather=game.weather;
            var panel=weather.DebugPanel;
            Verify(crew.Active && panel.Available(game)==IsHost && !game.CanTestShip,
                "only the host controls weather and neither pilot can start a test flight");
            if(IsHost)
                Verify(panel.Set(game,WeatherPreset.Rain),"host starts a shared rain cell");
            else
            {
                Verify(!panel.Set(game,WeatherPreset.Clear) && !panel.Set(game,WeatherPreset.Live),
                    "guest cannot displace or clear the host's front");
                weather.Airflow.Seek(weather.Airflow.Seconds+90,0,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            }
            yield return Wait("both vessels sample the host rain cell and clock",()=>
                panel.Selected==WeatherPreset.Rain && weather.Airflow.Rain>0 &&
                Math.Abs(weather.Airflow.Seconds-crew.WeatherTime)<.15);
            var front=crew.SharedWeather;
            var source=Find(host).Frame;
            Verify(front.Valid(crew.WeatherTime-game.EcologyTime,crew.WeatherTime) && front.World==source.World &&
                Math.Abs(front.East-source.Latitude*OceanWorld.Radius)<5 &&
                Math.Abs(front.North-source.Longitude*OceanWorld.Radius)<5,"rain centred on host berth");
            double orbital=BinarySystem.Time, age=game.EcologyTime;
            Verify(age==orbital && age>=0,"planets, growth and herds read one session clock");
            Verify(!front.Valid(front.Start+3,1e10) && !front.Valid(0,front.Start-1),
                "reject a storm that predates the session or has not started");
            var private30=new Orbit();
            private30.Advance(30*60);
            Verify(private30.Epoch>1700 && BinarySystem.Time==orbital && game.EcologyTime==age,
                "a pilot's own 30x orbit never moves the shared clock");
            yield return Sync("shared-rain");
            if(IsHost) Verify(panel.Set(game,WeatherPreset.Live),"host restores procedural weather");
            yield return Wait("shared rain cell cleared",()=>panel.Selected==WeatherPreset.Live);
            yield return Sync("live-weather");
        }

        // The suits, the vented hold and the bottles need air that nobody can breathe.
        // Every return to the title loads a new Expedition, which starts with clean air.
        void SpoilAir()
        {
            if(!PlantRun && !BoardingRun && !FreightRun && !LadderRestart && !CaveRun) FoulAir.Set(game,true);
        }

        IEnumerator Title(bool hostLost=false)
        {
            // A lost host allows 30 seconds for reconnect before the guest reloads the title.
            yield return Wait("back at title",()=>FindAnyObjectByType<Expedition>() is {AtTitle:true} e && e.Crew!=null,
                hostLost || (LandedTest && !IsHost) ? 90 : null);
            game=FindAnyObjectByType<Expedition>();
            crew=game.Crew;
            SpoilAir();
            Verify(!crew.Active && !crew.Connecting && crew.Get<CrewReplica>()==null &&
                crew.Pilots.Length==0 && !GameObject.Find(RemoteName) && !GameObject.Find($"Crew trike frame {Other}"),
                "fresh session has no stale crew or vessels");
        }

        IEnumerator ReplayedWorld()
        {
            yield return ReplayedTerrain();
            yield return ReplayedPlants();
            yield return ReplayedTread();
            yield return ReplayedHomes();
        }

        IEnumerator PersonalStorage(bool reconnect)
        {
            const int belt=6;
            // A field suit has fewer places than the grid.
            int locker=Inventory.BeltSize+Outfits.Of(Outfit.Field).Pack-1;
            if(!reconnect && !IsHost)
            {
                yield return Wait("guest can repack after returning",()=>Inventory.OnFoot(game));
                yield return Tap(Key.Tab);
                var pack=game.Pack;
                Verify(pack.Open && pack[belt]==Inventory.Tool.Grip && pack[locker]==Inventory.Tool.None &&
                    pack.BeginDrag(belt) && !pack.Drop(Inventory.Total) && pack[belt]==Inventory.Tool.Grip,
                    "invalid drag leaves personal equipment in place");
                Verify(pack.BeginDrag(belt) && pack.Drop(locker),"guest stores the multi-tool in the final pack slot");
                yield return Tap(Key.Tab);
                Verify(!pack.Open && !game.Paused,"repacking returns to the shared session");
            }
            var gear=crew.Get<CrewGear>();
            yield return Wait(reconnect?"personal inventory restored on rejoin":"both pilots see the stored multi-tool",()=>
            {
                var visitor=gear.For(guest);
                var captain=gear.For(host);
                return visitor.Valid && captain.Valid &&
                    visitor[belt]==Inventory.Tool.None && visitor[locker]==Inventory.Tool.Grip &&
                    captain[belt]==Inventory.Tool.Grip && captain[locker]==Inventory.Tool.None &&
                    game.Pack[belt]==gear.For(crew.LocalPeer)[belt] &&
                    game.Pack[locker]==gear.For(crew.LocalPeer)[locker];
            });
            yield return Sync(reconnect?"inventory-restored":"inventory-stored");
        }

        // Set up the measured positions only. All claims, handoffs and
        // payments still cross the production transport and manifest.
        void Place(Vector3 feet)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=feet;
            motor.enabled=true;
            Physics.SyncTransforms();
        }

        void LookAt(Vector3 target)
        {
            var view=Quaternion.LookRotation(target-game.eyes.transform.position).eulerAngles;
            const BindingFlags fields=BindingFlags.Instance|BindingFlags.NonPublic;
            typeof(Expedition).GetField("yaw",fields).SetValue(game,view.y);
            typeof(Expedition).GetField("pitch",fields).SetValue(game,Mathf.DeltaAngle(0,view.x));
        }

        // The visor sits forward of the neck, so turning also moves the eye.
        // Recompute the line of sight from the settled pose for small controls.
        IEnumerator AimControl(Vector3 target)
        {
            for(int i=0;i<3;i++)
            {
                LookAt(target);
                yield return null;
            }
        }

        static Shipment Box(int slot,FreightStage stage)
        {
            var hold=new CourierManifest();
            Verify(hold.Box(0),"printed an ore box");
            var box=hold[0];
            (box.Slot,box.Stage,box.Carrier)=(slot,stage,-1);
            return box;
        }

        Vector3 SharedFloor => game.ObservedHull.Floor;

        void BesideCase()
        {
            var hull=game.ObservedHull;
            var spot=game.Freight[0] is { Stage:FreightStage.Secured } job ? job.Rest : SharedFloor;
            Place(Hauls(hull) ? new Vector3(-.3f,.09f,spot.z) : new Vector3(1.45f,.06f,-3.75f));
            Verify(!game.Outside,"standing on the shared deck");
        }

        // Whoever leaves from another deck wakes up there, in the same party (CrewStay.Rouse).
        IEnumerator BackAboard()
        {
            yield return Wait("both pilots connected",()=>crew.Pilots?.Length==2,60);
            yield return Wait("returning helper wakes on the captain's deck in the same party",()=>
                crew.LocalPeer==(IsHost?host:guest) && Find(host)?.Aboard==host && Find(guest)?.Aboard==host &&
                Find(guest).Leader==host && Find(guest).InvitedBy<0 && crew.Visiting==!IsHost);
            yield return Wait("both are close enough to share the captain's animals",()=>
                crew.Nearby(host,guest,30) && crew.Authority(guest,30)==host);
        }

        IEnumerator JoinFreighter(string id)
        {
            if(Helper && crew.Me.Aboard!=Owner) Act(CrewAction.Board,Owner);
            yield return Wait("freight crew aboard",()=>Find(Handler).Aboard==Owner &&
                game.Freight!=null && game.ObservedHull==Find(Owner).Hull && game.FreightLanded);
            if(Helper)
            {
                yield return Wait("visiting exterior matches the captain",()=>
                    game.Model.transform.parent.Find(OwnerHull.Name).gameObject.activeSelf);
                Verify((game.ObservedRamp!=null)==Freighter &&
                    (game.CargoRamp==null || game.ObservedRamp!=game.CargoRamp),
                    "only the occupied vessel supplies a cargo ramp");
                Verify(game.Manifest!=game.Freight && game.Manifest.Count==0,
                    "parked ship's manifest is independent");
            }
            yield return Sync(id);
        }

        IEnumerator Freight()
        {
            yield return JoinFreighter("loading");
            if(Reverse)
            {
                if(Helper)
                {
                    var door=Engineering(game.ObservedHull);
                    Place(door.feet);
                    LookAt(door.aim);
                    yield return Wait("host sees guest's engineering door",()=>game.Prompt.Contains("Open engineering"));
                    yield return Tap(Key.E);
                }
                yield return Wait("guest captain grants host access to engineering",()=>game.Bay.Door.Aperture>.995f);
            }
            int before=game.Manifest.Credits;
            if(!Helper)
            {
                var spot=game.Ashore(new Pose(new Vector3(10,0,4),Quaternion.identity));
                Verify(game.Manifest.Box(Owner) && game.Manifest.Act(game,0,FreightAction.SetDown,Owner,-1,spot,default),
                    "captain puts an ore box outside");
            }
            yield return Wait("box on the ground",()=>game.Freight[0] is { Own:true,Stage:FreightStage.Ground });
            var order=game.Freight[0];
            int revision=order.Revision;
            string id=order.Id;
            yield return Sync("ready-to-lift");
            if(Helper)
            {
                Verify(!crew.RequestFreight(0,FreightAction.Lift) && !crew.RequestFreight(-1,FreightAction.Lift) &&
                    !crew.RequestFreight(game.Freight.Capacity,FreightAction.Lift),"aisle and invalid slot cannot lift");
                Verify(order.Spot.Locate(game,out var at),"box on this planet");
                Place(at.position+Vector3.right);
                yield return Wait("helper outside beside the box",()=>game.Outside && Find(Handler).Frame.Outside);
                Verify(crew.RequestFreight(0,FreightAction.Lift) && crew.RequestFreight(0,FreightAction.Lift),
                    "repeated lift on the same revision sent");
            }
            yield return Wait("one lift and carrier assignment",()=>game.Freight[0]?.Carrier==Handler);
            Verify(game.Freight[0].Revision==revision+1,"stale request had no effect");
            // The helper sets the case down next. A slow host has to look first.
            yield return Sync("picked");
            Verify(game.Mass.CargoKg==0,"case in helper's hand outside the ship contributes no mass");
            if(!Helper) yield return Wait("case visible in helper hand",()=>GameObject.Find("Crew "+Handler+"/Transit case"));
            if(IsHost && !Helper)
            {
                if(!game.EngineOn) yield return Tap(Key.I);
                yield return Wait("captain ready with passenger carrying",()=>game.DriveReady &&
                    game.Seat==Expedition.Station.Helm && !game.DoorOpen && game.damage.CanSeal);
            }
            yield return Sync("carrier-seen");
            yield return CaseOnGround();
            order=game.Freight[0];
            yield return Sync("collected");
            if(Helper)
            {
                Verify(!crew.RequestFreight(0,FreightAction.Secure),"outside avatar cannot secure through the hull");
                BesideCase();
                yield return AimControl(SharedFloor);
                yield return Wait("crew can set the case on deck",()=>game.Prompt.Contains("Set down"));
                yield return Tap(Key.E);
            }
            yield return Wait("captain and helper see secured case",()=>game.Freight[0]?.Stage==FreightStage.Secured);
            Verify(game.Mass.CargoKg==order.Kilograms,"both account for a single secured case");
            yield return Sync("secured");
            if(Helper) Verify(crew.RequestFreight(0,FreightAction.Release),"helper removes case for departure test");
            yield return Wait("helper carrying again",()=>game.Freight[0]?.Carrier==Handler);
            Verify(game.Mass.CargoKg==order.Kilograms,"unlatching a case on deck preserves total cargo mass");
            yield return Sync("carrying");
            yield return StrapFreight(order);
            if(Reverse)
            {
                if(Helper) Act(CrewAction.Return,Handler);
                yield return Wait("helper returns to own ship",()=>Find(Handler).Aboard==Handler);
            }
            else if(Helper)
            {
                Debug.Log($"CREW LINK {Role} leaving {crew.DepartureLink(Owner)}");
                crew.Disconnect();
                yield return Title();
            }
            else yield return Wait("helper connection closed",()=>crew.Pilots.Length==1);
            if(!Helper) yield return Wait("orphaned case automatically returned",()=>
                game.Manifest[0]?.Id==id && game.Manifest[0].Stage==FreightStage.Secured && game.Manifest[0].Carrier<0);
            yield return Sync("recalled");
            if(!Reverse)
            {
                if(Helper) yield return Connect();
                yield return BackAboard();
                if(Part=="") yield return ReplayedWorld();
            }
            yield return JoinFreighter("again");
            yield return Wait("same box after return",()=>game.Freight[0]?.Id==id &&
                game.Freight[0].Stage==FreightStage.Secured);
            Verify(game.Manifest.Credits==before,"handling cargo leaves both balances alone");
        }

        // Clean air on Vesper takes the guest's visor off and foul air puts it
        // back, and the captain sees both happen.
        IEnumerator Unmask()
        {
            MeshRenderer Head() => GameObject.Find("Crew "+guest)?.GetComponentInChildren<BubbleHelmet>()?.Head;
            var gear=crew.Get<CrewGear>();
            if(IsHost) yield return Wait("captain sees the guest's shut visor",()=>gear.Sealed(guest) && Head() && !Head().enabled);
            yield return Sync("visor-shut");
            // Rain can keep the glass down even while the guest breathes outside air.
            var panel=game.weather.DebugPanel;
            if(IsHost) Verify(panel.Set(game,WeatherPreset.Clear),"host clears the sky over the ramp");
            yield return Wait("clear sky at the ramp",()=>panel.Selected==WeatherPreset.Clear && game.weather.LocalAir.Rain==0);
            FoulAir.Set(game,false);
            if(!IsHost)
            {
                yield return Wait("the guest breathes Vesper's air",()=>!game.OnSuit && game.OpenAir);
                yield return Wait("the guest's visor is up",()=>game.Visor.Worn==0);
            }
            else yield return Wait("captain sees the guest's face",()=>!gear.Sealed(guest) && Head() && Head().enabled);
            yield return Sync("visor-up");
            FoulAir.Set(game,true);
            if(!IsHost) yield return Wait("the guest's visor is shut",()=>game.OnSuit && game.Visor.Worn==1);
            else yield return Wait("captain sees it shut",()=>gear.Sealed(guest) && Head() && !Head().enabled);
            yield return Sync("visor-down");
            if(IsHost) Verify(panel.Set(game,WeatherPreset.Live),"host restores procedural weather");
            yield return Wait("live weather at the ramp",()=>panel.Selected==WeatherPreset.Live);
        }

        IEnumerator Depart()
        {
            if(Helper)
            {
                Place(AtHatch(game.ObservedHull,1.4f));
                LookAt(game.steps.HatchBounds.center);
                yield return Wait("guest can vent the cabin",()=>game.steps.CanOpen && game.Prompt.Contains("Open hatch"));
                yield return Tap(Key.E);
                Place(Forward(game.ObservedHull));
            }
            else
            {
                if(game.Seat!=Expedition.Station.Helm)
                    typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic)
                        .Invoke(game,new object[]{Expedition.Station.Helm});
                if(!game.EngineOn) yield return Tap(Key.I);
                yield return Wait("drive available for warp",()=>game.DriveReady);
            }
            // Dray vents only her lock. Her captain keeps the air of the cab.
            yield return Wait("cabin vented with passenger inside",()=>game.HatchAperture>.96f && game.OnSuit==(Helper || !Hauls(game.ObservedHull)));
            // Stay in reach until the hatch opens. In orbit the draught
            // can pull a standing passenger out of the Kestrel's aft aisle.
            var station=Freighter ? Forward(OwnerHull) : OwnerHull.Deck.Spawn;
            if(Helper && !Freighter) Place(station);
            yield return Sync("vented");
            if(!Helper)
            {
                // Place only the departure orbit. Both jumps and the dropout
                // below run through normal controls, route and crew updates.
                int world=OceanWorld.World, destination=BinarySystem.Next(world);
                var radial=Unity.Mathematics.math.normalize(BinarySystem.Separation(world,destination,BinarySystem.Time));
                var orbit=new Orbit(Math.Atan2(radial.z,radial.y)+.2,Math.Asin(radial.x),world);
                typeof(Expedition).GetProperty(nameof(game.Path)).SetValue(game,orbit);
                typeof(Expedition).GetProperty(nameof(game.InOrbit)).SetValue(game,true);
                yield return ClickWorld(destination);
                if(game.GearDown) yield return Tap(Key.L);
                yield return Wait("orbital gear stowed",()=>!game.GearDown && Find(Owner).Frame.Orbit);
                yield return Wait("captain sees the passenger clear of the hatch",()=>{
                    var passenger=Find(Handler);
                    return passenger.Aboard==Owner && passenger.Frame.Rail==0 &&
                        Vector3.Distance(passenger.Frame.Feet,station)<1 && !game.CrewOutside;
                });
                Debug.Log($"CREW LINK J press outside={game.CrewOutside} "+string.Join("; ",Array.ConvertAll(crew.Pilots,
                    p=>$"{p.Peer} aboard={p.Aboard} seated={p.Frame.Seated} outside={p.Frame.Outside} floating={p.Frame.Floating} rail={p.Frame.Rail} feet={p.Frame.Feet}")));
                yield return Tap(Key.J);
                Verify(game.Route.Assisting && game.Message=="HATCH OPEN" && game.SideHatchOpen,
                    "J says once that the hatch is open and turns to the course, "+game.Message);
                yield return Tap(Key.J);
                Verify(!game.Route.Assisting && !game.Route.Active,"J again cancels the turn");
            }
            yield return Sync("refused");
        }

        IEnumerator Transit()
        {
            yield return OpenWarp();
            if(!Helper)
            {
                Verify(game.SealDoors(),"captain starts sealing ship for warp");
                yield return Wait("ready for warp",()=>game.DoorsLocked && !game.DoorOpen && game.seal.enabled);
                yield return Sync("plotted");
                yield return Jump();
            }
            else
            {
                yield return Wait("passenger reads the range to the world the captain clicked",()=>game.InOrbit && !game.Route.Active &&
                    game.Route.DestinationSet && game.Route.TargetWorld==BinarySystem.Next(game.Path.World) &&
                    game.Route.DistanceKm>1000 && game.Route.Target.sqrMagnitude>.9f);
                yield return Sync("plotted");
            }
            yield return Wait("both pilots see outbound warp",()=>game.Route.Active && game.Route.Progress>.04f);
            Verify(game.DoorsLocked && !game.DoorOpen && game.Route.DestinationSet && game.Route.TargetWorld!=game.Path.World,
                "both pilots see a sealed cabin during interplanetary warp");
            yield return Exchange("warp deck",ChatText.Ship,true);
            yield return Exchange("warp near",ChatText.Nearby,true);
            Verify(game.Route.Active && double.IsInfinity(Chat.Apart(host,guest)),"both were still in the warp, where nobody has a place");
            yield return Sync("transit");
            if(!Helper) yield return Tap(Key.J);
            yield return Wait("J drops both pilots into free flight",()=>!game.Route.Active && game.InOrbit &&
                game.Route.InTransitSpace && Find(Owner).Frame.Orbit && !Find(Owner).Frame.InTransfer,5);
            var release=Find(Owner).Frame;
            Verify(game.Path.World==release.World && Math.Abs(game.Path.Altitude-release.Altitude)<500 &&
                game.Path.Speed<2500 && game.Route.CanSelect(game.Path.World) && game.DoorsLocked,
                $"same primary at release, altitude {game.Path.Altitude:F1} m, speed {game.Path.Speed:F1} m/s");
            yield return Sync("free");
            if(!Helper)
            {
                Verify(game.Route.Select(game.Path.World),"pilot selects own primary from deep space");
                yield return Jump();
            }
            yield return Wait("passenger follows the new same-primary warp",()=>game.Route.Active &&
                game.Route.TargetWorld==game.Path.World && game.Route.Progress>.001f);
            yield return Sync("homebound");
        }

        // A passenger walks off the stern of a ship that hovers high up. Both see the
        // fall, and nobody is left on the ground below.
        IEnumerator StepOutAloft(int host)
        {
            if(!Hauls(Find(host).Hull)) yield break;
            int guest=IsHost?Other:crew.LocalPeer;
            if(IsHost) { KeyState(); yield return Tap(Key.G); }
            yield return Wait("the stern opens in flight",()=>game.ObservedRamp?.Open==true,40);
            yield return Sync("aloft-open");
            var seat=game.Seat;
            var stood=game.transform.position;
            if(!IsHost)
            {
                if(seat!=Expedition.Station.Walking)
                {
                    Take(Expedition.Station.Walking);
                    yield return Wait("the passenger stands up",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
                }
                Place(new Vector3(0,-.95f,-13.2f));
                LookAt(new Vector3(0,1.2f,-60));
                KeyState(Key.W);
            }
            yield return Wait("the passenger has left the ship",()=>Find(guest).Frame is { Floating:true, Outside:true } body && body.Feet.y< -12,25);
            if(!IsHost) { KeyState(); Verify(game.Fall.State==Overboard.Phase.Falling && game.Crew.Visiting,"falling beside a ship they are a guest of"); }
            yield return Sync("aloft-fell");
            yield return Wait("the emergency return has them aboard again",()=>Find(guest).Frame is { Floating:false, Outside:false } body && body.Feet.y>-1 && Find(guest).Aboard==host,60);
            if(!IsHost)
            {
                if(seat!=Expedition.Station.Walking) Take(seat);
                else Place(stood);
            }
            yield return Sync("aloft-back");
            // As it was found, shut and locked.
            if(IsHost) Verify(game.SealDoors(),"captain seals the ship again");
            yield return Wait("the stern is shut",()=>game.ObservedRamp.Safe,20);
        }

        // Place only the departure orbit. The jumps and dropouts themselves run
        // through normal controls, route and crew updates.
        void Outbound()
        {
            int world=OceanWorld.World, destination=BinarySystem.Next(world);
            var radial=Unity.Mathematics.math.normalize(BinarySystem.Separation(world,destination,BinarySystem.Time));
            var orbit=new Orbit(Math.Atan2(radial.z,radial.y)+.2,Math.Asin(radial.x),world);
            typeof(Expedition).GetProperty(nameof(game.Path)).SetValue(game,orbit);
            typeof(Expedition).GetProperty(nameof(game.InOrbit)).SetValue(game,true);
            Verify(game.Route.Select(destination),"outbound destination selected");
        }

        // A warp with the stern open. What is loose in the hold goes for both of
        // them, and the passenger who stands there ends at the sill on a line.
        IEnumerator OpenWarp()
        {
            if(!Hauls(Find(Owner).Hull)) yield break;
            float sill=ShipType.Dray.Aft.Landing.z;
            int loose=-1;
            var ledger=game.Cells.Ledger;
            var kept=game.Manifest.Snapshot();
            int credits=game.Manifest.Credits;
            if(IsHost)
            {
                var spare=ledger.At(CellPlace.Dock,Owner,1) ?? ledger.At(CellPlace.Dock,Owner,0);
                Verify(ledger.Take(spare.Id,spare.Revision,Owner) && ledger.SetDown(spare.Id,spare.Revision,Owner,
                    new FuelCell { Place=CellPlace.Deck,Ship=Owner,Position=new Vector3(1.2f,.12f,-1.5f) }),"a spare cell stands loose in the hold");
            }
            FuelCell Loose() { foreach(var cell in ledger.All) if(cell.Place==CellPlace.Deck && cell.Ship==Owner) return cell; return null; }
            yield return Wait("both see the loose cell",()=>Loose()!=null);
            loose=Loose().Id;
            if(!Helper)
            {
                var carried=Box(1,FreightStage.Carried);
                carried.Carrier=Handler;
                Verify(game.Manifest.Restore(new[]{Box(0,FreightStage.Secured),carried},credits),"one case racked and one in the passenger's hands");
            }
            yield return Wait("both see the case in hand",()=>game.Freight.Count==2 && game.Freight[1]?.Carrier==Handler);
            if(Helper) Place(new Vector3(.9f,.06f,-5.4f));
            else { yield return Tap(Key.G); Verify(game.Venting || game.RampRequested,"G lets the hold's air out, "+game.Message); }
            yield return Wait("the stern is open",()=>game.ObservedRamp?.Open==true,40);
            yield return Sync("stern-open");
            Verify(!Helper || game.transform.position.z>-6.5f,$"the passenger still stands in the hold at {game.transform.position:F1}");
            if(!Helper)
            {
                game.Route.Observe(game.Path,game.Attitude);
                game.StopTurn(Quaternion.LookRotation(game.Route.Target));
                yield return null;
                yield return Tap(Key.J);
                Verify(game.Route.Active && game.RampRequested,$"warp begins with the stern open, {game.Message}");
            }
            yield return Wait("warp seen aboard",()=>game.Route.Active);
            yield return Wait("the loose cell is lost for both",()=>ledger.Find(loose)?.Place==CellPlace.Lost);
            yield return Wait("the case in hand is lost for both and the racked one is not",()=>game.Freight.Count==1 && game.Freight[0]?.Stage==FreightStage.Secured);
            yield return Wait("whoever held the case is told where it went",()=>!Helper || game.Message.StartsWith("Out of your hands"),5);
            yield return Wait("the passenger is held at the sill",()=>Find(Handler).Frame.Rail==(int)Lifeline.Rail.Stern && Find(Handler).Frame.Feet.z<sill-.1f,8);
            for(float t=0;t<4;t+=Time.deltaTime) yield return null;
            var body=Find(Handler).Frame;
            Verify(body.Feet.z<sill+1.1f && body.Feet.z>sill-2.4f && !body.Floating && game.Recovery==0,$"and stays there, feet {body.Feet:F1}, {game.Message}");
            Verify(ledger.Count(CellPlace.Bay,Owner)==2,"fitted cells stay in the trike");
            yield return Sync("swept");
            if(!Helper)
            {
                yield return Tap(Key.J);
                yield return Wait("captain leaves warp",()=>!game.Route.Active && game.InOrbit);
            }
            if(Helper) Place(Forward(game.ObservedHull));
            yield return Wait("the passenger is forward",()=>Mathf.Abs(Find(Handler).Frame.Feet.z-Forward(game.ObservedHull).z)<1.2f && Find(Handler).Frame.Rail==0);
            if(!Helper)
            {
                Verify(game.SealDoors(),"captain shuts the stern");
                yield return Wait("shut",()=>!game.DoorOpen,20);
                game.UnlockDoors();
                game.Manifest.Restore(kept,credits);
                Outbound();
            }
            yield return Wait("both are on course again",()=>!game.DoorOpen && !game.Route.Active && game.Route.DestinationSet);
            yield return Sync("restowed");
        }

        // The captain owns limit, boost and cruise. The passenger must see each
        // as the same limit, speed and engine load.
        IEnumerator CheckDrive(int host)
        {
            double latitude=game.Local.Latitude,longitude=game.Local.Longitude,height=game.Local.Position.y;
            var pose=game.Rotation;
            float Speed() => Find(host).Frame.Velocity.magnitude;
            if(IsHost)
            {
                game.Local.ManualEntry(latitude,longitude,height+400,Vector3.zero);
                game.SetLimiter(Expedition.LimiterAt(40));
                KeyState(Key.W);
            }
            yield return Wait("both pilots see W hold the captain's 40 m/s limit",()=>Mathf.Abs(Speed()-40)<2 &&
                game.LimitText=="40 M/S" && Mathf.Abs(game.PilotSpeed-40)<3);
            Verify(Mathf.Abs(game.Output-Find(host).Frame.Output)<.1f && game.Output>.1f,$"both hear engine load {game.Output:F2}");
            yield return Sync("limited");
            if(IsHost) KeyState(Key.W,Key.LeftShift);
            yield return Wait("both pilots see the boost pass the limit",()=>Speed()>70 && game.PilotSpeed>70);
            Verify(game.Boosting==IsHost,"boost belongs to the captain's machine");
            yield return Sync("boosted");
            if(IsHost)
            {
                KeyState();
                game.HelmAction("Cruise");
            }
            yield return Wait("boost ends at the limit",()=>Mathf.Abs(Speed()-40)<2 && Mathf.Abs(game.PilotSpeed-40)<3);
            yield return new WaitForSecondsRealtime(2);
            Verify(Mathf.Abs(game.PilotSpeed-40)<3 && game.Cruising==IsHost,$"cruise carries both on at {game.PilotSpeed:F1} m/s with no key held");
            yield return Sync("cruised");
            if(IsHost) KeyState(Key.X);
            yield return Wait("X stops the ship for both",()=>Speed()<1 && game.PilotSpeed<1 && Find(host).Frame.Holding);
            yield return StepOutAloft(host);
            if(IsHost)
            {
                KeyState();
                game.SetLimiter(1);
                game.StopTurn(pose);
                game.Local.ManualEntry(latitude,longitude,height,Vector3.zero);
            }
            yield return Wait("the open limit reaches the passenger",()=>game.LimitText=="MAX" && game.Local.Position.y<height+20);
            yield return Sync("driven");
        }

        // The passenger steps out in orbit. The captain sees them on their line,
        // cannot fly or shut the door on them, and gets the ship back afterwards.
        IEnumerator Outside()
        {
            if(Helper)
            {
                yield return Wait("passenger is in orbit too",()=>game.InOrbit && game.SideHatchOpen);
                Place(PastSill(game.ObservedHull));
                yield return Wait("line clips on before the edge",()=>game.Walk.Holds(Lifeline.Rail.Hatch) && game.Outside);
                game.Walk.Begin(Off(game.ObservedHull,2,.2f,.3f));
                yield return Wait("passenger drifts out",()=>game.Walk.Floating && game.Walk.Line.Way>7);
            }
            else
            {
                yield return Wait("captain sees the passenger adrift on a line",()=>{
                    var body=Find(Handler).Frame;
                    return body.Floating && body.Outside && body.Rail==(int)Lifeline.Rail.Hatch && body.Line>6 && GameObject.Find("Lifeline");
                });
                // Every way to leave somebody behind, with the keys a pilot has.
                var pace=game.Path.LocalVelocity;
                var course=game.Rotation;
                foreach(var keys in new[]{new[]{Key.W},new[]{Key.W,Key.LeftShift},new[]{Key.Space},new[]{Key.X},new[]{Key.LeftArrow},
                    new[]{Key.Z},new[]{Key.H},new[]{Key.J},new[]{Key.T},new[]{Key.R}})
                {
                    typeof(Expedition).GetField("notice",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,"");
                    KeyState(keys);
                    yield return null;
                    for(float t=0;t<.25f;t+=Time.deltaTime) yield return null;
                    string told=game.Message;
                    bool still=!game.Boosting && !game.Cruising && !game.Holding && !game.Leveling && game.Warp==1 &&
                        !game.Route.Active && !game.Route.Assisting && game.FlightInput==Vector3.zero;
                    KeyState();
                    yield return null;
                    Verify(still && told=="DRIVES LOCKED   CREW OUTSIDE",$"{string.Join("+",keys)} moves nothing with a passenger outside and says so, {told}");
                }
                Verify(game.CrewOutside && Quaternion.Angle(course,game.Rotation)<1 && (game.Path.LocalVelocity-pace).magnitude<20 &&
                    !game.SealDoors() && game.SideHatchOpen,"the ship only coasts and the hatch stays open for a passenger outside");
            }
            yield return Sync("overside");
            if(Helper)
            {
                KeyState(Key.F);
                yield return Wait("passenger hauls back through the hatch",()=>!game.Walk.Floating && !game.Outside,40);
                KeyState();
                Verify(game.Recovery==0 && game.Feet.Grounded | game.Feet.Falling<1,"home on foot without a rescue");
                Place(Forward(game.ObservedHull));
            }
            yield return Wait("both see the passenger inside again",()=>!Find(Handler).Frame.Floating && !Find(Handler).Frame.Outside && Find(Handler).Frame.Rail==0);
            // Nobody asked for it to close, so it stands open for both until the captain shuts it.
            yield return new WaitForSeconds(3);
            Verify(game.HatchRequested,"the hatch stays open behind the passenger");
            yield return Sync("still-open");
            if(!Helper) typeof(Expedition).GetMethod("RequestHatch",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(game,new object[]{false});
            yield return Wait("hatch shut by hand",()=>!game.SideHatchOpen);
            yield return Sync("inside-again");
            yield return BothOutside();
        }

        void LastAir()
        {
            game.Pack.Draw(game.Pack.Reserve);
            typeof(Expedition).GetField("suitSeconds",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,110d);
        }

        static int Lines()
        {
            int n=0;
            foreach(var t in FindObjectsByType<Transform>()) if(t.name=="Lifeline") n++;
            return n;
        }

        void Take(Expedition.Station seat) => typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic)
            .Invoke(game,new object[]{seat});

        // Out of the hatch on a line, with a push.
        IEnumerator StepOut(Vector3 push,Lifeline.Rail rail=Lifeline.Rail.Hatch)
        {
            Place(rail==Lifeline.Rail.Stern?new Vector3(0,.06f,game.ObservedHull.Aft.Doorway.z-.25f):PastSill(game.ObservedHull));
            yield return Wait("own line clips on",()=>game.Walk.Holds(rail) && game.Outside);
            game.Walk.Begin(push);
        }

        // Two lines from one rail, an impatient passenger, and a captain who
        // reads the map and names a place out there with keys held down.
        IEnumerator BothOutside()
        {
            yield return Wait("the cabin is full again",()=>game.Atmosphere.Pressure(game.ObservedHull.Air.Entry)>95 && !game.OnSuit,60);
            yield return Sync("refilled");
            if(Helper)
            {
                Place(AtHatch(game.ObservedHull,1.4f));
                LookAt(game.steps.HatchBounds.center);
                yield return Wait("passenger may open the hatch in orbit",()=>game.Prompt.Contains("Open the hatch"));
                yield return Tap(Key.E);
                yield return Wait("passenger is told that the air is going out",()=>game.Prompt.Contains("Venting"),5);
                yield return Tap(Key.E);
                yield return Wait("the hatch is open",()=>game.HatchAperture>.99f,30);
                Verify(!game.Outside && !game.Walk.Floating && game.transform.position.x*game.ObservedHull.Entry.Out<2.2f,
                    $"pressing twice throws no passenger out, feet {game.transform.position:F2}");
            }
            else
            {
                yield return Wait("the hatch moves",()=>game.HatchRequested,30);
                float left=game.Atmosphere.Pressure(game.ObservedHull.Air.Entry);
                Verify(left<5,$"the captain's hatch waits for the valve whatever a passenger presses, {left:F0} kPa left");
                yield return Wait("the hatch is open",()=>game.HatchAperture>.99f,30);
            }
            yield return Sync("space-open");
            if(Helper)
            {
                LastAir();
                yield return Wait("passenger warned about the open door",()=>game.Message.Contains("Suit air low"),5);
                Debug.Log($"CREW PASS {Role} {game.Message} ({game.SuitSeconds:F1} s)");
            }
            yield return Wait("the ship shuts itself for a passenger out of air",()=>!game.SideHatchOpen);
            yield return Wait("the passenger breathes cabin air again",()=>!game.OnSuit,60);
            Verify(!game.Lost && (!Helper || game.SuitSeconds>70),$"with {game.SuitSeconds:F0} s left in the suit");
            if(Helper) typeof(Expedition).GetField("suitSeconds",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,600d);
            yield return Sync("breathing");
            if(!Helper) Verify(game.OpenToSpace(),"captain opens the hatch from the helm for another trip");
            yield return Wait("the hatch is open again",()=>game.HatchAperture>.99f,40);
            yield return Sync("open-again");
            if(!Helper)
            {
                Take(Expedition.Station.Walking);
                yield return Wait("captain stands up",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
                yield return StepOut(Off(game.ObservedHull,1.8f,.3f,.9f));
            }
            yield return Wait("captain is outside",()=>Find(Owner).Frame.Floating);
            yield return Sync("captain-out");
            if(Helper) yield return StepOut(Off(game.ObservedHull,2,.1f,-.7f));
            yield return Wait("each sees the other on a second line",()=>game.Walk.Floating && Find(Other).Frame.Floating &&
                Find(Other).Frame.Rail==(int)Lifeline.Rail.Hatch && Find(Other).Frame.Line>5 && Lines()==2);
            if(!Helper)
            {
                float thrust=game.Walk.Thrust;
                yield return Tap(Key.M);
                Verify(game.Map.Open && !game.Paused,"M opens the map while floating");
                KeyState(Key.W,Key.F,Key.LeftShift);
                yield return new WaitForSeconds(.5f);
                Verify(game.Walk.Floating && !game.Walk.Hauling && game.Walk.Thrust==thrust,"keys held over the map move nobody");
                KeyState(); yield return null;
                yield return Tap(Key.K);
                Verify(game.Map.Naming,"K marks the place below and asks for a name");
                foreach(char c in "Far wreck")
                {
                    InputSystem.QueueTextEvent(keys,c);
                    InputSystem.Update();
                    yield return null;
                }
                KeyState(Key.F,Key.Space);
                yield return new WaitForSeconds(.4f);
                Verify(game.Map.Naming && game.Walk.Floating && !game.Walk.Hauling && game.Walk.Thrust==thrust,"typing a name pulls no line and spends no air");
                KeyState(); yield return null;
                yield return Tap(Key.Enter);
                int world=OceanWorld.World,last=game.Map.SurfacePinCount(world)-1;
                Verify(!game.Map.Naming && game.Map.Place(world,last).Name=="Far wreck","the place has its name, "+game.Map.Place(world,last).Name);
                game.Map.Delete(game,world,last);
                yield return Tap(Key.M);
                Verify(!game.Map.Open && game.Walk.Floating && !game.Feet.Grounded,"the map closes on a pilot who still floats");
            }
            yield return Sync("map-read");
            if(!Helper)
            {
                KeyState(Key.F);
                yield return Wait("captain hauls in past the other line",()=>!game.Walk.Floating && !game.Outside,45);
                KeyState();
                Verify(game.Recovery==0,"captain is home without a rescue");
                Place(Forward(game.ObservedHull));
                yield return new WaitForSeconds(1.5f);
                Verify(game.HatchRequested && game.SideHatchOpen && game.CrewOutside,"the hatch waits for the one still outside");
                Take(Expedition.Station.Helm);
                yield return null;
                yield return Tap(Key.W);
                Verify(game.Message.StartsWith("DRIVES LOCKED") && game.FlightInput==Vector3.zero,"the helm is still locked, "+game.Message);
            }
            yield return Sync("captain-in");
            if(Helper)
            {
                KeyState(Key.F);
                yield return Wait("passenger hauls in last",()=>!game.Walk.Floating && !game.Outside,45);
                KeyState();
                Verify(game.Recovery==0,"passenger is home without a rescue");
                Place(new Vector3(0,.06f,-2.8f));
            }
            yield return Wait("the last passenger is aboard",()=>!Find(Handler).Frame.Outside && Find(Handler).Frame.Rail==0,60);
            yield return Wait("nobody's line is left behind",()=>Lines()==0);
            yield return Sync("both-in");
        }

        // The passenger is on a line when a machine goes away.
        IEnumerator LostOutside()
        {
            bool aft=Hauls(Find(Owner).Hull);
            if(!Helper)
            {
                yield return Tap(Key.J);
                yield return Wait("captain leaves warp",()=>!game.Route.Active && game.InOrbit);
                typeof(Expedition).GetProperty(nameof(game.Path)).SetValue(game,new Orbit(.2,.1,OceanWorld.World));
                yield return null;
                game.UnlockDoors();
                yield return Wait("the route is over",()=>!game.Route.Active,60);
                game.OpenToSpace(aft?ShipAir.Room.Cargo:ShipAir.Room.Cabin);
            }
            yield return Wait("ship open for the last trip",()=>(aft?game.ObservedRamp?.Open==true:game.HatchAperture>.99f) && !game.Route.Active,40);
            if(Helper) yield return StepOut(aft?new Vector3(.3f,.2f,-2.2f):Off(game.ObservedHull,2,.2f,.4f),aft?Lifeline.Rail.Stern:Lifeline.Rail.Hatch);
            yield return Wait("passenger is adrift",()=>Find(Handler).Frame.Floating && Find(Handler).Frame.Line>6 &&
                Find(Handler).Frame.Rail==(int)(aft?Lifeline.Rail.Stern:Lifeline.Rail.Hatch) && Lines()==1);
            yield return Sync("overboard");
            // In one of the pairs the guest goes first, in the others the host.
            if(!Matched) yield break;
            if(!IsHost)
            {
                crew.Disconnect();
                yield return Title();
                Verify(!game.Walk.Floating && Lines()==0,"leaving the session from the end of a line ends in a fresh ship");
            }
            else
            {
                yield return Wait("the passenger is gone",()=>crew.Pilots.Length==1);
                yield return Wait("nobody is waited for",()=>!game.CrewOutside && Lines()==0,20);
                // Doors stay as they were left, so the captain shuts this one.
                Verify(game.DoorOpen && game.SealDoors(),"captain shuts the ship after them");
                yield return Wait("the ship is shut",()=>!game.DoorOpen,20);
                if(!game.EngineOn) { yield return Tap(Key.I); yield return Wait("drive runs",()=>game.DriveReady); }
                yield return Tap(Key.Z);
                Verify(game.Cruising,"cruise can be set again, "+game.Message);
                yield return Tap(Key.Z);
                KeyState(Key.W);
                yield return null;
                yield return null;
                Verify(game.FlightInput.z>0 && !game.Cruising,$"the drives answer again, input {game.FlightInput}, {game.Message}");
                KeyState();
            }
            yield return Sync("vanished");
            if(!IsHost) yield return Connect();
            yield return Wait("both connected once more",()=>crew.Pilots?.Length==2,60);
        }

        // The captain never opens the map. The passenger's frame has to follow
        // the click all the same.
        IEnumerator ClickWorld(int world)
        {
            var mouse=Mouse.current ?? InputSystem.AddDevice<Mouse>();
            var way=game.Path.Local(BinarySystem.Separation(game.Path.World,world,game.Path.Epoch)-game.Path.RelativePosition).normalized;
            game.StopTurn(Quaternion.LookRotation(way)*Quaternion.Euler(0,8,0));
            KeyState(Key.LeftAlt);
            // A fast pointer travels up to 4.25 times as far as the mouse.
            for(int i=0;i<90;i++)
            {
                yield return null;
                Vector2 disc=game.eyes.WorldToScreenPoint(game.eyes.transform.position+Quaternion.Inverse(game.Rotation)*way*100);
                var rest=disc-game.pointer.Cursor;
                if(rest.magnitude<2) break;
                InputSystem.QueueStateEvent(mouse,new MouseState{delta=rest*.2f});
                InputSystem.Update();
            }
            InputSystem.QueueStateEvent(mouse,new MouseState());
            InputSystem.Update();
            yield return null;
            Verify(game.pointer.Pointed==world,$"the captain points at {OceanWorld.Name(world)} through the glass, pointed {game.pointer.Pointed} of {game.pointer.Seen} at {game.pointer.Cursor}");
            InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState());
            InputSystem.Update();
            yield return null;
            KeyState();
            Verify(!game.Map.Open && game.Route.DestinationSet && game.Route.TargetWorld==world,"a click sets the destination without the map");
        }

        IEnumerator Jump()
        {
            game.Route.Observe(game.Path,game.Attitude);
            game.StopTurn(Quaternion.LookRotation(game.Route.Target));
            yield return null;
            yield return Tap(Key.J);
            Verify(game.Route.Active,game.Route.Active?"J began warp with the cabin sealed":"Warp failed, "+game.Message);
        }

        IEnumerator Plumbing()
        {
            var aisle=game.transform.position;
            if(!IsHost)
            {
                Place(new(-2,.04f,4.106f));
                yield return AimControl(Array.Find(KestrelPlates.All,p=>p.name=="Sink").center);
                yield return Wait("guest reaches galley tap",()=>game.Target?.StartsWith("Tap")==true);
                // Both requests are based on the same observed valve state.
                crew.CabinControl(true);
                crew.CabinControl(true);
            }
            yield return Wait("one shared tap open and drawing from the owner's tank",()=>
                game.systems.IsOn("Tap") && game.systems.Water.Grey>.01);
            yield return Sync("drawing");
            if(!IsHost) yield return Tap(Key.E);
            yield return Wait("both players see the tap close",()=>!game.systems.IsOn("Tap") &&
                Find(host).Frame.Water.Valid && (Find(host).Frame.Plumbing&1)==0);
            Verify(Math.Abs(game.systems.Water.Grey-Find(host).Frame.Water.Grey)<.0001 &&
                Find(guest).Frame.Water.Fresh==WaterState.FreshCapacity,
                "water usage stays on the occupied ship");
            if(!IsHost)
            {
                Place(new(0,.04f,-2.69f));
                yield return AimControl(KestrelPlates.Washroom[0].position);
                yield return Wait("guest can open the utility room",()=>game.Target?.StartsWith("Open utility room")==true);
                yield return Tap(Key.E);
            }
            yield return Wait("utility room open on both pilots",()=>game.joinery.WetAperture>.999f);
            yield return Sync("wet-open");
            if(!IsHost)
            {
                yield return Wait("guest can shut the utility room",()=>game.Target?.StartsWith("Close utility room")==true);
                yield return Tap(Key.E);
            }
            yield return Wait("utility room sealed for the stern check",()=>game.joinery.WetAperture==0);
            if(!IsHost) Place(aisle);
            yield return Sync("wet-closed");
        }

        IEnumerator Stern()
        {
            var aisle=game.transform.position;
            bool hauls=Hauls(game.ObservedHull);
            var door=Engineering(game.ObservedHull);
            Verify(hauls ? game.ObservedRamp is { Safe:true } : game.ObservedRamp==null,"both pilots see a sealed stern, or none");
            if(!IsHost)
            {
                Verify(game.CargoRamp==null || game.ObservedRamp!=game.CargoRamp,
                    "parked stern is separate from the borrowed hull");
                if(hauls)
                {
                    // A visitor arrives in her lock, a hand from two doors.
                    Place(new(.7f,.06f,-1.5f));
                    LookAt(game.eyes.transform.position+Vector3.back*10);
                    yield return null;
                }
                Verify(!crew.RequestRamp() && !crew.RequestEngineeringDoor() && !crew.RequestCargoDoor(),
                    "controls out of reach do nothing");
                Place(door.feet);
                LookAt(door.aim);
                yield return Wait("guest can aim at engineering door",()=>game.Prompt.Contains("Open engineering"));
                Verify(game.Prompt.Contains("F   Stay open"),"the door says that it stays open");
                yield return Tap(Key.F);
                yield return Wait("the guest's F reaches the prompt",()=>game.Prompt.Contains("F   Close behind me"));
            }
            yield return Wait("both pilots see the setting",()=>game.ClosesBehind(ShipAir.Control.Engineering));
            yield return Sync("habit");
            if(!IsHost) yield return Tap(Key.F);
            yield return Wait("and see it taken back",()=>!game.ClosesBehind(ShipAir.Control.Engineering));
            if(!IsHost) yield return Tap(Key.E);
            yield return Wait("both pilots see the engineering passage open",()=>game.Bay.Door.Aperture>.995f);
            yield return Sync("engineering");
            if(!IsHost) Place(door.sill);
            else
            {
                yield return Wait("captain detects guest in engineering doorway",()=>crew.EngineeringBlocked);
                game.Bay.Door.Toggle();
                Verify(game.Bay.Door.Open,"engineering leaves cannot close on a guest");
            }
            yield return Sync("threshold");
            if(!IsHost)
            {
                LookAt(game.eyes.transform.position+Vector3.back*10);
                KeyState(Key.W);
                yield return Wait("walk through the engineering door",()=>game.transform.position.z<door.sill.z-(hauls ? 1.4f : 2.6f),12);
                KeyState();
            }
            if(!hauls)
            {
                yield return Sync("passage");
                if(!IsHost)
                {
                    Place(aisle);
                    LookAt(game.eyes.transform.position+Vector3.forward*10);
                }
                yield return Sync("reopened");
                yield break;
            }
            if(!IsHost)
            {
                Place(new(0,.08f,5.7f));
                yield return AimControl(new(0,1.2f,4.6f));
                yield return Wait("guest can operate the cargo bulkhead",()=>game.Prompt.Contains("Open cargo bulkhead"));
                yield return Tap(Key.E);
            }
            yield return Wait("the cargo bulkhead opens for both pilots",()=>game.Bay.CargoDoor.Aperture>.995f);
            if(!IsHost) Place(new(0,.08f,4.6f));
            else
            {
                yield return Wait("captain detects passenger in cargo doorway",()=>crew.CargoDoorBlocked);
                game.Bay.CargoDoor.Toggle();
                Verify(game.Bay.CargoDoor.Open,"cargo leaves cannot close on a passenger");
            }
            yield return Sync("cargo-threshold");
            if(!IsHost)
            {
                LookAt(game.eyes.transform.position+Vector3.back*10);
                KeyState(Key.W);
                yield return Wait("walk through the lock into the hold",()=>game.transform.position.z<3.4f,12);
                KeyState();
                Verify(!game.Outside && game.Feet.Grounded,"cargo deck supports guest inside pressure hull");
                Place(new(0,.06f,3.4f));
                yield return AimControl(Panel("Hold door",0));
                yield return Wait("guest reaches aft pad",()=>game.Prompt.Contains("Close cargo bulkhead"));
                yield return Tap(Key.E);
            }
            yield return Wait("guest isolates the hold before venting",()=>game.Bay.CargoDoor.Aperture==0);
            if(!IsHost)
            {
                Place(RampSwitch);
                yield return AimControl(Panel("Ramp",2));
                yield return Wait("guest reaches stern control",()=>game.Prompt.Contains("Lower stern"));
                yield return Tap(Key.E);
                yield return Wait("guest sees walkable treads mid deployment",()=>game.ObservedRamp.Walkable);
                Place(new Vector3(.5f,.06f,-8.1f));
                LookAt(game.eyes.transform.position+Vector3.back*10);
                KeyState(Key.W);
                yield return Wait("guest boards the extending ramp",()=>game.Outside && game.ObservedRamp.IsRider(game.transform.position),8);
                Verify(game.ObservedRamp.Moving,"rider reaches the ramp before it settles");
                yield return Wait("and walks down it",()=>game.transform.position.z< -10.5f,8);
                KeyState();
            }
            yield return Wait("replicated ramp reaches the ground",()=>game.ObservedRamp.Open && game.DoorOpen);
            var air=game.Atmosphere;
            Verify(game.ObservedRamp.SlopeDegrees>0 && game.OnSuit==!IsHost &&
                air.Exposed(ShipAir.Room.Cargo) && !air.Exposed(ShipAir.Room.Engineering) &&
                air.Oxygen(ShipAir.Room.Cargo)<air.Oxygen(ShipAir.Room.Cabin) &&
                air.Pressure(ShipAir.Room.Cabin)>101 && air.Pressure(ShipAir.Room.WetRoom)>101,
                "vented hold on suit, helm and utility room stay pressurized");
            var lamp=Array.Find(game.weather.GetComponentsInChildren<Light>(true),l=>l.name=="Hold starboard 6 lamp");
            Verify(lamp && lamp.enabled,"the open hold has a working loading light");
            yield return Sync("ramp-open");
            if(!IsHost)
            {
                yield return Wait("boots remain on the deployed tread",()=>game.Feet.Grounded &&
                    game.transform.position.y<-.05f && game.ObservedRamp.IsRider(game.transform.position));
            }
            else
            {
                yield return Wait("captain sees occupied ramp",()=>crew.RampBlocked);
                Verify(!crew.RampSweepBlocked && !game.ToggleCargoRamp() && !game.SealDoors() &&
                    game.RampRequested && !game.DoorsLocked,"occupied ramp blocks both local and helm closure");
            }
            yield return Sync("occupied");
            if(IsHost) game.systems.Toggle("Hold");
            yield return Wait("captain can darken occupied ramp",()=>!lamp.enabled,5);
            yield return Sync("ramp-dim");
            if(IsHost) game.systems.Toggle("Hold");
            yield return Wait("captain restores shared loading light",()=>lamp.enabled,5);
            if(IsHost)
            {
                yield return Tap(Key.I);
                yield return Wait("captain starts drive with a rider on the ramp",()=>game.DriveReady);
                yield return Tap(Key.Space);
                Verify(!game.Hovering && game.FreightLanded && game.Message.Contains("STERN") &&
                    game.ObservedRamp.Open && !game.DoorsLocked,"one press with a rider on the ramp only warns the captain");
                yield return new WaitForSeconds(.4f);
                double rest=game.Local.Position.y;
                yield return Tap(Key.Space);
                Verify(game.Hovering && game.RampRequested,"the second press lifts off all the same");
                yield return new WaitForSeconds(1);
                Verify(game.ObservedRamp.Open && crew.RampBlocked,"and the ramp stays down under its rider");
                KeyState(Key.C);
                yield return Wait("back on the ground with the rider",()=>game.FreightLanded && Math.Abs(game.Local.Position.y-rest)<.5);
                KeyState();
                Verify(game.RampRequested && game.ObservedRamp.Open,"it is still open on the ground");
                yield return Tap(Key.I);
            }
            yield return Sync("ramp-clearance");
            if(!IsHost)
            {
                // On a slow link the ship is still in the air here, and a walker outside is brought back in.
                yield return Wait("the passenger sees the ship on the ground",()=>Find(host).Frame.Landed && game.FreightLanded);
                yield return new WaitForSeconds(.5f);
                var apron=new Vector3(3.3f,.1f,-10.4f);
                Verify(Physics.Raycast(apron,Vector3.down,out var ground,5,Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore),"ground beneath outside stern control");
                Place(ground.point+Vector3.up*.08f);
                yield return Wait("guest stands outside the ramp sweep",()=>game.Outside && game.Feet.Grounded &&
                    !game.ObservedRamp.Blocked(game.transform.position));
                LookAt(Panel("Ramp",0));
                yield return Wait("guest reaches exterior control",()=>game.Prompt.Contains("Raise and seal"));
                yield return Tap(Key.E);
            }
            yield return Wait("stern sealed and clear on both stations",()=>!crew.RampBlocked &&
                game.ObservedRamp.Safe && !game.DoorOpen);
            // Neither the ship nor the network may nudge someone on the ground.
            if(IsHost)
            {
                var suit=GameObject.Find("Crew "+guest);
                yield return Wait("the guest's boots stay put on the captain's screen",()=>Find(guest).Frame.Grounded &&
                    CrewCoordinates.Relative(crew.Berth,Find(guest).Frame.Spot,out var ground,out _) &&
                    suit && suit.activeSelf && Vector3.Distance(suit.transform.position,ground)<.005f);
            }
            yield return Sync("resealed");
            if(!IsHost)
            {
                Verify(game.Outside && game.OnSuit,"guest stays on suit outside the sealed hull");
            }
            yield return Unmask();
            if(!IsHost)
            {
                yield return Wait("guest can reopen from outside",()=>game.Prompt.Contains("Lower stern"));
                yield return Tap(Key.E);
            }
            yield return Wait("stern deployed before departure",()=>game.ObservedRamp.Open);
            if(!IsHost)
            {
                Place(aisle);
                LookAt(game.eyes.transform.position+Vector3.forward*10);
            }
            yield return Sync("reopened");
        }

        IEnumerator SideHatch()
        {
            var aisle=game.transform.position;
            // Stairs stand before the door opens. A ladder comes down with it.
            bool ladder=game.steps.Laddered;
            if(!ladder) yield return Wait("captain steps ready",()=>Find(host).Frame.Ramp>.96f);
            if(!IsHost)
            {
                Act(CrewAction.Hatch,host);
                yield return new WaitForSeconds(.3f);
                Verify(!game.SideHatchOpen,"out-of-reach hatch request ignored");
                Place(AtHatch(game.ObservedHull,1.4f));
                LookAt(game.steps.HatchBounds.center);
                yield return Wait("guest can reach hatch from inside",()=>game.Prompt.Contains("Open hatch"));
                yield return Tap(Key.E);
            }
            yield return Wait("passenger opens shared side hatch",()=>game.HatchAperture>.96f &&
                Find(host).Frame.Door>.96f);
            if(ladder) yield return Wait("the ladder is down for both",()=>Find(host).Frame.Ramp>.96f);
            yield return Sync("open");
            if(!IsHost) Place(AtHatch(game.ObservedHull,game.ObservedHull.Entry.Seal));
            else
            {
                yield return Wait("captain sees guest in the hatchway",()=>crew.HatchBlocked);
                Verify(!game.SealDoors() && game.SideHatchOpen && !game.DoorsLocked,
                    "side threshold rejects helm closure");
            }
            yield return Sync("hatchway");
            if(game.ObservedHull==ShipType.Kestrel)
            {
                if(!IsHost) Place(new Vector3(3.7f,.06f,KestrelWalk.Entrance));
                yield return Wait("guest stands on the porch",()=>Find(guest).Frame.Feet.x>3.5f);
                if(IsHost) Verify(crew.HatchBlocked && !game.SealDoors() && game.SideHatchOpen,"porch rejects helm closure");
                yield return Sync("porch");
            }
            if(!IsHost)
            {
                Place(aisle);
                LookAt(game.eyes.transform.position+Vector3.forward*10);
            }
            yield return Wait("guest returns to the aisle",()=>!crew.HatchBlocked &&
                !game.InHatch(Find(guest).Frame.Feet));
            yield return Sync("clear");
        }

        IEnumerator CheckLocks()
        {
            Verify(game.DoorsLocked && !game.DoorOpen,"touchdown preserves the captain's lock");
            if(!IsHost)
            {
                if(game.Seat!=Expedition.Station.Walking) yield return Tap(Key.E);
                yield return Wait("guest leaves observer seat",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
                Place(RampSwitch);
                yield return AimControl(Panel("Ramp",2));
                yield return null;
                Verify(!crew.RequestRamp() && !crew.Can(CrewAction.Hatch,host),"every exterior control is locked");
                yield return Tap(Key.E);
            }
            yield return Sync("blocked");
            if(IsHost)
            {
                Verify(game.DoorsLocked && !game.RampRequested,"guest cannot revoke the captain's lock");
                game.UnlockDoors();
            }
            yield return Wait("captain unlocks both doors",()=>!game.DoorsLocked && !game.DoorOpen);
            if(!IsHost)
            {
                Place(AtHatch(game.ObservedHull,1.4f));
                LookAt(game.steps.HatchBounds.center);
                yield return Wait("guest regains hatch control",()=>game.Prompt.Contains("Open hatch"));
                yield return Tap(Key.E);
            }
            yield return Wait("unlocked side hatch open",()=>game.HatchAperture>.96f);
            yield return Sync("unlocked");
            if(!IsHost) yield return Tap(Key.E);
            yield return Wait("passenger reseals shared hatch",()=>!game.DoorOpen && Find(host).Frame.Door<.02f && game.seal.enabled);
            yield return Sync("closed");
        }

        IEnumerator ServerPair()
        {
            bool first=Role=="first";
            if(first) File.WriteAllText(Path.Combine(Run,"first.joined"),"");
            int seat=first?1:2;
            bool Together()=>crew.Active && !crew.IsHost && !crew.Returning && crew.LocalPeer==seat &&
                crew.Me?.Aboard==seat && crew.Pilots.Length==2 && Find(1)?.Name==Captain && Find(2)?.Name==Visitor &&
                GameObject.Find(RemoteName);
            yield return Wait("two guests see each other's Dray",()=>!game.Boarding && crew.Trip(0)>0 && Together(),60);
            double start=BinarySystem.Time;
            yield return Wait("clock advances",()=>BinarySystem.Time>start+3);
            Verify(!FindAnyObjectByType<CrewServer>() && game.Model && game.eyes,$"guest {seat} flies with camera and ship");
            var cells=crew.Get<CrewCells>();
            var ledger=cells.Ledger;
            yield return Wait("both docked spares",()=>ledger.At(CellPlace.Dock,1,0)!=null && ledger.At(CellPlace.Dock,2,0)!=null);
            var spare=ledger.At(CellPlace.Dock,seat,0);
            int id=spare.Id, revision=spare.Revision, count=ledger.All.Count;
            var other=ledger.At(CellPlace.Dock,3-seat,0);
            int otherId=other.Id, otherRevision=other.Revision;
            if(game.Seat!=Expedition.Station.Walking) yield return Tap(Key.E);
            yield return Wait("guest standing",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
            Place(game.Hull.Garage.Cells+new Vector3(1.1f,-1.2f,0));
            yield return new WaitForSecondsRealtime(.5f);
            yield return Sync("ready");
            void Take()=>cells.Request(new CellRequest { Action=CellAction.Take,Id=id,Revision=revision });
            if(!first) Take();
            yield return Wait("both see guest 2 holding the spare",()=>ledger.Held(2)?.Id==(first?otherId:id));
            yield return Sync("interrupt");
            if(first)
            {
                yield return Wait("server keeping seat 2",()=>File.Exists(Path.Combine(Run,"absent")));
                Take();
            }
            else
            {
                yield return Wait("guest 2 interrupted",()=>crew.Returning);
            }
            yield return Wait("both guests back with both cells",()=>Together() &&
                ledger.Held(seat)?.Id==id && ledger.Held(3-seat)?.Id==otherId,45);
            yield return Sync("resumed");
            Verify(ledger.All.Count==count && ledger.Find(id).Revision==revision+1 &&
                ledger.Find(otherId).Revision==otherRevision+1,$"seat {seat} kept, each spare taken once");
            yield return Sync("checked");
            cells.Request(new CellRequest { Action=CellAction.Fit,Id=id,Revision=revision+1,Place=CellPlace.Dock,Ship=seat,Slot=0 });
            yield return Wait("both spares docked exactly once",()=>ledger.At(CellPlace.Dock,seat,0)?.Id==id &&
                ledger.At(CellPlace.Dock,3-seat,0)?.Id==otherId && ledger.Find(id).Revision==revision+2 &&
                ledger.Find(otherId).Revision==otherRevision+2 && ledger.Held(1)==null && ledger.Held(2)==null);
            yield return Sync("docked");
        }

        IEnumerator Start()
        {
            Application.logMessageReceived+=Fault;
            Application.runInBackground=true;
            Application.targetFrameRate=36;
            Time.maximumDeltaTime=.08f;
            yield return null;
            yield return null;
            if(IsHost && ServerRun)
            {
                var server=FindAnyObjectByType<CrewServer>();
                Verify(server && !FindAnyObjectByType<Camera>(FindObjectsInactive.Include) &&
                    !FindAnyObjectByType<Expedition>(FindObjectsInactive.Include) &&
                    !FindAnyObjectByType<KestrelModel>(FindObjectsInactive.Include),"server has no camera, expedition or ship");
                crew=server.Session;
                yield return Wait("empty listener",()=>crew.IsHost && crew.Me==null && crew.Pilots.Length==0);
                File.WriteAllText(Path.Combine(Run,"listening"),"");
                yield return Wait("guest 1 gear received",()=>Find(1)!=null && crew.Get<CrewGear>().For(1).Pack!=null,60);
                if(Part=="serverpair")
                {
                    yield return Wait("only two guests with gear",()=>crew.Pilots.Length==2 && Find(2)!=null &&
                        crew.Get<CrewGear>().For(2).Pack!=null && crew.Me==null,60);
                    yield return Wait("second seat reserved during interruption",()=>crew.Absent(2),60);
                    File.WriteAllText(Path.Combine(Run,"absent"),"");
                    yield return Wait("first guest took a cell during interruption",()=>crew.Get<CrewCells>().Ledger.Held(1)!=null);
                    Verify(crew.Absent(2) && !crew.Absent(1) && crew.Pilots.Length==2,"only the second link broke");
                    yield return Wait("second guest resumed",()=>!crew.Absent(2) && Find(2)!=null,45);
                    yield return Wait("both guests departed",()=>crew.Pilots.Length==0,60);
                }
                else
                {
                    yield return ServerArrays();
                    yield return Sync("shelter-powered");
                    var sockets=crew.Get<CrewHomes>();
                    sockets.PrepareServerPrint();
                    // The reserve went over the first connection, before the loaded Dray returned.
                    int foamSlot=CrewMeter.Channels+crew.Get<CrewFoam>().Channel;
                    var beforeSpray=crew.ParkedMeter.CountIn[foamSlot];
                    yield return Sync("foam");
                    yield return Wait("ground spray received",()=>crew.ParkedMeter.CountIn[foamSlot]>beforeSpray);
                    crew.CutGuest();
                    yield return Wait("guest departed",()=>crew.Pilots.Length==0,60);
                    Verify(crew.Get<CrewCells>().Ledger.Count(CellPlace.Home,-1)==1,"empty server kept the shelter cell");
                    foreach(var cell in crew.Get<CrewCells>().Ledger.All)
                        if(cell.Place==CellPlace.Home)
                            Verify(sockets.Socket(1,cell.Slot,3)==CellRefusal.Reach && sockets.Socket(1,cell.Slot^1,3)==CellRefusal.Moved,
                                "server distinguishes an absent pilot from a missing socket");
                }
                double left=BinarySystem.Time;
                yield return Wait("server still ticking empty",()=>BinarySystem.Time>left+1);
                Verify(crew.IsHost && crew.Me==null && crew.Pilots.Length==0,"empty listener survived departure");
                finished=true;
                Debug.Log("CREW DONE host");
                Application.Quit(0);
                yield break;
            }
            game=FindAnyObjectByType<Expedition>();
            crew=game.Crew;
            Verify(game && crew!=null && game.AtTitle && !crew.Active,"fresh session at title");
            SpoilAir();
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            keys=InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
            if(HeronRun!=null) { yield return HeronPair(); yield break; }
            if(FreightRun) { yield return FreightReturn(); yield break; }
            if(BoardingRun) { yield return EarlyBoard(); yield break; }
            if(Part=="wick") { yield return WickPair(); yield break; }
            if(PlantRun) { yield return PlantReturn(); yield break; }
            if(Touching) { yield return PairOfHands(); yield break; }
            if(Laddering) { yield return PairOnLadder(); yield break; }
            if(CaveRun) { yield return CaveReturn(); yield break; }
            if(LadderRestart) { yield return LadderReturn(); yield break; }
            if(Hosing) { yield return PairOfHoses(); yield break; }
            if(Dipping) { yield return PairAtSeep(); yield break; }
            if(Slinging) { yield return PairOfSlings(); yield break; }
            if(LandedTest)
            {
                yield return LandedHost();
                yield break;
            }
            if(Part=="wells") { yield return SharedPump(); yield break; }
            if(Part is "" or "homes") PacketChecks();
            yield return Connect();
            if(ServerRun || Part=="server2")
            {
                if(Part=="server2")
                {
                    yield return Wait("second Dray landed",()=>!game.Boarding && crew.LocalPeer==2 && game.FreightLanded);
                    Verify(game.ToggleCargoRamp(true),"lower second ramp");
                    yield return Wait("second ramp clear",()=>game.Cargo.SolarClear(true,out _));
                    yield return Sync("second");
                    yield return Sync("second-checked");
                    Verify(game.Cargo.Solar.Where==SolarPallet.Place.None,"second ramp stays empty");
                }
                else if(Part=="serverpair")
                {
                    yield return ServerPair();
                }
                else
                {
                    yield return Wait("guest 1 in flight",()=>!game.Boarding && crew.Trip(0)>0 && crew.Pilots.Length==1,60);
                    double first=BinarySystem.Time;
                    yield return Wait("clock advances",()=>BinarySystem.Time>first+3);
                    Verify(crew.Active && !crew.Returning && crew.LocalPeer==1 && !FindAnyObjectByType<CrewServer>() &&
                        game.Model && game.eyes,$"guest 1 flies with camera and ship, clock {first:F2} to {BinarySystem.Time:F2}");
                    if(game.Seat!=Expedition.Station.Walking) yield return Tap(Key.E);
                    yield return Wait("guest standing",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
                    yield return Sync("open-ramp");
                    Verify(game.ToggleCargoRamp(true),"lower the guest Dray ramp");
                    SolarPallet load=default;
                    yield return Wait("clear ramp",()=>game.Cargo.SolarClear(true,out load));
                    var prior=game.transform.position;
                    Place(load.Foot+Vector3.up*.05f);
                    yield return new WaitForSecondsRealtime(1.3f);
                    Verify(!game.Cargo.SolarClear(true,out _),"pilot blocks the open ramp");
                    yield return Sync("blocked");
                    yield return Sync("refused");
                    Place(prior);
                    yield return Wait("captain sees packed pallet",()=>game.Cargo.Solar.Where==SolarPallet.Place.Ramp);
                    yield return Sync("packed");
                    yield return Wait("loaded Dray disconnected",()=>crew.Returning,90);
                    yield return Wait("pallet restored",()=>!crew.Returning && game.Cargo.Solar.Where==SolarPallet.Place.Ramp);
                    if(!game.RampRequested) Verify(game.ToggleCargoRamp(true),"reopen loaded ramp");
                    yield return Wait("captain sees empty ramp",()=>game.Cargo.Solar.Where==SolarPallet.Place.None);
                    var cells=crew.Get<CrewCells>();
                    var spare=cells.Ledger.At(CellPlace.Dock,1,0);
                    Verify(spare!=null,"server issued a docked spare");
                    Place(game.Hull.Garage.Cells+new Vector3(1.1f,-1.2f,0));
                    yield return new WaitForSecondsRealtime(.5f);
                    int id=spare.Id, revision=spare.Revision;
                    cells.Request(new CellRequest { Action=CellAction.Take,Id=id,Revision=revision });
                    yield return Wait("server handed spare to guest",()=>cells.Ledger.Held(1)?.Id==id);
                    cells.Request(new CellRequest { Action=CellAction.Fit,Id=id,Revision=revision+1,Place=CellPlace.Dock,Ship=1,Slot=0 });
                    yield return Wait("server docked the same spare",()=>cells.Ledger.At(CellPlace.Dock,1,0)?.Id==id &&
                        cells.Ledger.Find(id).Revision==revision+2 && cells.Ledger.Held(1)==null);
                    yield return ServerShelter(cells,id,revision+2);
                    // Only send the impact. The sole way it can appear here is replay.
                    var foam=crew.Get<CrewFoam>();
                    yield return Sync("foam");
                    foam.Tell(FoamClump.Planet,new FoamYard.Drop { At=Vector3.right*20, Normal=Vector3.up,
                        Outer=true, Seconds=.06f, Tint=FoamTint.Coral });
                    foam.Flush();
                    yield return Wait("foam line interrupted",()=>crew.Returning);
                    yield return Wait("one coral lump replayed on return",()=>!crew.Returning && game.Foam.All.Count==1 &&
                        game.Foam.All[0] is { Ship:FoamClump.Planet, Tint:FoamTint.Coral, Outer:true } && game.Foam.All[0].Blobs.Count==1);
                }
                crew.Disconnect();
                finished=true;
                Debug.Log("CREW DONE "+Role);
                Application.Quit(0);
                yield break;
            }
            if(Part=="cases") { yield return CasePair(); yield break; }
            if(Part=="openings") { yield return OpeningPair(); yield break; }
            yield return Roster();
            switch(Part)
            {
                case "parked":
                    yield return ParkedPair();
                    break;
                case "homes":
                    yield return World();
                    yield return MixedPlans();
                    yield return Reconnect();
                    yield return ReplayedWorld();
                    break;
                case "deck":
                case "hold":
                    CheckOwnedTrike();
                    yield return Deck();
                    break;
                case "freight":
                    if(IsHost) Take(Expedition.Station.Helm);
                    yield return Wait("captain at helm",()=>Find(host).Frame.Seated);
                    yield return FormParty();
                    yield return Freight();
                    break;
                case "walks":
                case "transit":
                    yield return FormParty();
                    yield return JoinFreighter("boarding");
                    if(Part=="walks")
                    {
                        yield return Depart();
                        yield return Outside();
                    }
                    else
                    {
                        if(IsHost)
                        {
                            Take(Expedition.Station.Helm);
                            if(!game.EngineOn) yield return Tap(Key.I);
                            yield return Wait("drive available for warp",()=>game.DriveReady);
                            Outbound();
                        }
                        yield return Wait("both aboard in orbit",()=>game.InOrbit && game.Route.DestinationSet);
                        yield return Sync("in-orbit");
                        yield return Transit();
                    }
                    break;
                case "":
                    // Matched hulls, reversed roles and bad links still exercise the whole journey.
                    CheckOwnedTrike();
                    yield return World();
                    yield return Deck();
                    yield return FormParty();
                    yield return Freight();
                    yield return Depart();
                    yield return Outside();
                    yield return Transit();
                    break;
                default: throw new ArgumentException("Unknown crew part: "+Part);
            }
            if(Part is "" or "transit") yield return HostLoss();
            else yield return Sync("complete");
            if(Part=="walks" && IsHost && !Hauls(game.Hull))
            {
                yield return Wait("captain alone aboard",()=>crew.Pilots.Length==1);
                LastAir();
                yield return new WaitForSeconds(3);
                Verify(game.OnSuit && game.SuitSeconds<110 && game.HatchRequested && game.HatchAperture==1,
                    $"captain alone keeps the hatch open with {game.SuitSeconds:F1} s left");
            }
            if(Part=="walks" && !IsHost) Debug.Log($"CREW LINK {Role} quitting {crew.DepartureLink(Other)}");
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }

        void PacketChecks()
        {
            stage="replication packet checks";
            // In a window the title stands at the captain's saved port on Ochre.
            // The packets below come from Vesper, whose size and calendar differ.
            int world=OceanWorld.World;
            try
            {
                OceanWorld.World=0;
                NetChecks.Run(Verify);
                CheckPlantPackets();
                WildlifeChecks();
                MortalityChecks();
                CheckMarinePackets();
                CheckGear();
                CheckPlacePackets();
                CheckTransport();
                CheckDamageWire();
                TracksChecks();
                TouchChecks();
                HoseChecks();
                ClockChecks();
                TrikePackets();
                RoverPackets();
                StrapRecords();
            }
            finally { OceanWorld.World=world; }
            CheckCells();
            CheckCellAuthority(game);
        }

        IEnumerator World()
        {
            yield return Strangers();
            yield return SharedWeather();
            yield return SharedTerrain();
            yield return SharedOre();
            yield return WildlifePair();
            yield return CheckPlants();
            yield return CheckTread();
            yield return CheckSeparateHolds();
            yield return CheckRovers();
            yield return SharedHome();
        }

        IEnumerator Deck()
        {
            yield return Wait("remote vessel materialized",()=>GameObject.Find(RemoteName));
            var other=GameObject.Find(RemoteName).transform;
            Verify(Has(other,"Ramp inner")==Hauls(Find(Other).Hull),"the ramp belongs only to a remote freighter");
            int bells=0;
            for(int i=0;i<4;i++) if(Find(Other).Hull.Outlets[i].Radius>0) bells++;
            int jets=0;
            foreach(Transform t in other) if(t.name=="Plasma") jets++;
            bool rig=Hauls(Find(Other).Hull)
                ? Has(other,"Leg foot Fore port") && Has(other,"Leg foot Aft starboard") && Has(other,"Stair") &&
                    Has(other,"Crew door") && Has(other,"Hold door")
                : Kestrel.Active
                ? other.Find("Landing 0 Shoe") && other.Find("Landing 3 Shoe") &&
                    other.Find(BoardingLadder.Name) && other.Find(game.hatch.name)?.childCount>0 &&
                    other.Find("Remote hull/"+game.seal.name)?.GetComponent<BoxCollider>()
                : other.Find("Hull") && other.Find("Gear") && other.Find("GearFLFoot") &&
                    other.Find("Boarding ramp") && other.Find("Hatch");
            Verify(rig && other.Find("Remote hull") && jets==bells &&
                Mathf.Abs(other.position.magnitude-CrewCoordinates.Distance(Find(host).Frame,Find(guest).Frame))<.35f && !other.GetComponentInChildren<Camera>(true),
                $"remote hull, landing gear, ramp, hatch and {jets} nozzles at measured range");
            Verify(!crew.Can(CrewAction.Board,Other) && !crew.Can(CrewAction.Invite,crew.LocalPeer),
                "boarding and self invitation blocked before joining");
            CheckShipView(game);
            yield return Tap(Key.F2);
            Verify(crew.MenuOpen && !game.Paused,"crew roster opens without pausing");
            yield return Tap(Key.Escape);
            Verify(!crew.MenuOpen && !game.Paused,"Escape closes roster without pausing");
            var parked=crew.Me.Frame;
            yield return Sync("initial");
            yield return ChatBefore();
            yield return ChatKeys(false);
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
            yield return Exchange("party",ChatText.Party,true);
            yield return Exchange("two ships",ChatText.Ship,false);
            yield return SharedPlaces();
            yield return ConnectTrikes();
            if(IsHost) typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Wait("captain at helm",()=>Find(host).Frame.Seated);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("visitor aboard captain ship",()=>Find(guest).Aboard==host && Find(host).Aboard==host);
            yield return null;
            yield return null;
            if(!IsHost)
                Verify(game.Seat==Expedition.Station.Walking && Mathf.Abs(game.transform.position.x)<.25f &&
                    Mathf.Abs(game.transform.position.z-Expedition.Aisle(Find(host).Frame.Feet,Find(host).Hull).z)<.1f && !game.Outside,
                    $"guest starts inside host aisle at {game.transform.position:F2}");
            else yield return Wait("passenger suit visible on captain deck",()=>GameObject.Find("Crew "+guest));
            yield return Sync("boarded");
            yield return ChatAboard();
            if(!IsHost) CheckVisitingTrike();
            yield return DisconnectTrikes();
            yield return Systems();
            yield return CheckHeldTools();
            if(!Hauls(game.ObservedHull)) yield return Plumbing();
            yield return Stern();
            yield return SideHatch();

            yield return Wait("guest settled in the aisle",()=>!Find(guest).Frame.Outside &&
                Mathf.Abs(Find(guest).Frame.Walking.z)<.03f);
            var start=Find(guest).Frame.Feet;
            yield return Sync("initial-feet");
            if(!IsHost)
            {
                KeyState(Key.W);
                yield return new WaitForSeconds(.58f);
                KeyState();
                yield return null;
            }
            yield return Wait("passenger moves forward and stops in replicated deck coordinates",()=>
                Find(guest).Frame.Feet.z-start.z>.4f && Mathf.Abs(Find(guest).Frame.Walking.z)<.03f);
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
                    yield return Tap(Key.Digit7);
                    Verify(game.Pack.ScannerEquipped && game.Tools.Visible,"guest can hold the detector on the shared deck");
                    typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Window});
                }
                yield return Wait("guest takes the aft settee cushion",()=>
                    Find(guest).Frame.Seated && !Find(guest).Frame.Outside && Find(host).Frame.Seated &&
                    KestrelLounge.Same(Find(guest).Frame.Feet,KestrelLounge.Aft) &&
                    KestrelLounge.Same(Find(host).Frame.Feet,KestrelHelm.Seat));
                yield return Wait("both pilots sit down with their hands free",()=>game.Pack.Held==Inventory.Tool.None && !game.Tools.Visible);
                if(IsHost)
                {
                    game.Pack.Store.Slots[6].Mode=GripMode.Scan;
                    game.Pack.Store.Revision++;
                }
                yield return Tap(Key.Digit7);
                Verify(crew.SeatBusy(KestrelLounge.Aft)==IsHost &&
                    game.Seat==(IsHost?Expedition.Station.Helm:Expedition.Station.Window) &&
                    !game.Pack.Open && game.Pack.ScannerEquipped && game.Tools.Visible,
                    "the aft settee cushion is reserved for the guest and both pilots can raise the detector");
                yield return Tap(Key.Digit7);
                yield return Sync("observer");
            }
            double prior=Find(host).Frame.Altitude;
            if(IsHost)
            {
                if(Hauls(game.Hull)) StandOutside();
                yield return Tap(Key.I);
                yield return Wait("pilot starts drive",()=>game.DriveReady);
                yield return Tap(Key.H);
            }
            yield return Wait("captain lifts with passenger",()=>Find(host).Frame.Altitude>prior+1.5 && game.Local.Position.y>prior+1.5 && !Find(host).Frame.Landed);
            Verify(Find(guest).Aboard==host && !game.Lost && !crew.Can(CrewAction.Hatch,host) &&
                game.SideHatchOpen && game.OnSuit && !game.DoorsLocked,
                $"riding altitude {game.Local.Position.y:F2} m from {prior:F2} m on suit air with the hatch open");
            yield return LeftTrike("aloft");
            yield return Sync("aloft");
            if(IsHost) Verify(game.SealDoors(),"helm requests a safe seal in flight");
            yield return Wait("both crew see the sealed and locked ship",()=>game.DoorsLocked &&
                !game.DoorOpen && game.ObservedRamp?.Safe!=false && game.seal.enabled);
            yield return Sync("sealed");
            if(IsHost) yield return ChatKeys(true);
            yield return Sync("chat-helm");
            yield return CheckDrive(host);
            yield return SharedCrash();
            yield return Harbour();
            if(IsHost) KeyState(Key.C);
            yield return Wait("captain and passenger return to ground",()=>Find(host).Frame.Landed && game.Local.Position.y<prior+.5);
            if(IsHost) KeyState();
            yield return Sync("landed");
            yield return LeftTrike("landed");
            yield return CheckLocks();
            if(!IsHost) Act(CrewAction.Return,guest);
            yield return Wait("passenger restored to original ship",()=>Find(guest).Aboard==guest && Find(host).Aboard==host);
            if(!IsHost)
            {
                CheckReturnedTrike();
                Verify(CrewCoordinates.Distance(parked,crew.Me.Frame)<.25f && Mathf.Abs(game.Local.Position.y-(float)parked.Altitude)<.25f &&
                    Mathf.Abs(game.damage.Pressure-parked.Air.CabinPressure)<1 &&
                    game.systems.Water.Fresh==parked.Water.Fresh && game.joinery.WetOpen==parked.WetOpen,
                    "original ship position, pressure, water and wet door restored");
                Verify(game.ObservedRamp==game.CargoRamp && (!Hauls(game.Hull) ||
                    game.CargoRamp.Safe && game.CargoRamp.Root.gameObject.activeInHierarchy),
                    "original stern restored on return");
            }
            yield return Sync("returned");
            yield return Exchange("back home",ChatText.Ship,false);
            yield return ChatChoices();
            yield return LeftTrike("returned");
            yield return GuestLeaves();
            yield return PersonalStorage(false);
            if(!IsHost) Act(CrewAction.Leave,guest);
            yield return Wait("leaving party restores independent leaders",()=>Find(guest).Leader!=Find(host).Leader);
            yield return Sync("left");
            yield return Exchange("after the party",ChatText.Party,false);
            yield return Reconnect();
            ChatReturned();
            yield return Exchange("again",ChatText.Global,true);
            yield return PersonalStorage(true);
            if(Reverse) yield return ReplayedWorld();
            Verify(!crew.Visiting && crew.Me.InvitedBy<0 && crew.Me.Leader==crew.LocalPeer,
                "rejoin restores identity without restoring party permissions");
            yield return Sync("rejoined");
            yield return LeftTrike("rejoined");
            yield return FetchTrike();
        }

        IEnumerator Reconnect()
        {
            if(IsHost)
            {
                yield return Wait("visitor departure clears vessel and suit",()=>crew.Pilots.Length==1 &&
                    !GameObject.Find(RemoteName) && !GameObject.Find("Crew "+guest) &&
                    !GameObject.Find($"Crew trike frame {Other}") && !crew.Get<CrewGear>().For(guest).Valid &&
                    crew.Get<CrewDamage>().For(guest)==null);
                Verify(crew.Active && !game.AtTitle,"host continues after visitor disconnects");
            }
            else
            {
                Debug.Log($"CREW LINK {Role} leaving {crew.DepartureLink(Other)}");
                crew.Disconnect();
                yield return Title();
            }
            // Wait for the guest to reload the title before starting the concurrent dig.
            yield return Sync("departure");
            if(!IsHost) yield return Connect();
            else if(Part is not ("deck" or "hold")) StartCoroutine(DigMeanwhile());
            yield return Roster();
        }

        IEnumerator FormParty()
        {
            if(IsHost) Act(CrewAction.Invite,guest);
            yield return Wait("new invitation received",()=>Find(guest).InvitedBy==host);
            if(!IsHost) Act(CrewAction.Accept,host);
            yield return Wait("new party formed",()=>Find(guest).Leader==host);
        }

        IEnumerator HostLoss()
        {
            yield return Wait("passenger aboard before host loss",()=>Find(Handler).Aboard==Owner);
            yield return LostOutside();
            // The supervisor terminates only this test's host after both markers exist.
            yield return Sync("drop");
            if(IsHost) { yield return Wait("host termination",()=>false); yield break; }
            yield return Title(hostLost:true);
            Verify(AudioListener.volume==0,"silent after reload");
            game.BeginSession();
            yield return null;
            Verify(!game.AtTitle && !game.Paused && !crew.Active && !crew.Visiting,
                "passenger can start a solo session after sudden host loss");
        }
    }
}
