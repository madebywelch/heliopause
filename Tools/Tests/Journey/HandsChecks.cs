#if UNITY_EDITOR
// Save and Continue with the cable in the hand, in the ship, a tool, nothing, in the
// cabin and at the helm. Last with the cable beside a Swift that lies on her side.
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public static partial class JourneyPlayChecks
    {
        static readonly string[] Holds={"cable in hand","cable plugged","tool","empty hands","in the cabin","at the helm","cable beside a toppled ship"};
        const int Toppled=6;
        static int hold, last, settled;
        static float holdSince;
        static bool posed;
        static Vector3 stood;
        static int amiss;

        // Every case is told before the run fails.
        static void Tell(bool ok,string what)
        {
            if(!ok) amiss++;
            Debug.Log((ok?"PASS ":"AMISS ")+what);
        }
        static PilotRecord held;
        static Quaternion heldPose;

        public static void Hands() => Hold(7);
        // Alone, because it has to begin on foot and the case before it ends at the helm.
        public static void ToppledHands() => Hold(8);

        static void Hold(int step)
        {
            SessionState.SetInt(Key,step);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            Ready();
            EditorApplication.EnterPlaymode();
        }

        static void BeginHands(Expedition game,bool toppled)
        {
            Require(game.Hull==ShipType.Swift,"start in the Swift");
            game.OpenTitle();
            game.BeginSession();
            Journey.Start(game,Seed,true);
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            game.Home.Ledger.Provision(game.FreightPeer,HomeLedger.Issued);
            var refusal=HomeRefusal.Steep;
            HomeSite site=null;
            for(double level=5.2;level<7 && refusal!=HomeRefusal.None;level+=.2)
                refusal=game.Home.Ledger.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor,
                    Anchor=new HomeAnchor { World=OceanWorld.World, East=east, North=north+25, Level=(float)level } },new JourneyChecks.Flat(),out site);
            Require(refusal==HomeRefusal.None,$"a home beside the Swift: {refusal}");
            double x=east+(game.Rotation*(Vector3.right*game.Hull.Side.Out.x*9)).x, z=north+6;
            var spot=site.Local(x,z);
            var post=new HomeFitting { Id=1, Kind=HomeKind.PowerPost, Mount=HomeMount.Ground };
            post.Set(new Vector3(spot.x,OceanWorld.Height(x,z)-(float)site.Anchor.Level,spot.y),0);
            site.Fittings[1]=post;
            HomeLedger.Settle(site);
            (hold,last)=toppled?(Toppled,Toppled+1):(0,Toppled);
            posed=false;
            amiss=0;
            Leave(game,Hold);
        }

        static void Leave(Expedition game,EditorApplication.CallbackFunction next)
        {
            holdSince=Time.realtimeSinceStartup;
            settled=0;
            EditorApplication.update-=next;
            EditorApplication.update+=next;
        }

        static void Hold()
        {
            try
            {
                if(Time.realtimeSinceStartup-holdSince>SwapPatience) throw new TimeoutException(Holds[Math.Min(hold,Holds.Length-1)]+" did not arrive");
                var game=Object.FindAnyObjectByType<Expedition>();
                if(!game || game.Crew==null || game.AtTitle || game.Boarding) return;
                // The boots and the ship come to rest before anything is compared or written down.
                if((game.transform.position-stood).sqrMagnitude>1e-6f) settled=0;
                stood=game.transform.position;
                if(++settled<90) return;
                var site=game.Home.Ledger.Sites[0];
                if(hold>(last>Toppled?Toppled:0) && !posed)
                {
                    string name=Holds[hold-1];
                    var now=game.CapturePilot();
                    Tell(now.Seat==held.Seat && now.Hand==held.Hand && now.Cable==held.Cable && (now.Feet-held.Feet).magnitude<.3f,
                        $"{name}: seat {now.Seat} of {held.Seat}, hand {now.Hand} of {held.Hand}, cable {now.Cable} of {held.Cable}, feet {now.Feet:F2} of {held.Feet:F2}");
                    Tell(game.Home.Ledger.Sites.Count==1 && !site.Cable.Lies && site.Cable.Plugged==(hold==2),name+": one cable, not on the ground");
                    Tell(Quaternion.Angle(game.Rotation,heldPose)<2,$"{name}: the ship lies as she lay, {Quaternion.Angle(game.Rotation,heldPose):F1} degrees off");
                }
                if(hold==last)
                {
                    EditorApplication.update-=Hold;
                    if(amiss>0) throw new InvalidOperationException($"{amiss} things differ after Continue, see AMISS above");
                    Debug.Log("PASS hands and place kept");
                    EditorApplication.Exit(0);
                    return;
                }
                if(!posed)
                {
                    Pose(game,site);
                    posed=true;
                    Leave(game,Hold);
                    return;
                }
                posed=false;
                hold++;
                Journey.Save(game);
                Require(Journey.SaveError==null && !game.Message.Contains("not saved"),Holds[hold-1]+": the save is accepted");
                held=new JourneyStore(DirectoryPath).Latest.Now.Pilot;
                heldPose=game.Rotation;
                bool cable=hold is 1 or Toppled+1;
                Require(held.Cable==(cable?site.Id:0) && held.Hand==(hold==3?(int)Inventory.Tool.Grip:0),$"{Holds[hold-1]}: on the disk, cable {held.Cable}, hand {held.Hand}");
                game.OpenTitle();
                Leave(game,Hold);
                game.ContinueJourney();
            }
            catch(Exception error)
            {
                EditorApplication.update-=Hold;
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        static void Pose(Expedition game,HomeSite site)
        {
            bool cable=hold is 0 or Toppled;
            site.Cable=HomeCable.Reeled;
            if(hold==1) site.Cable=new HomeCable { Carrier=-1, Ship=game.FreightPeer, Lever=HomeLever.FromShip, Count=1 };
            if(hold==Toppled)
            {
                game.StopTurn(Quaternion.Euler(0,0,-91));
                game.Local.Lie(true,false);
                Require(game.FreightLanded && game.OnHerSide && !game.Local.Embedded,"Swift lies on her side and counts as landed");
            }
            var side=game.Hull.Side;
            var feet=hold==4 ? game.Hull.Deck.Spawn : side.Landing+side.Out*2;
            if(hold==Toppled) feet=Quaternion.Inverse(game.Rotation)*new Vector3(0,side.Landing.y,-9);
            game.Wake(new PilotRecord { Present=true, Seat=(int)(hold==5?Expedition.Station.Helm:Expedition.Station.Walking), Feet=feet,
                Hand=hold==2?(int)Inventory.Tool.Grip:0, Cable=cable?site.Id:0 });
            Physics.SyncTransforms();
        }
    }
}
#endif
