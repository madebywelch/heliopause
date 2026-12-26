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
                    Require(Journey.Available && Journey.Seed==Seed && !Journey.SavedSounder &&
                        Journey.Credits==755,"new process found the correct airframe and wallet");
                    Require(Sounder.Active,"different airframe active before continue");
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

        static void Puncture(HullDamage damage)
        {
            Require(damage.ProjectPane(new Vector3(4.3f,1.2f,6.3f),Vector3.left,out var point),
                "test strike reaches real starboard glass");
            damage.Contact(point,Vector3.left,14,0);
            Require(damage.GlassOpen && !damage.CanSeal,"direct puncture vents cabin");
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
        }

        static void Read(Expedition game)
        {
            Require(!game.AtTitle && !Sounder.Active && string.IsNullOrEmpty(game.JourneyError),
                "continue switches preview vessel and enters Kestrel");
            Require(OceanWorld.World==1 && game.FreightLanded && !game.EngineOn,"dry restart on destination world");
            Require(game.Route.TargetWorld==3,"interrupted return leg preserves intended non-adjacent world");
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
            hull.Patch();
            Require(hull.CanSeal && hull.Integrity==10 && hull.LegsIntact==3,"field patch restores minimum drive integrity only");
            hull.Service();
            var state=new JourneyRecord();
            hull.Capture(state);
            Require(state.Strikes.Length==0 && state.LostGear==0 && state.Integrity==100,
                "full service clears all wear and patch records");
        }
    }
}
#endif
