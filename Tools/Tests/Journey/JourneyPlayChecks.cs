// Two independent Unity batch processes, sharing an empty HELIOPAUSE_SAVE_ROOT
// Swift writes and resumes in separate processes. In --fleet, Kestrel writes with seed 404.
// ReadFlight uses HELIOPAUSE_SHIP=Dray to force a real scene reload into Kestrel.
using System;
using System.Collections.Generic;
using System.IO;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public static partial class Journey
    {
        internal static bool SaveAccepted => SaveError==null && store!=null && store.Problem==null;
    }

    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class JourneyPlayChecks
    {
        const string Key="Heliopause.JourneyChecks.Step";
        const uint Seed=404, Lizards=9u<<19|2050u<<7|1;
        const int SavedKits=2;
        static string DirectoryPath => Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
        public static void WriteFlight() => Begin(1);
        public static void ReadFlight() => Begin(2);
#if UNITY_EDITOR
        public static void Drift() => Begin(6);
#endif

        static void Begin(int step)
        {
            string ship=Environment.GetEnvironmentVariable("HELIOPAUSE_SHIP");
            if(!Application.isBatchMode || !Path.IsPathRooted(DirectoryPath) ||
                (ship!="Swift" && ship!=(step==1?"Kestrel":step==6?"Swift":"Dray")) ||
                Environment.GetEnvironmentVariable("HELIOPAUSE_SITE_SEED")!=Seed.ToString())
                throw new InvalidOperationException("Use a disposable save directory, expected airframe and seed in batch mode.");
            if(step==1 && Directory.Exists(DirectoryPath))
                throw new InvalidOperationException("Use a new scratch directory.");
            Launch(step);
        }

        static void Launch(int step)
        {
#if UNITY_EDITOR
            SessionState.SetInt(Key,step);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Ready();
            EditorApplication.EnterPlaymode();
#else
            playerStep=step;
            JourneyRunner.Tick=Check;
#endif
        }

#if UNITY_EDITOR

        [InitializeOnLoadMethod]
        static void Ready()
        {
            if(SessionState.GetInt(Key,0)!=0) EditorApplication.update+=Check;
        }

#else
        static int playerStep;
#endif

        static void Require(bool ok,string scenario)
        {
            if(!ok) throw new InvalidOperationException(scenario);
            Debug.Log("PASS "+scenario);
        }

        static Expedition preview;
        static void Check()
        {
            if(!Application.isPlaying) return;
            var game=Object.FindAnyObjectByType<Expedition>();
            if(!game || game.Crew==null || ReferenceEquals(game,preview)) return;
#if UNITY_EDITOR
            EditorApplication.update-=Check;
            int step=SessionState.GetInt(Key,0);
            SessionState.EraseInt(Key);
#else
            int step=playerStep;
            JourneyRunner.Tick=null;
#endif
            try
            {
                if(step==5) { BeginSwap(game); return; }
                if(step is 7 or 8) { BeginHands(game,step==8); return; }
#if UNITY_EDITOR
                if(step==6) MeasureDrift(game);
                else
#endif
                if(step==1) Write(game);
                else if(step==4) CheckDoorHabits(game);
                else if(step==2 && game.Hull==ShipType.Swift)
                {
                    Require(Journey.Available && Journey.Seed==Seed && Journey.SavedShip==ShipType.Swift &&
                        Journey.Credits==755,"new process found Swift and her wallet");
                    game.OpenTitle();
                    JourneyRunner.Tick=ReadSwift;
                    Journey.ComeAshore();
                    game.ContinueJourney();
                    return;
                }
                else if(step==2)
                {
                    Require(Journey.Available && Journey.Seed==Seed && Journey.SavedShip==ShipType.Kestrel &&
                        Journey.Credits==755,"new process found the correct airframe and wallet");
                    Require(Fleet.Active==ShipType.Dray,"different airframe active before continue");
                    CheckTrikeParking(game);
                    CheckSpacewalk(game);
                    CheckOpenDoors(game);
                    game.OpenTitle();
                    preview=game;
#if UNITY_EDITOR
                    SessionState.SetInt(Key,3);
                    Ready();
#else
                    Launch(3);
#endif
                    Journey.ComeAshore(); // Exercise recovery at the last dry port after an in-flight save.
                    game.ContinueJourney();
                    return;
                }
                else Read(game);
                Debug.Log(step==6?"PASS drift checked":step==4?"PASS door habits checked":step==1?"PASS journey written":"PASS journey resumed");
                JourneyRunner.Exit(0);
            }
            catch(Exception error)
            {
                Debug.LogException(error);
                JourneyRunner.Exit(1);
            }
        }

        static void ReadSwift()
        {
            var game=Object.FindAnyObjectByType<Expedition>();
            if(!game || game.Crew==null || game.Boarding) return;
            JourneyRunner.Tick=null;
            try
            {
                Require(!game.AtTitle && game.Hull==ShipType.Swift && string.IsNullOrEmpty(game.JourneyError),
                    "Continue enters Swift");
                var saved=new JourneyStore(DirectoryPath).Latest;
                Require(saved.Now.Present && saved.Now.Lies==FlightRecord.Rest.Flying &&
                    game.FreightLanded && !game.EngineOn && OceanWorld.World==saved.Port.World &&
                    Math.Abs(game.Latitude*OceanWorld.Radius-saved.Port.East)<.01 &&
                    Math.Abs(game.SurfaceAngle*OceanWorld.Radius-saved.Port.North)<.01,
                    "recovery from flight returns Swift to the last dry landing");
                Require(game.Manifest.Count==1 && game.Manifest[0]?.Stage==FreightStage.Secured &&
                    game.Manifest.Credits==755 && saved.Ice==0x52e6,
                    "the case, balance and frost survive a restart");
                var damage=game.damage;
                var restored=new JourneyRecord();
                damage.Capture(restored);
                Require(damage.LegsIntact==3 && !damage.LegIntact(0) && damage.Integrity<100 &&
                    Mathf.Abs(damage.Integrity-saved.Integrity)<.01f &&
                    Array.Exists(restored.Strikes,hit=>hit.Torn && hit.Patched) &&
                    damage.LeakCount==1 && damage.StrongestLeak.Hatch,
                    "the patched window stays sealed alongside a broken leg and a leaking hatch");
                SealLeaks(damage);
                CheckSwiftLeg(game);
                Require(damage.CanSeal && damage.LeakRate==0,"patching the hatch seals the cabin");
                damage.Service();
                Require(damage.LegsIntact==4 && damage.Integrity==100 && damage.SurveySites().Count==0,
                    "service restores Swift's gear and hull");
                Debug.Log("PASS journey resumed");
                JourneyRunner.Exit(0);
            }
            catch(Exception error)
            {
                Debug.LogException(error);
                JourneyRunner.Exit(1);
            }
        }

        static void CheckTrikeParking(Expedition game)
        {
            game.Cells.Provision();
            var bike=game.Trike??new CargoTrike(game);
            var initial=TrikeRecord.Capture(bike);
            var cells=game.Cells.Ledger.Snapshot();
            var reserve=bike.Tether.Seconds;
            try
            {
                Require(initial.Parked,"default Dray berth is inside the hold");
                var eye=game.eyes.transform;
                var eyePosition=eye.position;
                var look=eye.rotation;
                eye.SetPositionAndRotation(bike.Root.position+new Vector3(1.1f,.67f,0),Quaternion.LookRotation(Vector3.left));
                Physics.SyncTransforms();
                bike.ToggleService();
                Require(bike.Servicing && !bike.Mount(),"a connected service line prevents a rider taking the seat");
                bike.ToggleService();
                Require(bike.Mount() && bike.TogglePower(),"mount a powered trike before emergency return");
                eye.SetPositionAndRotation(eyePosition,look);
                bike.ReleaseRider();
                Require(bike.Docked && !bike.Riding && !bike.Powered && bike.Root.GetComponent<BoxCollider>().enabled &&
                    bike.Root.position==initial.Position,"emergency dismount restores the chassis without moving it");
                var position=initial.Position+Vector3.right*.32f;
                var rotation=Quaternion.Euler(0,174,0);
                bike.Root.SetPositionAndRotation(position,rotation);
                bike.RestoreCharge(0);
                bike.Tether.Restore(0);
                bike.ToggleService();
                Require(bike.Servicing,"a parked trike can be saved during service");
                var saved=JsonUtility.FromJson<TrikeRecord>(JsonUtility.ToJson(TrikeRecord.Capture(bike)));
                float oxygen=bike.Tether.Seconds;
                var flat=game.Cells.Ledger.Snapshot();
                bike.Root.SetPositionAndRotation(initial.Position,initial.Rotation);
                bike.RestoreCharge(CargoTrike.BatteryKWh);
                bike.Tether.Restore(TrikeTether.Capacity);
                bike.ToggleService();
                Require(bike.Servicing,"service line was live before restore");
                saved.Restore(bike,oxygen);
                Require(game.Cells.Ledger.Restore(flat),"saved cells restored");
                Require(!bike.Servicing && !bike.Tether.Connected && bike.Tether.Seconds==0 &&
                    bike.Docked && bike.ChargeKWh==0 && bike.Root.position==position &&
                    Mathf.Abs(Quaternion.Dot(bike.Root.rotation,rotation))>.999999f,
                    "restored trike keeps custom berth, heading and no charge or air with hoses detached");
                bike.Root.position=position+Vector3.back*20;
                var outside=TrikeRecord.Capture(bike);
                Require(outside.Present && !outside.Parked && bike.ChargeKWh==0,
                    "surface parking keeps charge without attaching a world position to the deck");
            }
            finally
            {
                if(game.Trike==null) bike.Dispose();
                else
                {
                    bike.Root.SetPositionAndRotation(initial.Position,initial.Rotation);
                    game.Cells.Ledger.Restore(cells);
                    bike.Tether.Restore(reserve);
                }
            }
        }

        static void SealLeaks(HullDamage damage)
        {
            for(int i=damage.Mouths.Count-1;i>=0;i--)
            {
                var mouth=damage.Mouths[i];
                foreach(var cell in mouth.Cells) damage.Fill(mouth.Hole.Point+cell,mouth.Need);
            }
        }

        static void Puncture(HullDamage damage)
        {
            Require(damage.ProjectPane(new Vector3(4.3f,1.2f,6.3f),Vector3.left,out var point),
                "test strike reaches real starboard glass");
            damage.Contact(point,Vector3.left,14,0);
            Require(damage.GlassOpen && !damage.CanSeal,"direct puncture vents cabin");
        }

        // What O reports and what a crew can see have to agree. The shape of the
        // hull is a function of the saved wounds, so measure that function.
        static void CheckVisibleDamage(Expedition game)
        {
            var hull=game.damage;
            bool found=hull.skin.Surface(new Vector3(-9,1.5f,-1.2f),Vector3.right,out var flank);
            found&=hull.skin.Surface(new Vector3(0,9,-1.2f),Vector3.down,out var crown);
            Require(found,"the flank and crown have plates");
            var skin=new List<Vector3>();
            foreach(var part in game.Model.Parts)
                if(KestrelLiner.Plating(part) && HullSkin.Cutter.Fixed(part))
                    skin.AddRange(Array.FindAll(part.Mesh.vertices,p=>Mathf.Repeat(p.z*37,1)<.12f));
            float Moved(Vector3 p) => (hull.skin.WetSurface(p)-p).magnitude;
            float last=0;
            foreach(float speed in new[]{ 5f,8,15,30,50 })
            {
                hull.Contact(flank,Vector3.right,speed,0);
                float depth=0;
                foreach(var p in skin) depth+=Moved(p);
                depth/=skin.Count*.001f;
                Require(depth>last*1.04f,$"a {speed} m/s blow folds more metal than a softer one, {depth:F2} mm over the whole hull");
                last=depth;
                hull.Service();
                Require(Moved(flank)==0,"a serviced hull is whole");
            }

            int bumps=0;
            for(;bumps<200 && hull.Integrity>1;bumps++) hull.Contact(flank+new Vector3(0,0,(bumps%5-2)*.6f),Vector3.right,9,0);
            var bent=hull.skin.WetSurface(flank);
            foreach(var part in game.Model.Parts)
            {
                if(!KestrelLiner.Plating(part) || !HullSkin.Cutter.Fixed(part)) continue;
                foreach(var p in part.Mesh.vertices)
                {
                    var q=hull.skin.WetSurface(p);
                    if(q!=p && game.Hull.Walls.Clearance(q)<Mathf.Min(0,game.Hull.Walls.Clearance(p))-.02f)
                        throw new InvalidOperationException($"{part.Name} folds into the cabin at {q}");
                }
            }
            var saved=new JourneyRecord();
            hull.Capture(saved);
            saved.Integrity=0;
            saved.FrameAnchor=crown;
            saved.Frames=new[]{new HullDamage.FrameRecord { Point=crown }};
            saved=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(saved));
            hull.Service();
            hull.Restore(saved);
            Require(hull.Integrity==10 && hull.skin.WetSurface(flank)==bent && Moved(crown)==0,"legacy save keeps local dents and restores drive integrity");
            hull.Service();

            // The control jets are bolted to that skin. They cannot stay behind.
            var ports=KestrelDrives.Ports(game,game.Model).GetComponent<MeshFilter>();
            var jets=ports.sharedMesh;
            hull.Contact(new Vector3(5.93f,1.05f,-9.6f),Vector3.left,30,0);
            hull.skin.Pump(true);
            Require(ports.sharedMesh!=jets && hull.skin.Whole(ports.GetComponent<MeshRenderer>(),out var whole,out _) && whole==jets,
                "control jets move with the plates round them");
            hull.Service();
            hull.skin.Pump(true);
            Require(ports.sharedMesh==jets,"serviced control jets sit in their sockets");

            hull.Corrode(40);
            Require(hull.Erosion is >.39f and <.41f,"lost metal shows as worn plates");
            hull.Corrode(100);
            Require(hull.Erosion==1 && hull.Integrity>0,"corrosion wears the hull without disabling propulsion");
            hull.Service();
            hull.skin.Pump(true);
            Require(hull.skin.Settled,"the worker leaves nothing behind");
        }

        static void CheckSurveyMaterial(Expedition game,Vector3 leak)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            foreach(var part in game.Model.Parts)
            {
                if(part.Path!="Kestrel/Upper aeroshell" || !part.Renderer.enabled || part.Renderer.forceRenderingOff) continue;
                var finish=part.Renderer.sharedMaterial;
                game.damage.SetSurvey(game,true);
                try
                {
                    var survey=part.Renderer.sharedMaterial;
                    Require(game.damage.Surveying && survey!=finish && survey.GetFloat("_DamageCount")>=1,
                        "O replaces the live plate finish with a populated structural survey");
                    var anchors=survey.GetVectorArray("_Anchors");
                    Require(anchors[0].w>0 && (Vector3)anchors[0]==leak,
                        "the survey shader receives the open breach first");
                }
                finally { game.damage.SetSurvey(game,false); }
                Require(part.Renderer.sharedMaterial==finish,"releasing O restores the plate finish");
                return;
            }
            throw new InvalidOperationException("No visible upper aeroshell available for damage survey");
        }

        const double PinLatitude=.123456789123, PinLongitude=-2.4829861272;

        static void CheckSavedPins(JourneyRecord saved)
        {
            Require(saved.SurfacePins?.Count==5 && saved.Valid(),"multiple personal pins on independent worlds");
            saved.SurfacePins=JsonUtility.FromJson<JourneyRecord>("{}").SurfacePins;
            Require(saved.Valid(),"older journey without personal pins remains valid");
            var older=new StarMap();
            older.RestorePins(new() {new SurfacePinRecord {World=1,Latitude=.1},new SurfacePinRecord {World=1,Latitude=.2}});
            Require(older.SurfacePinCount(1)==2 && older.Followed(1)==1 && older.FollowedName(1)=="Place 2",
                "pins from before names get one, and the last of each world stays followed");
            older.RestorePins(new() {new SurfacePinRecord {World=1,Name="<b>\u0007 A\ud83d ",Kind=99}});
            Require(older.Place(1,0).Name=="b A" && older.Place(1,0).Kind==PlaceKind.Flag && older.Followed(1)<0,
                "a damaged name or unknown sign is repaired, never fatal to the save");
            // A place that does not hold up is dropped. The flight always loads.
            var pin=new SurfacePinRecord {World=1,Latitude=.3,Longitude=-.1,Name="Home"};
            var again=pin;
            (again.Name,again.Followed)=("Home too",true);
            saved.SurfacePins=new() {pin,again};
            older.RestorePins(saved.SurfacePins);
            Require(saved.Valid() && older.SurfacePinCount(1)==1 && older.FollowedName(1)=="Home",
                "two saved places on one spot become one and the flight still loads");
            saved.SurfacePins.Clear();
            for(int i=0;i<=StarMap.SurfacePinLimit;i++)
                saved.SurfacePins.Add(new SurfacePinRecord {World=0,Longitude=i*.1,Name="P"});
            saved.SurfacePins.Add(new SurfacePinRecord {World=1,Longitude=0,Name="P"});
            foreach(var (world,latitude,longitude) in new[]{(-1,0d,0d),(OceanWorld.WorldCount,0,0),(2,double.NaN,0),
                (2,0,double.PositiveInfinity),(2,-1.6,0),(2,0,3.15)})
                saved.SurfacePins.Add(new SurfacePinRecord {World=world,Latitude=latitude,Longitude=longitude});
            older.RestorePins(saved.SurfacePins);
            Require(saved.Valid() && older.SurfacePinCount(0)==StarMap.SurfacePinLimit && older.SurfacePinCount(1)==1 &&
                older.SurfacePinCount(2)==0,"excess places, unknown worlds and malformed coordinates are left out");
        }

        static void CheckBoardingSave(Expedition game)
        {
            var home=new JourneyStore(DirectoryPath).Latest;
            Doors(game,true,false);
            var ladder=game.steps.Rungs();
            Ashore(game,ladder.Stand);
            game.Face(90*game.Hull.Entry.Out);
            Journey.Save(game);
            var porch=new JourneyStore(DirectoryPath).Latest;
            // The old stairs ran through what is now solid hull.
            var old=porch.Now;
            old.Pilot.Feet=new(4.6f,-.45f,-4.1f);
            game.RestoreJourney(porch,old);
            Require(game.steps.OnPorch(game.transform.position) && game.transform.position.y>=ladder.Edge.y,
                $"old stair save wakes on the porch at {game.transform.position:F2}");
            game.RestoreJourney(porch,porch.Now);
            Require(game.HatchRequested && game.steps.OnPorch(game.transform.position) &&
                game.transform.position==porch.Now.Pilot.Feet,"the open door and standing place survive a reload");
            // Live steps the pilot and flight without the ladder's LateUpdate.
            typeof(BoardingSteps).GetMethod("TickLadder",Hidden).Invoke(game.steps,new object[]{2f});
            Live(game,3,Vector3.forward,until:()=>game.Feet.OnDoorLadder && game.transform.position.y<ladder.Edge.y-2*BoardingLadder.Pitch);
            Require(game.Feet.OnDoorLadder,$"down the ladder to {game.transform.position:F2}");
            Journey.Save(game);
            var climb=new JourneyStore(DirectoryPath).Latest;
            game.RestoreJourney(home,home.Now);
            game.RestoreJourney(climb,climb.Now);
            Require(climb.Now.Pilot.Ladder==1 && game.Feet.OnDoorLadder &&
                Mathf.Abs(game.transform.position.y-climb.Now.Pilot.Feet.y)<.1f,
                $"back on the ladder at {game.transform.position:F2}, saved at {climb.Now.Pilot.Feet:F2}");
            game.Face(-90*game.Hull.Entry.Out);
            Live(game,6,Vector3.forward,until:()=>!game.Feet.OnRungs && !game.Outside);
            Require(!game.Feet.OnRungs && !game.Outside && game.Recovery==0,"climbed back aboard after loading");
            game.RestoreJourney(home,home.Now);
        }

        static void CheckSwiftLeg(Expedition game)
        {
            var sites=game.damage.SurveySites();
            Require(sites.Count>0 && sites[0].Critical && sites[0].Label=="Landing leg broken" &&
                sites[0].Point==game.Hull.Legs[0].Socket,"the broken leg marks Swift's fore port socket");
        }

        static void Write(Expedition game)
        {
            Require(!Journey.Available && Journey.Summary=="","no previous journey on first boot");
            game.OpenTitle();
            game.NewJourney();
            Require(Journey.Available && Journey.Seed==Seed,"initial safe landing committed");
            game.damage.Ice=new IceLoad(0x52e6);
            Journey.Save(game);
            game.damage.Ice=default;
            var initial=new JourneyStore(DirectoryPath).Latest;
            game.RestoreJourney(initial);
            Require(game.damage.Ice.Packed==0x52e6,"hull and drive frost survive a reload independently");
            if(game.Hull==ShipType.Swift)
            {
                var box=Shipment.EmptyBox();
                box.Rest=game.Hull.Floor;
                box.Turn=Quaternion.identity;
                Require(game.Manifest.Restore(new[]{box},755),"one ore box on Swift's deck");
                Journey.Save(game);
                game.Local.ManualEntry(.031,.02,10000,Vector3.forward*300);
                var damage=game.damage;
                damage.Contact(LandingGear.Feet[0],Vector3.up,8,2);
                CheckSwiftLeg(game);
                Require(damage.skin.Plating.Glazed(new Vector3(1.75f,1.45f,2.05f),Vector3.left,out var glass),
                    "strike reaches Swift's starboard helm window");
                damage.Contact(glass,Vector3.left,14,0);
                Require(damage.LeakCount==1 && damage.StrongestLeak.Pane==HullDamage.Pane.Observation,
                    "a punctured helm window vents Swift");
                float wear=damage.Integrity;
                SealLeaks(damage);
                damage.Restitch();
                Require(damage.CanSeal && damage.LeakRate==0 && damage.Integrity==wear && damage.LegsIntact==3,
                    "foam seals the window and leaves hull wear and strut loss");
                damage.RackHatch();
                Require(damage.LeakCount==1 && damage.StrongestLeak.Hatch,"a later strike opens the hatch gasket");
                Journey.Save(game);
                var flight=new JourneyStore(DirectoryPath).Latest;
                Require(Journey.SaveError==null && Journey.Credits==755 && flight.Now.Present &&
                    flight.Now.Lies==FlightRecord.Rest.Flying && flight.Port.World==initial.Port.World &&
                    Math.Abs(flight.Port.East-initial.Port.East)<.01 && Math.Abs(flight.Port.North-initial.Port.North)<.01,
                    "Swift saved in flight with her last dry port");
                return;
            }
            CheckBoardingSave(game);
            CheckSpacewalk(game);
            CheckOpenDoors(game);
            CheckSavedOutside(game);
            var job=Shipment.EmptyBox();
            job.Slot=2;
            LandingSite site=default;
            for(int i=0;i<8192;i++)
            {
                var h=OceanWorld.SiteSeed(1,1,i);
                int x=((int)(h & 32767)-16384)*4, z=((int)(h>>16)-16384)*4;
                float y=OceanWorld.IntactHeight(1,x,z,0);
                if(y>=3 && LandingSite.Survey(1,x,z,y,out site,out _)) break;
            }
            Require(site.Normal.y>0,"destination has a dry surveyed landing");
            Require(game.Manifest.Restore(new[] { job },755),"one ore box aboard");
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            game.Power.Tick(60,0,true,1,0);
            game.damage.Contact(LandingGear.Feet[0],Vector3.up,8,2);
            var strut=game.damage.SurveySites();
            Require(strut.Count==1 && strut[0].Label=="Landing leg broken" &&
                strut[0].Critical && strut[0].Point==KestrelGear.Socket(0),"the broken landing leg marks its socket");
            Require(Instruments.SurveyRepair(game).first=="On the map, open Ship to repair.",
                "the survey directs the pilot to the Ship tab on the map for landing leg repair");
            game.damage.Touchdown(8,Vector3.up,false,false);
            Puncture(game.damage);
            float integrity=game.damage.Integrity;
            SealLeaks(game.damage);
            game.damage.Restitch(); // FoamYard refreshes the glass when the seal dries.
            Require(game.damage.CanSeal && !game.damage.GlassOpen && game.damage.LeakRate==0 &&
                game.damage.GlassCracked(HullDamage.Pane.Starboard) &&
                game.damage.Integrity==integrity && game.damage.LegsIntact==3,
                "emergency patch seals the puncture and preserves cracking, hull wear and strut loss");
            game.damage.Contact(new Vector3(2.749f,1.0215f,-3.183f),Vector3.left,17,0);
            Require(game.damage.LeakCount==1 && game.damage.StrongestLeak.Hatch,"new hatch fault after patch");
            var pack=new JourneyRecord();
            game.Pack.Capture(pack);
            Require(pack.Pack[6].Item==Inventory.Tool.Grip,"new flight starts with the multi-tool on key 7");
            pack.Pack[6].Mode=GripMode.Look;
            (pack.Pack[6],pack.Pack[17])=(pack.Pack[17],pack.Pack[6]);
            pack.Pack[0].Charge=84.5;
            game.Pack.Restore(pack);
            var pitch=new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor, Anchor=new HomeAnchor { World=OceanWorld.World,
                East=game.Latitude*OceanWorld.Radius+34, North=game.SurfaceAngle*OceanWorld.Radius+21, Level=game.Local.Position.y, Heading=70 } };
            Require(game.Home.Ledger.Commit(pitch,new JourneyChecks.Flat(),out var camp)==HomeRefusal.None &&
                game.Home.Ledger.Commit(new HomeEdit { Action=HomeAction.Haul, Site=camp.Id, Amount=200 },new JourneyChecks.Flat(),out _)==HomeRefusal.None,"pitch a shelter beside the ship and carry stock over");
            camp.Name="Low Harbour";
            // A post sixteen metres from the hull with its cable in the ship, and a battery.
            var beside=camp.Local(game.Latitude*OceanWorld.Radius+15,game.SurfaceAngle*OceanWorld.Radius+5);
            var post=new HomeFitting { Id=1, Kind=HomeKind.PowerPost, Mount=HomeMount.Ground };
            post.Set(new Vector3(beside.x,-1.5f,beside.y),0);
            camp.Fittings[1]=post;
            camp.Fittings[2]=new HomeFitting { Id=2, Kind=HomeKind.Battery, Mount=HomeMount.Floor };
            HomeLedger.Settle(camp);
            camp.Power.Set(2,true,5.5);
            camp.Cable=new HomeCable { Carrier=-1, Ship=game.FreightPeer, Lever=HomeLever.Off };
            game.Stores.Slots[3]=ItemStack.Of(Inventory.Tool.Kit,SavedKits);
            Require(game.FreightLanded,"manual landing registered");
            Require(game.Map.SetSurfacePin(0,.1,.2) && game.Map.SetSurfacePin(0,PinLatitude,PinLongitude) &&
                game.Map.SetSurfacePin(0,-.27,.93) && game.Map.SetSurfacePin(0,PinLatitude,PinLongitude) &&
                game.Map.SetSurfacePin(1,-.72,1.1) && game.Map.SetSurfacePin(2,0,0) && game.Map.ClearSurfacePin(2),
                "place, follow and clear personal pins on independent worlds");
            int home=game.Map.AddPlace(3,.4,-.6,"  Home\u202e on\n the   ridge ",PlaceKind.Home);
            Require(home==0 && game.Map.Followed(3)<0 && game.Map.Place(3,0).Name=="Home on the ridge",
                "a named place is cleaned and does not take over guidance");
            // Mark the ship, delete it, mark it again and undo. Then a shelter
            // finished twice on one spot. Neither may ever block a save.
            int aground=OceanWorld.World,settled=game.Map.SurfacePinCount(aground);
            Require(game.Map.Mark(game,true),"mark the landed ship");
            game.Map.Delete(game,aground,settled);
            Require(game.Map.Mark(game,true),"mark it again on the same spot");
            game.Map.Undo(game);
            int hut=game.Map.AddPlace(aground,.31,.32,"Hut",PlaceKind.Home);
            Require(game.Map.AddPlace(aground,.31,.32,"Hut again",PlaceKind.Camp)==hut && game.Map.Place(aground,hut).Name=="Hut" &&
                game.Map.SurfacePinCount(aground)==settled+2,"one spot holds one place");
            Journey.Save(game);
            Require(new JourneyStore(DirectoryPath).Latest.SurfacePins.FindAll(p=>p.World==aground).Count==settled+2 &&
                Journey.SaveAccepted,"the flight still saves after an undo on a spot marked again");
            game.Map.Delete(game,aground,hut);
            game.Map.Delete(game,aground,settled);
            int here=OceanWorld.World;
            OceanWorld.World=1;
            LifeLedger.Add(LifeLedger.Compose(Lizards,FaunaKinds.Sailback,0,60,LifeClock.Now,LifeCause.People));
            LifeLedger.Judge(Lizards,-1);
            OceanWorld.World=here;
            // A low flight across the date line keeps counting up.
            var north=typeof(ProximityFlight).GetField("north",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            north.SetValue(game.Local,site.North+2*Math.PI*OceanWorld.Radius);
            Journey.Save(game);
            Require(new JourneyStore(DirectoryPath).Latest is { Port:{ World:1 } } beyond && Math.Abs(beyond.Port.North-site.North)<.01,
                "a landing past the date line is saved");
            north.SetValue(game.Local,site.North);
            Journey.Save(game);
            game.Local.Lift();
            game.Local.ManualEntry(.031,.02,10000,Vector3.forward*300);
            Require(game.Manifest[2].Take(Stuff.Lump(Matter.Quartz,.5f))==1,"one lump added in flight");
            // After another warp the return leg points at the departed port.
            OceanWorld.World=3;
            Require(game.Route.Select(1),"arrival selected return to previous port");
            Journey.Tick(game,21);
            Require(Journey.Available,"an autosave has reached the disk"); // Asking waits for it.
            var latest=new JourneyStore(DirectoryPath).Latest;
            Require(latest.Port.World==1 && Math.Abs(latest.Port.East-site.East)<.01 &&
                latest.Cargo[0].Filled==1,"in-flight update retains last safe landing");
            // What a crew flight does. It saves places and nothing else.
            game.Map.AddPlace(2,0,.5,"Crew camp",PlaceKind.Camp);
            Journey.KeepPlaces(game);
            var kept=new JourneyStore(DirectoryPath).Latest;
            Require(kept.SurfacePins.Count==latest.SurfacePins.Count+1 && kept.Credits==latest.Credits &&
                kept.Epoch==latest.Epoch && kept.Cargo[0].Filled==1 && kept.Port.East==latest.Port.East,
                "keeping a place outside a solo flight changes only the places");
            game.Map.SetSurfacePin(2,0,.5);
            game.Map.ClearSurfacePin(2);
            Journey.KeepPlaces(game);
            CheckSavedPins(latest);
            // Recreate a mixed save at the file boundary. Live manifests only admit ore.
            var old=new Shipment { Id="e54520cabfe546078e1aa18c6cd512be", Name="Storm recorder",
                Destination=1, LoadedOnce=true, Stage=FreightStage.Secured, Condition=.55f };
            LegacyFreight.Reprice(old);
            // CheckSavedPins has filled its record with pins of its own.
            var mixed=new JourneyStore(DirectoryPath).Latest;
            mixed.Cargo=new[]{old,mixed.Cargo[0]};
            Require(new JourneyStore(DirectoryPath).Write(mixed),"mixed cargo written for Continue");
            CheckLifeSupport(game,initial);
            // The player saves a live solo flight on quit. Leave the life
            // support setup at the title so it cannot replace the mixed save.
            game.OpenTitle();
        }

        static void Read(Expedition game)
        {
            Require(!game.AtTitle && Fleet.Active==ShipType.Kestrel && string.IsNullOrEmpty(game.JourneyError),
                "continue switches preview vessel and enters Kestrel");
            Require(OceanWorld.World==1 && game.FreightLanded && !game.EngineOn,"dry restart on destination world");
            Require(game.Route.TargetWorld==3,"interrupted return leg preserves intended non-adjacent world");
            Require(game.Map.SurfacePinCount(0)==3 && game.Map.TrySurfacePin(0,0,out double lat,out double lon) &&
                Math.Abs(lat-.1)<1e-10 && Math.Abs(lon-.2)<1e-10 &&
                game.Map.TrySurfacePin(0,2,out lat,out lon) && Math.Abs(lat+.27)<1e-10 && Math.Abs(lon-.93)<1e-10 &&
                game.Map.TrySurfacePin(0,out lat,out lon) &&
                Math.Abs(lat-PinLatitude)<1e-10 && Math.Abs(lon-PinLongitude)<1e-10 &&
                game.Map.TrySurfacePin(1,out lat,out lon) && Math.Abs(lat+.72)<1e-10 && Math.Abs(lon-1.1)<1e-10 &&
                !game.Map.TrySurfacePin(2,out _,out _) && !game.Map.TrySurfacePin(3,out _,out _) &&
                game.Map.SurfacePinCount(3)==1 && game.Map.Place(3,0) is {Name:"Home on the ridge",Kind:PlaceKind.Home,Shared:false},
                "pin order and tracked landmarks survive restart independently of freight and the active destination");
            Require(LifeLedger.Dead(Lizards,0,60) && LifeLedger.Trust(Lizards)<-.9f,"the herds remember who was shot and by whom");
            var old=new Shipment { Destination=1, Condition=.55f };
            LegacyFreight.Reprice(old);
            Require(game.Manifest.Count==1 && game.Manifest[0]==null && game.Manifest[2] is { Own:true, Filled:1 } &&
                game.Manifest.Credits==755+old.Value,"Continue settles old freight and keeps the sparse ore slot");
            Require(game.damage.LegsIntact==3 && !game.damage.LegIntact(0) && game.damage.Integrity is >77 and <79 &&
                game.Power.Percent<100,"physical strut loss, hull and battery restored");
            Require(game.Pack.Store.Slots[17] is { Item:Inventory.Tool.Grip, Mode:GripMode.Look } &&
                game.Pack.Reserve==84.5,"Continue restores the multi-tool in slot 18 in Look mode and the remaining air");
            var kept=game.Home.Ledger;
            Require(kept.Sites.Count==1 && kept.Sites[0].Name=="Low Harbour" && kept.Sites[0].Parts.Count==6 && kept.Sites[0].Rooms.Count==1 &&
                kept.Sites[0].Stock==200,"the shelter keeps its stock");
            Require(game.Stores.Slots[3].Empty,"continue empties the saved building crate slot");
            Require(kept.Stock(0)==HomeLedger.Issued-200+SavedKits*Items.KitKg,"continue adds the unpacked crates to the ship's racks exactly once");
            Require(game.Home.Fed(game.FreightPeer)==kept.Sites[0] && Math.Abs(kept.Sites[0].Power.Of(2)-5.5)<.02,"the ship is still on the cable and the battery holds its charge");
            Require(Homes.Occupied(kept.Sites[0].Anchor.World,kept.Sites[0].Anchor.East,kept.Sites[0].Anchor.North,.5f),"nothing grows through it");
            Require(!Journey.Resume(game) && game.damage.LegsIntact==3,"repeated continue cannot duplicate damage");
            var hull=game.damage;
            Require(!hull.GlassOpen && hull.GlassCracked(HullDamage.Pane.Starboard) &&
                hull.LeakCount==1 && hull.StrongestLeak.Hatch,"old patch and later leak remain independent");
            SealLeaks(hull);
            Puncture(hull);
            hull.Corrode(100);
            var sites=hull.SurveySites();
            Require(sites.Count>=2 && sites[0].Label==hull.StrongestLeak.Fault &&
                sites[1].Label=="Landing leg broken","breach and missing gear remain independently visible");
            SealLeaks(hull);
            Require(hull.CanSeal && hull.Fault=="" && hull.Integrity>0 && hull.LegsIntact==3 &&
                hull.SurveySites()[0].Label=="Landing leg broken","sealing leaves gear damage visible");
            hull.Service();
            hull.Contact(new Vector3(80,0,0),Vector3.left,80,0);
            Require(hull.Integrity==100 && hull.SurveySites().Count==0,
                "a sweep missing every physical part cannot damage the ship");
            hull.Touchdown(58,Vector3.up,false,false);
            Puncture(hull);
            sites=hull.SurveySites();
            Require(sites[0].Label==hull.StrongestLeak.Fault,"a later breach leads the survey");
            CheckSurveyMaterial(game,hull.StrongestLeak.Point);
            SealLeaks(hull);
            hull.Service();
            CheckVisibleDamage(game);
            var state=new JourneyRecord();
            hull.Capture(state);
            Require(state.Strikes.Length==0 && state.LostGear==0 && state.Integrity==100,
                "full service clears all wear and patch records");
            CheckImpactBearing(game);
            var older=new JourneyStore(DirectoryPath).Latest;
            Require(older.Plotted && older.Target==3,"the save says that the pilot chose the course");
            older.Stores=new ItemStack[ItemStore.Ship];
            older.Stores[0]=ItemStack.Of(Inventory.Tool.Steel,7);
            foreach(bool chosen in new[]{false,true})
            {
                older.Plotted=chosen;
                game.Route.ClearDestination();
                game.RestoreJourney(older);
                Require(game.Stores.Holds(Inventory.Tool.Steel)==7 && game.Stores.Holds(Inventory.Tool.Carbon)==0,
                    "continue keeps the bars left in an older save without adding new stock");
                Require(game.Route.DestinationSet==chosen,chosen?"a chosen course survives continue":
                    "a save from before that mark opens without a destination");
            }
            // A new flight over the old save, without loading the scene again. Nothing stands on its worlds.
            Require(kept.Sites.Count==1,"a home stands before the new flight");
            Journey.Start(game,405);
            Require(Journey.Available,"an autosave has reached the disk"); // Asking waits for it.
            var next=new JourneyStore(DirectoryPath).Latest;
            Require(next.Seed==405 && kept.Sites.Count==0 && kept.Unread.Count==0 && !(next.Homes.Sites?.Length>0) && kept.Stock(0)==HomeLedger.Issued,
                $"a new flight starts on worlds without homes and with full racks, {kept.Stock(0)} kg");
            CheckBuriedJourney(game);
        }

        // A wreck in the ground through the real save file and back.
        static void CheckBuriedJourney(Expedition game)
        {
            var flight=game.Local;
            var site=LandingSite.Current;
            game.damage.Service();
            game.StopTurn(Quaternion.Euler(8,0,0));
            flight.ManualEntry(site.Latitude,site.Longitude,site.Deck+24,new Vector3(0,-78,45));
            for(int i=0;i<900 && !flight.Embedded;i++) flight.Tick(game,Vector3.zero,1f/60,game.Rotation);
            Require(flight.Embedded && game.FreightLanded && game.damage.Scour.Any,"a hard arrival leaves the ship in the ground and its skin scoured");
            double x=flight.Latitude*OceanWorld.Radius+14,z=flight.Longitude*OceanWorld.Radius;
            float turf=OceanWorld.Height(x,z);
            for(int i=0;i<4;i++) GroundJudge.Now(OceanWorld.World,new GroundChange(GroundKind.Dig,x,turf-.5-i*.8,z,new Unity.Mathematics.float3(2,-.4f,1),1.1f));
            GroundJudge.Now(OceanWorld.World,GroundJudge.Heap(x+9,OceanWorld.Height(x+9,z),z,12,0,0,0));
            // Once its banks have slid, which takes two seconds that pass between
            // no two lines of this check.
            float[] Lie()
            {
                var heights=new float[41*41];
                for(int i=0;i<heights.Length;i++)
                {
                    double e=x-10+i%41*.5,n=z-10+i/41*.5;
                    if(!GroundLedger.TryField(e,n,out var field)) { heights[i]=OceanWorld.Height(e,n); continue; }
                    field.rest=true;
                    heights[i]=field.Ask(GroundField.Query.Top,e,n);
                }
                return heights;
            }
            var ground=Lie();
            int records=GroundLog.Order.Count,bites=GroundLedger.Count;
            Require(bites>=5 && ground[20*41+20]<turf-2,$"{bites} bites and heaps lie beside the wreck, {turf-ground[20*41+20]:F1} m deep");
            Journey.Save(game);
            var saved=new JourneyStore(DirectoryPath).Latest;
            Require(saved.Port.Buried && saved.Version==JourneyRecord.Grips && saved.Ground.Length>0 && saved.Strikes.Length>1,
                "its save carries the ground and a version that older builds refuse");
            var (pose,deck,wear,integrity,legs)=(game.Rotation,flight.Position.y,game.damage.Scour,game.damage.Integrity,game.damage.LegsIntact);
            float share=flight.Buried;
            int strokes=ImpactField.Count;
            ImpactField.Reset();
            game.damage.Service();
            Require(!game.damage.Scour.Any,"service cleans the hull");
            flight.ManualEntry(site.Latitude+.001,site.Longitude,site.Deck+400,Vector3.zero);
            game.RestoreJourney(saved);
            Require(flight.Embedded && !flight.Active && Mathf.Abs(flight.Position.y-deck)<.01f && Quaternion.Angle(game.Rotation,pose)<.1f &&
                Mathf.Abs(flight.Buried-share)<.06f && ImpactField.Count==strokes && game.damage.Scour.Equals(wear) &&
                Mathf.Abs(game.damage.Integrity-integrity)<.01f && game.damage.LegsIntact==legs,
                $"continue finds the wreck in its hole, {flight.Buried:P0} in the ground after {share:P0}, with {legs} legs and {integrity:F0}% hull");
            var again=Lie();
            Require(GroundLog.Order.Count==records && GroundLedger.Count==bites && System.MemoryExtensions.SequenceEqual<float>(ground,again),
                $"continue finds the pit and the heap beside it as they were, {records} records in {saved.Ground.Length} characters");
            // Years of digging have to fit into the file as well.
            var crater=GroundLog.Order.Find(r=>r.Crash);
            while(!GroundLog.Full) GroundLog.Order.Add(crater);
            saved.Ground=GroundLog.Capture();
            GroundLog.Order.RemoveRange(records,GroundLog.Order.Count-records);
            Require(new JourneyStore(DirectoryPath).Write(saved) && new JourneyStore(DirectoryPath).Latest?.Ground==saved.Ground,
                $"a full ground log of {GroundLog.Limit} records and {saved.Ground.Length} characters is saved and read again");
            Journey.Save(game);
        }
    }
}
