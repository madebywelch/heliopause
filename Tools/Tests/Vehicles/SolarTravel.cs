#if UNITY_EDITOR
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class VehicleChecks
    {
        // HELIOPAUSE_SOLAR=1 HELIOPAUSE_FREIGHT_TEST=vehicles bash Tools/Tests/Freight/freight-tests.sh
        static IEnumerator SolarTravel()
        {
            var cargo=game.Cargo;
            var crane=(DrayCrane)cargo.Crane;
            var ramp=game.CargoRamp;
            void Drive(Vector3 push,int frames)
            {
                for(int i=0;i<frames;i++)
                {
                    Physics.SyncTransforms();
                    crane.Push=push;
                    cargo.Tick(game,1f/60);
                }
            }
            string Where() => $"hook {crane.Hook:F3} foot {crane.Case().position:F3} rest {cargo.Rest.position:F3} fits {cargo.Rests}";
            void Take()
            {
                var eye=cargo.Solar.Foot+cargo.Solar.Pose.rotation*ShipCargo.ArrayLift.Ring;
                for(int i=0;i<120 && crane.Hook.y>eye.y+.075f;i++) Drive(Vector3.down,1);
                Require(cargo.Hoist(ShipCargo.ArraySerial,true),$"hook takes eye {eye:F3} at "+Where());
                Drive(Vector3.up,160);
                Require(crane.Case().position.y>=.06f && crane.Load==900,"raised with deck clearance "+Where());
            }
            Require(!cargo.TryPutSolar() && !cargo.TryTakeSolar(),"closed ramp rejects transfer");
            Require(game.ToggleCargoRamp(true),"ramp requested");
            for(int i=0;i<460;i++) ramp.Tick(game,1f/60,true);
            Drive(default,1);
            Require(ramp.Open && crane.Out,$"ramp open at {ramp.SlopeDegrees} degrees, stroke {ramp.Progress}");
            var obstruction=new GameObject("Occupied transfer").AddComponent<BoxCollider>();
            obstruction.transform.position=new Vector3(0,.3f,-11);
            Require(!cargo.TryPutSolar(),"occupied transfer refused");
            obstruction.enabled=false;
            Object.Destroy(obstruction.gameObject);
            float kg=game.Mass.CargoKg;
            Require(cargo.TryPutSolar() && !cargo.TryPutSolar() && game.Mass.CargoKg==kg+900,"one 900 kg load on the ramp");
            Require(!game.ToggleCargoRamp(true) && cargo.Solar.Valid,"ramp holds under the pallet");
            Drive(new Vector3(-1,0,-1),76);
            Drive(Vector3.back,850);
            Drive(default,130);
            Take();
            Require(!cargo.TryTakeSolar(),"yard cannot take a hanging load");
            Drive(Vector3.forward,620);
            Require(crane.Hook.z< -5 && !cargo.Hoist(ShipCargo.ArraySerial,false),"occupied deck stops the pallet "+Where());
            Require(Outside(game,game.Drover),"Drover clears the deck");
            Drive(Vector3.forward,280);
            Drive(default,210);
            Drive(Vector3.down,60);
            Require(cargo.Hoist(ShipCargo.ArraySerial,false) && cargo.Solar.Where==SolarPallet.Place.Deck,"secured in hold "+Where());
            Drive(Vector3.up,45);
            Require(game.ToggleCargoRamp(true),"ramp clears the secured load");
            for(int i=0;i<460;i++) ramp.Tick(game,1f/60,false);
            Require(ramp.Safe && game.Mass.CargoKg==kg+900,"closed for departure");
            var foot=cargo.Solar.Foot;
            Call(game,"Lift",true,false);
            Require(game.Hovering && !cargo.TryTakeSolar(),"departure with the pallet secured");
            game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Local.Position.y+2,Vector3.down);
            for(int i=0;i<12;i++) yield return null;
            Require(cargo.Solar.Foot==foot && game.Mass.CargoKg==kg+900,"load stays on deck in flight");
            var saved=JsonUtility.ToJson(VesselRecord.Capture(game));
            cargo.Solar=default;
            Drive(default,1);
            JsonUtility.FromJson<VesselRecord>(saved).Restore(game);
            Drive(default,1);
            Require(cargo.Solar.Where==SolarPallet.Place.Deck && game.Mass.CargoKg==kg+900,"one secured load after save and return");
            Moor();
            for(int i=0;i<150;i++) yield return null;
            Require(game.ToggleCargoRamp(true),"reopen for delivery");
            for(int i=0;i<460;i++) ramp.Tick(game,1f/60,true);
            Drive(default,1);
            Take();
            Drive(Vector3.back,900);
            Drive(default,210);
            Drive(Vector3.down,180);
            Require(cargo.Hoist(ShipCargo.ArraySerial,false),"released on the ramp "+Where());
            Require(cargo.TryTakeSolar() && !cargo.TryTakeSolar() && game.Mass.CargoKg==kg,"yard collects exactly once");
        }
    }
}
#endif
