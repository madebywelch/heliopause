using System;
using UnityEngine;

namespace Heliopause
{
    public static class ShipMassChecks
    {
        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException("Ship mass: "+message);
        }

        public static void Run(Expedition game)
        {
            if(game.Hull!=ShipType.Swift) Dynamics();
            Climb(game);
            var start=game.Mass;
            var manifest=game.Freight;
            Check(manifest.Count==0 && !game.Outside && start.CargoKg==0,"empty ledger at spawn");
            Check(start.CellKg==(game.Hull==ShipType.Dray?2*FuelCell.Kilograms:0),"two spare cells aboard a new freighter");
            float socketKg=game.Foam?.Filler.HasGun==true ? Items.Of(Inventory.Tool.Foam).Kg : 0;
            float provisions=HomeLedger.Issued+game.Pack.Store.Kg+game.Stores.Kg+socketKg;
            Check(Mathf.Abs(start.StoreKg-provisions)<.1f,
                $"stock, pack, stores and any mounted foam gun weigh {provisions} kg, got {start.StoreKg} kg");
            Check(game.Hull==ShipType.Dray ? start.TrikeKg==game.Trike.Kilograms+game.Drover.Kilograms && start.AccelerationScale<1 :
                start.TrikeKg==0 && Mathf.Abs(start.AccelerationScale-ShipType.Kestrel.ParkedKg*game.Hull.Drive/(start.DryKg+start.WaterKg+start.StoreKg))<.00001f,
                "correct hull and vehicle at spawn");

            var shipment=Shipment.EmptyBox();
            shipment.Id="d89cc37f7bbb465a8383c48df93b1d83";
            int credits=manifest.Credits;
            try
            {
                Check(manifest.Restore(new[]{shipment},credits),"restore a printed box");
                var job=manifest[0];
                job.Stage=FreightStage.Carried;
                job.Carrier=game.FreightPeer;
                Check(game.Mass.CargoKg==shipment.Kilograms,"case carried onto deck");
                job.Carrier=99;
                Check(game.Mass.CargoKg==0,"missing carrier contributes no load");
                job.Stage=FreightStage.Secured;
                job.Carrier=-1;
                var loaded=game.Mass;
                Check(loaded.Kilograms==start.Kilograms+shipment.Kilograms &&
                    loaded.AccelerationScale<start.AccelerationScale &&
                    loaded.AccelerationScale>start.AccelerationScale*.995f,"an ore box affects acceleration");
                Debug.Log($"PASS {game.Model.name} {start.Kilograms:F1} kg empty, {loaded.Kilograms:F1} kg loaded, " +
                    $"thrust scale {start.AccelerationScale:F4} to {loaded.AccelerationScale:F4}");
            }
            finally
            {
                Check(manifest.Restore(Array.Empty<Shipment>(),credits),"clear test shipment");
            }
        }

        // The heaviest hold must still leave the world, with the limit untouched.
        static void Climb(Expedition game)
        {
            var mass=new ShipMass(game.Hull,WaterState.Full,game.Mass.TrikeKg,
                3*(5+Shipment.Most*Stuff.LumpKg),game.Mass.CellKg);
            foreach(var (name,input,nose) in new[]{("Space",Vector3.up,0f),("W with the nose 35 degrees up",Vector3.forward,35f)})
            {
                var local=new ProximityFlight();
                local.ManualEntry(0,0,400,Vector3.zero);
                var path=local.Exit();
                float seconds=0;
                for(;seconds<200 && path.Altitude<Squall.AtmosphereTop;seconds+=1f/60)
                    ProximityFlight.Fly(path,Quaternion.Euler(-nose,0,0),input,Expedition.LimitAt(game.Limiter),false,1f/60,
                        accelerationScale:mass.AccelerationScale,dragScale:mass.DragScale,lift:mass.Lift);
                Check(seconds<100,$"{name} took {seconds:F0} s to reach space with a full hold");
                Debug.Log($"PASS {name} takes a full {game.Model.name} of {mass.Kilograms:F0} kg to space in {seconds:F0} s");
            }
        }

        public static void Trike(Expedition game,Shipment job,bool aboard)
        {
            var mass=game.Mass;
            Check((mass.TrikeKg>0)==aboard && mass.CargoKg==(aboard?job.Kilograms:0),
                $"trike and case count only on deck, aboard={aboard}, vehicle={mass.TrikeKg}, cargo={mass.CargoKg}");
        }

        internal static void Dynamics()
        {
            var tanks=WaterState.Full;
            var stock=new ShipMass(ShipType.Kestrel,tanks,0,0);
            tanks.Draw(60,true,true,true);
            Check(tanks.TryFlush() && new ShipMass(ShipType.Kestrel,tanks,0,0).Kilograms==stock.Kilograms,
                "fresh, grey and black tanks conserve mass");
            var bike=ShipMass.VehicleKg(TrikeTether.Capacity,2);
            Check(ShipMass.VehicleKg(0,2)<bike,"breathing air adds mass");
            Check(bike==287 && bike-ShipMass.VehicleKg(TrikeTether.Capacity,0)==2*FuelCell.Kilograms,"each fitted cell adds 24 kg");
            Check(new ShipMass(ShipType.Dray,tanks,bike,0,2*FuelCell.Kilograms).Kilograms==new ShipMass(ShipType.Dray,tanks,bike,0).Kilograms+48,
                "spares in the dock add to the ship");
            var heavy=new ShipMass(ShipType.Kestrel,tanks,0,stock.Kilograms);
            // Building stock lies amidships, so only the rest of her resists a turn.
            var turned=new ShipMass(ShipType.Kestrel,tanks,0,stock.Kilograms-stock.StoreKg);
            Check(heavy.AccelerationScale==.5f && heavy.DragScale==.5f && turned.TurnScale==.5f,
                "doubling mass halves force response");
            Check(stock.StoreKg==HomeLedger.Issued && stock.StrutLoad==1,"a ship as delivered carries her building stock and sits as before");
            var emptied=new ShipMass(ShipType.Kestrel,tanks,0,0,0,0);
            Check(emptied.AccelerationScale>stock.AccelerationScale && emptied.StrutLoad<1 && emptied.TurnScale==stock.TurnScale && emptied.Trim==stock.Trim,
                "she flies lighter once it is built with, and turns the same");
            var g=Vector3.down*9.8f;
            Vector3 Net(ShipMass mass,Vector3 stick,float limit=ProximityFlight.Unlimited,bool hold=false) =>
                g+ProximityFlight.Thrust(Quaternion.identity,stick,limit,hold,Vector3.zero,g,100,1,.016f,
                    Vector3.zero,accelerationScale:mass.AccelerationScale,dragScale:mass.DragScale);
            foreach(var input in new[]{Vector3.forward,Vector3.right,Vector3.up})
            {
                var light=Net(stock,input);
                Check(Vector3.Dot(light,input)>0 && (Net(heavy,input)*2-light).magnitude<.001f,
                    "forward, lateral and lift authority scale with mass");
            }
            Check(Net(heavy,Vector3.zero,0)==g && Net(heavy,Vector3.zero,hold:true).magnitude<.001f,
                "gravity remains unchanged, hover trim holds");
            Vector3 OrbitDrive(ShipMass mass,float limit) =>
                ProximityFlight.Thrust(Quaternion.identity,Vector3.forward,limit,false,
                    Vector3.forward*4000,g,ProximityFlight.OrbitHeight,0,.016f,Vector3.zero,
                    accelerationScale:mass.AccelerationScale,dragScale:mass.DragScale);
            float orbital=OrbitDrive(stock,ProximityFlight.Unlimited).z;
            Check(orbital>0 && Math.Abs(2*OrbitDrive(heavy,ProximityFlight.Unlimited).z-orbital)<.1f &&
                OrbitDrive(heavy,0)==Vector3.zero,"orbital thrust scales and engine cutoff adds no force");
            var wind=Vector3.right*15;
            Vector3 Drift(ShipMass mass) => ProximityFlight.Drag(wind,1,Quaternion.identity,mass.DragScale);
            Check(Drift(stock).x>0 && (Drift(heavy)*2-Drift(stock)).magnitude<.001f,
                "wind acceleration reflects inertia");
            var chosen=Fleet.Chosen;
            try
            {
                Fleet.Select(ShipType.Swift);
                SwiftDescent(wind);
            }
            finally { Fleet.Select(chosen); }
            // Integrate the actual H controller with no wind or drag. The
            // cockpit estimate should remain conservative at low frame rates.
            float freight=3*(5+Shipment.Most*Stuff.LumpKg);
            foreach(var mass in new[]{stock,new ShipMass(ShipType.Dray,tanks,bike,freight),heavy})
            {
                const float dt=1f/30;
                float speed=800,distance=0;
                for(int tick=0;tick<1200 && speed>.02f;tick++)
                {
                    var brake=ProximityFlight.Thrust(Quaternion.identity,Vector3.zero,ProximityFlight.Unlimited,true,Vector3.forward*speed,
                        g,100,0,dt,Vector3.zero,accelerationScale:mass.AccelerationScale,dragScale:mass.DragScale);
                    distance+=(speed+.5f*brake.z*dt)*dt;
                    speed+=brake.z*dt;
                }
                float expected=ProximityFlight.BrakeDistance(800,mass.AccelerationScale);
                Check(Math.Abs(speed)<.02f && distance<=expected && distance>.99f*expected,
                    $"braking at {mass.Kilograms} kg took {distance} m, forecast {expected} m");
            }
        }

        static void SwiftDescent(Vector3 wind)
        {
            // C held in a side wind, with and without a ton aboard. The tallest tree is
            // under 40 m, so its top, a rock and the ground all meet her at landing speed.
            foreach(float ton in new[]{0f,1000f})
            {
                const float dt=1f/90;
                var mass=new ShipMass(ShipType.Swift,WaterState.Full,0,ton);
                float Sink(float height,float contact,bool waits)
                {
                    var v=Vector3.zero;
                    for(int i=0;i<90*90 && height>contact;i++)
                    {
                        var pull=Vector3.down*Orbit.GravityAt(height);
                        v+=(pull+ProximityFlight.Thrust(Quaternion.identity,Vector3.down,ProximityFlight.Unlimited,true,v,pull,height,1,dt,
                            -ProximityFlight.Drag(wind,1,Quaternion.identity,mass.DragScale,wind),accelerationScale:mass.AccelerationScale,
                            dragScale:mass.DragScale,lift:mass.Lift,softSink:true,gearStowed:waits)+
                            ProximityFlight.Drag(wind-v,1,Quaternion.identity,mass.DragScale,wind))*dt;
                        height+=v.y*dt;
                    }
                    return height>contact ? 0 : -v.y;
                }
                foreach(float contact in new[]{0f,15f,40f})
                {
                    float speed=Sink(280,contact,false);
                    Check(speed>1 && speed<2.5f,$"{ton} kg aboard, C held from 280 m touches {contact} m at {speed:F2} m/s");
                }
                Check(Sink(280,40,true)==0,"with the legs up she waits above 40 m");
            }
        }
    }
}
