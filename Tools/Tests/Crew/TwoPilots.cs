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
                extraScriptingDefines=Environment.GetEnvironmentVariable("CREW_ORE_RESTART")=="1"
                    ? new[]{"HELIOPAUSE_CREW_TEST","CREW_ORE_RESTART"} : new[]{"HELIOPAUSE_CREW_TEST"},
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
        static bool TwoGuests=>Part is "serverpair" or "sedge" or "keepers";
        static bool ServerRun=>Part is "server" or "orerestart" || TwoGuests;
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
            if(IsHost && (CavePhase=="save" || BreadPhase=="save")) SaveFlight(2);
            else if(LandedTest) SaveFlight(IsHost ? 2 : 1);
            else if(IsHost && !ServerRun && Part is not ("wick" or "first" or "regional") && !PlantRun && !BoardingRun && !FreightRun && !LadderRestart && !CaveRun && !BreadRun && HeronRun==null) SaveFlight();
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
            bool pair=pairChecks!=null;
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
            string partner=Role=="guest" ? (TwoGuests?"first":"host") : "guest";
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
            Debug.Log($"CREW SESSION {Role} seed={seed} peer={crew.LocalPeer} terrain={ReliefMap.Revision}");
            if(IsHost && Part=="satellites") game.Satellites.Add(Relay(1));
            if(IsHost && Part=="parked" && !continuing)
                crew.SetParked(new[]{new ShipRecord { Ship=ShipType.Dray.Id,Port=TestPort(),LostGear=1 }});
            if(IsHost && announce && Part=="nursery")
            {
                yield return Wait("nursery site ready",()=>!game.Boarding && crew.Me.Frame.Landed);
                BreadRoom();
            }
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
                Place(root.TransformPoint(new Vector3(entry.Out*(entry.Seal+.95f),ShipType.Dray.Gear.Feet[0].y,entry.Z)));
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

        // The suits, the vented hold and the bottles need air that nobody can breathe.
        // Every return to the title loads a new Expedition, which starts with clean air.
        void SpoilAir()
        {
            if(Part is not ("sedge" or "keepers") && !PlantRun && !BoardingRun && !FreightRun && !LadderRestart && !CaveRun && !BreadRun) FoulAir.Set(game,true);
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

        void Take(Expedition.Station seat) => typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic)
            .Invoke(game,new object[]{seat});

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
            if(IsHost && Part=="homes") RoundHistory();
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

        // run.py discovers each default pair from its <Name>Part.cs file.
        IEnumerator pairChecks;
        IEnumerator PairChecks() => Part switch
        {
            "nursery" => NurseryPart(),
            "deck" => DeckPart(),
            "first" => FirstPart(),
            "freight" => FreightPart(),
            "hold" => HostHull==ShipType.Swift ? SwiftCrash() : DeckPart(),
            "homes" => HomesPart(),
            "regional" => RegionalPart(),
            "steps" => StepsPart(),
            "transit" => TransitPart(),
            "walks" => WalksPart(),
            _ => null
        };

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
                yield return ServerHost();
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
            if(BreadRun) { yield return BreadReturn(); yield break; }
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
            if(Part=="pump") { yield return SwiftPump(); yield break; }
            if(Part=="wells") { yield return SharedPump(); yield break; }
            pairChecks=PairChecks();
            if(Part is "" or "homes") PacketChecks();
            // run.py launches the guest only after the host announces its listener.
            // Keep guest startup and packet checks outside the host's roster timeout.
            if(pairChecks!=null && !IsHost) yield return Sync("ready-to-join");
#if CREW_ORE_RESTART
            if(Part=="orerestart" && OreCase=="legacy") crew.OldMiner();
#endif
            yield return Connect();
            if(pairChecks!=null && IsHost) yield return Sync("ready-to-join");
            if(ServerRun || Part=="server2")
            {
                yield return ServerGuest();
                yield break;
            }
            if(Part=="satellites") { yield return SatellitePair(); yield break; }
            if(Part=="cases") { yield return CasePair(); yield break; }
            if(Part=="openings") { yield return OpeningPair(); yield break; }
            yield return Roster();
            if(pairChecks!=null) yield return pairChecks;
            else if(Part=="parked")
            {
                yield return ParkedPair();
                yield return Sync("complete");
            }
            else if(Part=="")
            {
                // Matched hulls, reversed roles and bad links still exercise the whole journey.
                CheckOwnedTrike();
                yield return World();
                yield return Deck();
                yield return FormParty();
                yield return Freight();
                yield return Depart();
                yield return Outside();
                yield return Transit();
                yield return HostLoss();
            }
            else throw new ArgumentException("Unknown crew part: "+Part);
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
