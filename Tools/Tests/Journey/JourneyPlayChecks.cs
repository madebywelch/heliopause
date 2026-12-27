#if UNITY_EDITOR
// Two independent Unity batch processes, sharing an empty HELIOPAUSE_SAVE_ROOT
// WriteFlight starts with HELIOPAUSE_SHIP=Kestrel and HELIOPAUSE_SITE_SEED=404.
// ReadFlight uses HELIOPAUSE_SHIP=Sounder to force a real scene reload into Kestrel.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class JourneyPlayChecks
    {
        const string Key="Heliopause.JourneyChecks.Step";
        const uint Seed=404;
        static string DirectoryPath => Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
        public static void WriteFlight() => Begin(1);
        public static void ReadFlight() => Begin(2);

        static void Begin(int step)
        {
            if(!Application.isBatchMode || !Path.IsPathRooted(DirectoryPath) ||
                Environment.GetEnvironmentVariable("HELIOPAUSE_SHIP")!=(step==1?"Kestrel":"Sounder") ||
                Environment.GetEnvironmentVariable("HELIOPAUSE_SITE_SEED")!=Seed.ToString())
                throw new InvalidOperationException("Use a disposable save directory, expected airframe and seed in batch mode.");
            if(step==1 && Directory.Exists(DirectoryPath))
                throw new InvalidOperationException("Use a new scratch directory.");
            SessionState.SetInt(Key,step);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Ready();
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Ready()
        {
            if(SessionState.GetInt(Key,0)!=0) EditorApplication.update+=Check;
        }

        static void Require(bool ok,string scenario)
        {
            if(!ok) throw new InvalidOperationException(scenario);
            Debug.Log("PASS "+scenario);
        }

        static Expedition preview;
        static void Check()
        {
            if(!EditorApplication.isPlaying) return;
            var game=Object.FindAnyObjectByType<Expedition>();
            if(!game || game.Crew==null || ReferenceEquals(game,preview)) return;
            EditorApplication.update-=Check;
            int step=SessionState.GetInt(Key,0);
            SessionState.EraseInt(Key);
            try
            {
                if(step==1) Write(game);
                else if(step==2)
                {
                    Require(Journey.Available && Journey.Seed==Seed && Journey.SavedShip==ShipType.Kestrel &&
                        Journey.Credits==755,"new process found the correct airframe and wallet");
                    Require(Sounder.Active,"different airframe active before continue");
                    CheckTrikeParking(game);
                    CheckOrbitalRecovery(game);
                    game.OpenTitle();
                    preview=game;
                    SessionState.SetInt(Key,3);
                    Ready();
                    game.ContinueJourney();
                    return;
                }
                else Read(game);
                Debug.Log(step==1?"PASS journey written":"PASS journey resumed");
                EditorApplication.Exit(0);
            }
            catch(Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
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
                Require(initial.Parked,"default Sounder berth is inside the hold");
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

        static void CheckOrbitalRecovery(Expedition game)
        {
            var orbit=typeof(Expedition).GetProperty(nameof(Expedition.InOrbit));
            orbit.SetValue(game,true);
            game.CargoRamp.Pose(1,0);
            game.Feet.Reset();
            var air=game.SuitSeconds;
            game.transform.position=game.CargoRamp.Tip+Vector3.up*.5f;
            game.LifeSupport(.02f);
            Require(game.Outside && game.OnSuit && game.Recovery==0,"jump over the orbital ramp stays outside");
            game.transform.position+=Vector3.down*4;
            game.LifeSupport(.02f);
            Require(!game.Outside && game.Recovery==1 && game.Seat==Expedition.Station.Walking &&
                game.Feet.VerticalSpeed==0 && game.SuitSeconds<air && !game.OnSuit,
                "orbital fall returns to the aisle without refilling the suit");
            game.CargoRamp.Pose(0,0);
            orbit.SetValue(game,false);
        }

        static void Puncture(HullDamage damage)
        {
            Require(damage.ProjectPane(new Vector3(4.3f,1.2f,6.3f),Vector3.left,out var point),
                "test strike reaches real starboard glass");
            damage.Contact(point,Vector3.left,14,0);
            Require(damage.GlassOpen && !damage.CanSeal,"direct puncture vents cabin");
        }

        static void CheckSurveyMaterial(Expedition game,Vector3 failed,Vector3 leak)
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
                    Require(game.damage.Surveying && survey!=finish && survey.GetFloat("_DamageCount")>=2,
                        "O replaces the live plate finish with a populated structural survey");
                    var anchors=survey.GetVectorArray("_Anchors");
                    Require(anchors[0].w>0 && anchors[1].w>0 && (Vector3)anchors[0]==failed && (Vector3)anchors[1]==leak,
                        "the survey shader receives the failed frame and open breach first");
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
            Require(saved.SurfacePins?.Count==4 && saved.Valid(),"multiple personal pins on independent worlds");
            saved.SurfacePins=JsonUtility.FromJson<JourneyRecord>("{}").SurfacePins;
            Require(saved.Valid(),"older journey without personal pins remains valid");
            var pin=new SurfacePinRecord {World=1,Latitude=.3,Longitude=-.1};
            saved.SurfacePins=new() {pin,pin};
            Require(!saved.Valid(),"duplicate personal pins for one planet rejected");
            saved.SurfacePins.Clear();
            for(int i=0;i<StarMap.SurfacePinLimit;i++)
                saved.SurfacePins.Add(new SurfacePinRecord {World=0,Longitude=i*.1});
            saved.SurfacePins.Add(new SurfacePinRecord {World=1,Longitude=0});
            Require(saved.Valid(),"a full world still permits the same coordinates on another planet");
            saved.SurfacePins.Add(new SurfacePinRecord {World=0,Longitude=-1});
            Require(!saved.Valid(),"excess pins on one planet rejected");
            bool Invalid(int world,double latitude,double longitude)
            {
                saved.SurfacePins=new() {new SurfacePinRecord {World=world,Latitude=latitude,Longitude=longitude}};
                return !saved.Valid();
            }
            Require(Invalid(-1,0,0) && Invalid(OceanWorld.WorldCount,0,0) && Invalid(1,double.NaN,0) &&
                Invalid(1,0,double.PositiveInfinity) && Invalid(1,-1.6,0) && Invalid(1,0,3.15),
                "unknown world and malformed surface coordinates rejected");
        }

        static void Write(Expedition game)
        {
            Require(!Journey.Available && Journey.Summary=="","no previous journey on first boot");
            game.OpenTitle();
            game.NewJourney();
            Require(Journey.Available && Journey.Seed==Seed,"initial safe landing committed");
            var job=CourierManifest.Offer(0,1,FreightKind.Dispatch);
            job.Id="e54520cabfe546078e1aa18c6cd512be";
            job.Stage=FreightStage.Secured;
            job.Revision=2;
            job.LoadedOnce=true;
            job.Condition=.82f;
            job.PickupEast=LandingSite.Current.East+10;
            job.PickupNorth=LandingSite.Current.North-4;
            LandingSite site=default;
            for(int i=0;i<8192;i++)
            {
                var h=OceanWorld.SiteSeed(1,1,i);
                int x=((int)(h & 32767)-16384)*4, z=((int)(h>>16)-16384)*4;
                float y=OceanWorld.IntactHeight(1,x,z,0);
                if(y>=3 && LandingSite.Survey(1,x,z,y,out site,out _)) break;
            }
            Require(site.Normal.y>0,"destination has a dry surveyed landing");
            job.DropEast=site.East+24;
            job.DropNorth=site.North;
            Require(game.Manifest.Restore(new[] { job },755,1),"one active contract aboard");
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            game.Power.Tick(60,0,true,1,0);
            game.damage.Contact(LandingGear.Feet[0],Vector3.up,8,2);
            var strut=game.damage.SurveySites();
            Require(!game.damage.CanPatch && strut.Count==1 && strut[0].Label=="Strut lost" &&
                strut[0].Point==KestrelGear.Socket(0),"the missing strut marks its socket and requires depot service");
            game.damage.Touchdown(8,Vector3.up,false,false);
            Puncture(game.damage);
            float integrity=game.damage.Integrity;
            game.damage.Patch();
            Require(game.damage.CanSeal && !game.damage.GlassOpen && game.damage.LeakRate==0 &&
                game.damage.GlassCracked(HullDamage.Pane.Starboard) &&
                game.damage.Integrity==integrity && game.damage.LegsIntact==3,
                "emergency patch seals the puncture and preserves cracking, hull wear and strut loss");
            game.damage.Contact(new Vector3(2.749f,1.0215f,-3.183f),Vector3.left,17,0);
            Require(game.damage.LeakCount==1 && game.damage.StrongestLeak.Hatch,"new hatch fault after patch");
            var pack=new JourneyRecord();
            game.Pack.Capture(pack);
            (pack.Slots[1],pack.Slots[17])=(pack.Slots[17],pack.Slots[1]);
            pack.Reserve=84.5;
            game.Pack.Restore(pack);
            Require(game.FreightLanded,"manual landing registered");
            Require(game.Map.SetSurfacePin(0,.1,.2) && game.Map.SetSurfacePin(0,PinLatitude,PinLongitude) &&
                game.Map.SetSurfacePin(0,-.27,.93) && game.Map.SetSurfacePin(0,PinLatitude,PinLongitude) &&
                game.Map.SetSurfacePin(1,-.72,1.1) && game.Map.SetSurfacePin(2,0,0) && game.Map.ClearSurfacePin(2),
                "place, promote and clear personal pins on independent worlds");
            Journey.Save(game);
            game.Local.Lift();
            game.Local.ManualEntry(.031,.02,10000,Vector3.forward*300);
            game.Manifest.Focus.Condition=.55f;
            // After another warp the return leg points at the departed port.
            OceanWorld.World=3;
            Require(game.Route.Select(1),"arrival selected return to previous port");
            Journey.Tick(game,21);
            var latest=new JourneyStore(DirectoryPath).Latest;
            Require(latest.Port.World==1 && Math.Abs(latest.Port.East-site.East)<.01 &&
                latest.Cargo[0].Condition==.55f,"in-flight update retains last safe landing");
            CheckSavedPins(latest);
        }

        static void Read(Expedition game)
        {
            Require(!game.AtTitle && !Sounder.Active && string.IsNullOrEmpty(game.JourneyError),
                "continue switches preview vessel and enters Kestrel");
            Require(OceanWorld.World==1 && game.FreightLanded && !game.EngineOn,"dry restart on destination world");
            Require(game.Route.TargetWorld==3,"interrupted return leg preserves intended non-adjacent world");
            Require(game.Map.SurfacePinCount(0)==3 && game.Map.TrySurfacePin(0,0,out double lat,out double lon) &&
                Math.Abs(lat-.1)<1e-10 && Math.Abs(lon-.2)<1e-10 &&
                game.Map.TrySurfacePin(0,1,out lat,out lon) && Math.Abs(lat+.27)<1e-10 && Math.Abs(lon-.93)<1e-10 &&
                game.Map.TrySurfacePin(0,out lat,out lon) &&
                Math.Abs(lat-PinLatitude)<1e-10 && Math.Abs(lon-PinLongitude)<1e-10 &&
                game.Map.TrySurfacePin(1,out lat,out lon) && Math.Abs(lat+.72)<1e-10 && Math.Abs(lon-1.1)<1e-10 &&
                !game.Map.TrySurfacePin(2,out _,out _) && !game.Map.TrySurfacePin(3,out _,out _),
                "pin order and tracked landmarks survive restart independently of freight and the active destination");
            var job=game.Manifest.Focus;
            Require(job!=null && job.Condition==.55f && job.Stage==FreightStage.Secured &&
                Math.Abs(game.Latitude*OceanWorld.Radius-job.DropEast+24)<.01 &&
                Math.Abs(game.SurfaceAngle*OceanWorld.Radius-job.DropNorth)<.01,"cargo state and exact delivery site reconnected");
            Require(game.damage.LegsIntact==3 && !game.damage.LegIntact(0) && game.damage.Integrity is >77 and <79 &&
                game.Power.Percent<100,"physical strut loss, hull and battery restored");
            Require(game.Pack[17]==Inventory.Tool.Monocular && game.Pack.Reserve==84.5,"personal equipment restored");
            Require(!Journey.Resume(game) && game.damage.LegsIntact==3,"repeated continue cannot duplicate damage");
            var hull=game.damage;
            Require(!hull.GlassOpen && hull.GlassCracked(HullDamage.Pane.Starboard) &&
                hull.LeakCount==1 && hull.StrongestLeak.Hatch,"old patch and later leak remain independent");
            hull.Patch();
            Puncture(hull);
            hull.Corrode(100);
            var sites=hull.SurveySites();
            Require(hull.CanPatch && hull.FrameFailed && sites.Count>=3 &&
                sites[0].Label=="Frame eroded" && sites[1].Label==hull.StrongestLeak.Fault &&
                sites[2].Label=="Strut lost","erosion, breach and missing gear remain independently visible");
            hull.Patch();
            Require(hull.CanSeal && !hull.CanPatch && hull.Fault=="" && hull.Integrity==10 && hull.LegsIntact==3 &&
                hull.SurveySites()[0].Label=="Strut lost","field patch restores minimum drive integrity only");
            hull.Corrode(.1f);
            Require(hull.Integrity>9.8f && !hull.CanPatch,"excess erosion does not carry onto a new brace");
            hull.Service();
            hull.Contact(new Vector3(80,0,0),Vector3.left,80,0);
            Require(hull.Integrity==100 && !hull.CanPatch && hull.SurveySites().Count==0,
                "a sweep missing every physical part cannot cause a drive lock");
            hull.Touchdown(58,Vector3.up,false,false);
            var frame=hull.SurveySites()[0];
            Require(hull.CanSeal && hull.FrameFailed && hull.CanPatch && frame.Critical &&
                frame.Label=="Structural frame failed","a crushing keel strike has its own sealed failure marker");
            var failed=new JourneyRecord();
            hull.Capture(failed);
            hull.Service();
            hull.Restore(JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(failed)));
            Require(hull.CanPatch && hull.CanSeal && hull.SurveySites()[0].Point==frame.Point,
                "the failure location survives save and replay");
            Puncture(hull);
            sites=hull.SurveySites();
            Require(hull.FrameFailed && sites[0].Point==frame.Point &&
                sites[1].Label==hull.StrongestLeak.Fault,"a second impact can breach a disabled hull without moving its failed frame");
            CheckSurveyMaterial(game,frame.Point,hull.StrongestLeak.Point);
            hull.Patch();
            Require(hull.CanSeal && !hull.CanPatch && hull.PatchAction=="" && hull.Integrity==10,
                "frame brace restores the drive without an outstanding leak prompt");
            hull.Service();
            var state=new JourneyRecord();
            hull.Capture(state);
            Require(state.Strikes.Length==0 && state.LostGear==0 && state.Integrity==100,
                "full service clears all wear and patch records");
            CheckImpactBearing(game);
            var older=new JourneyStore(DirectoryPath).Latest;
            Require(older.Plotted && older.Target==3,"the save says that the pilot chose the course");
            foreach(bool chosen in new[]{false,true})
            {
                older.Plotted=chosen;
                game.Route.ClearDestination();
                game.RestoreJourney(older);
                Require(game.Route.DestinationSet==chosen,chosen?"a chosen course survives continue":
                    "a save from before that mark opens without a destination");
            }
        }
    }
}
#endif
