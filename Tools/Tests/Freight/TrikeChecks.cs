using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        // With the Drover out there is room to drive about the hold. Afterwards
        // both are back in their berths.
        static IEnumerator MakeWay(bool open)
        {
            var drover=game.Drover;
            if(open)
            {
                bool out_=false;
                for(int i=0;i<40 && !out_;i++)
                {
                    float side=i%2==0?-1:1;
                    out_=drover.Park(new Vector3(side*(9+2.5f*(i/10)),0,-1+(i/2%5-2)*3),side>0?0:180);
                }
                Require(out_ && !drover.Docked,"the Drover waits outside");
                Require(game.Trike.RestorePark(new(TrikeModel.ParkX,TrikeModel.Deck,-13.05f),Quaternion.Euler(0,180,0)),"the trike stands amidships");
            }
            else
            {
                // Whoever stepped off to port would be shut in behind them.
                var walker=game.GetComponent<CharacterController>();
                walker.enabled=false;
                game.transform.position=new(Lane,.09f,TrikeModel.Berth);
                walker.enabled=true;
                game.Trike.Return();
                drover.Return();
                yield return null;
                Require(drover.Docked && game.Trike.Docked && !drover.Crowded && !game.Trike.Crowded,"both vehicles stand in their berths");
            }
            yield return null;
        }

        static IEnumerator SealedDrive()
        {
            var trike=game.Trike;
            yield return Walk(.45f,trike.Root.position.z);
            yield return Aim(trike.Root.position+Vector3.up*.67f);
            yield return Tap(Key.E);
            Require(!trike.Riding && game.Prompt.Contains("F   Ride"),"ordinary use leaves parked trike alone");
            yield return Tap(Key.F);
            Require(game.CargoRamp.Safe && trike.Riding && !trike.Powered,"F mounts with the stern sealed");
            yield return Tap(Key.I);
            Require(trike.Powered && !game.EngineOn,"I starts only the trike");
            yield return TrikeControls();
            Input(default,Key.A);
            yield return new WaitForSeconds(.28f);
            Require(Quaternion.Angle(trike.Model.Fork.localRotation,Quaternion.identity)>20,
                "steering stays live inside the hold");
            Input();
            yield return new WaitForSeconds(.4f);
            var start=trike.Root.position;
            Input(default,Key.W);
            for(int i=0;i<6;i++) yield return null;
            var before=trike.Root.position;
            float speed=trike.Speed;
            // Each Tap consumes two 50 ms frames. Sample free rolling for
            // 0.30 s, then powered braking for 0.25 s before the bike stops.
            yield return Tap(Key.I);
            for(int i=0;i<4;i++) yield return null;
            float coast=trike.Speed;
            var free=trike.Root.position;
            Require(!trike.Powered && speed>.8f && trike.Throttle==0 && coast>=.7f*speed &&
                free.z<before.z-.22f,$"ignition off lets the wheels coast from {speed:F2} to {coast:F2} m/s");
            yield return Tap(Key.I);
            for(int i=0;i<3;i++) yield return null;
            Require(trike.Powered && trike.Throttle==0 && trike.Speed>.05f && trike.Speed<.6f*coast &&
                free.z-trike.Root.position.z>.08f && free.z-trike.Root.position.z<before.z-free.z,
                $"powered motor brakes progressively from {coast:F2} to {trike.Speed:F2} m/s");
            Input(default,Key.Space);
            yield return new WaitForSeconds(.45f);
            var stop=trike.Root.position;
            yield return new WaitForSeconds(.25f);
            Require(trike.Braking && Mathf.Abs(trike.Speed)<.01f && trike.Root.position==stop,
                "brake to rest and hold the stop");
            yield return Tap(Key.F);
            Require(stop.z<start.z-.12f && trike.Root.position==stop && trike.Docked &&
                game.CargoRamp.Safe && !trike.Powered,"free roll and park inside the sealed hold");
        }

        static IEnumerator TrikeControls()
        {
            var trike=game.Trike;
            var beam=trike.Model.Fork.Find("Driving beam").GetComponent<Light>();
            bool gear=game.GearDown;
            yield return Tap(Key.L);
            Require(trike.Headlamp && beam.enabled && gear==game.GearDown,"L switches the fork light independently of ship gear");
            yield return Tap(Key.Tab);
            Require(trike.Scope.Active && !game.Paused && !game.Pack.Open,"Tab displays LIFE without opening the pack");
            Capture("trike-life");
            yield return Tap(Key.Tab);
            Require(!trike.Scope.Active && trike.FreightSelected,"Tab restores NAV with the pickup selected");
            yield return Tap(Key.N);
            Require(!trike.FreightSelected,"N guides the rider home");
            yield return Tap(Key.N);
            Require(trike.FreightSelected,"N restores the tracked freight route");
            game.Map.SetSurfacePin(OceanWorld.World,game.Latitude+80/OceanWorld.Radius,game.SurfaceAngle);
            yield return new WaitForSeconds(.2f);
            Require(trike.FreightSelected,"following a place leaves the freight route on the dash");
            yield return Tap(Key.N);
            Require(trike.PlaceSelected && !trike.FreightSelected,"N reaches the followed place");
            yield return Tap(Key.N);
            Require(!trike.PlaceSelected && !trike.FreightSelected,"then the ramp");
            yield return Tap(Key.N);
            Require(trike.FreightSelected,"and freight again");
            game.Map.ClearSurfacePins();
            yield return new WaitForSeconds(.2f);

            // Drive the actual virtual pointer over the lamp pad. Speed gain is
            // nonlinear, so approach in small relative steps under the threshold,
            // for a time and not for a number of frames, which a fast machine runs through.
            var lens=trike.Model.Fork.Find("Trike instruments");
            Input(default,Key.LeftAlt);
            yield return null;
            Require(game.pointer.Free,"Option releases the instrument cursor");
            var view=game.eyes.transform.localRotation;
            Vector2 Lamp()=>game.eyes.WorldToScreenPoint(lens.TransformPoint(0,-.038f,0));
            for(int i=0;i<900 && Vector2.Distance(game.pointer.Cursor,Lamp())>.5f;i++)
            {
                var delta=Vector2.ClampMagnitude(Lamp()-game.pointer.Cursor,85*Time.unscaledDeltaTime);
                Input(delta*game.Settings.look,Key.LeftAlt);
                yield return null;
            }
            Require(Vector2.Distance(game.pointer.Cursor,Lamp())<1 &&
                Quaternion.Angle(view,game.eyes.transform.localRotation)<1,"mouse reaches the lamp without turning the rider");
            yield return Click(Lamp());
            Input();
            yield return null;
            Require(!game.pointer.Free && !trike.Headlamp && !beam.enabled,"click the physical lamp switch and release Option");
        }

        static IEnumerator ServiceTrike()
        {
            var trike=game.Trike;
            var tank=trike.Tether;
            var coupling=trike.Model.Body.Find("Trike inlet/Service plug");
            // Give the sealed hold a partially spent vehicle. At normal driving
            // consumption both would be full again within one frame.
            trike.RestoreCharge(CargoTrike.BatteryKWh-.12f);
            tank.Restore(TrikeTether.Capacity-20);
            yield return Aim(trike.Root.position+trike.Root.up*.62f);
            float charge=trike.ChargeKWh, air=tank.Seconds;
            Require(game.Prompt.Contains("R   Connect") && air==TrikeTether.Capacity-20 && !trike.Servicing &&
                coupling && !coupling.gameObject.activeInHierarchy,
                "parking alone cannot refill vehicle tanks");
            yield return Tap(Key.R);
            Require(trike.Servicing && coupling.gameObject.activeInHierarchy &&
                trike.ChargeKWh>charge && trike.ChargeKWh<CargoTrike.BatteryKWh &&
                tank.Seconds>air && tank.Seconds<TrikeTether.Capacity,"R connects a metered air and power supply");
            Capture("trike-servicing");
            float pressure=game.Atmosphere.Pressure(ShipAir.Room.Cargo), power=game.Power.Percent;
            trike.TickService(.1f);
            Require(game.Power.Percent<power && game.Atmosphere.Pressure(ShipAir.Room.Cargo)<pressure,
                "service draws ship power and air from the pressurized hold");
            yield return Tap(Key.F);
            Require(!trike.Riding && trike.Servicing,"disconnect the hose before mounting");
            yield return Tap(Key.R);
            charge=trike.ChargeKWh;
            air=tank.Seconds;
            yield return new WaitForSeconds(.25f);
            Require(!trike.Servicing && !coupling.gameObject.activeInHierarchy &&
                trike.ChargeKWh==charge && tank.Seconds==air,"R disconnects both lines immediately");
            yield return Tap(Key.R);
            for(int i=0;i<80 && (trike.ChargeKWh<CargoTrike.BatteryKWh || tank.Seconds<TrikeTether.Capacity);i++)
                yield return null;
            Require(trike.Servicing && trike.ChargeKWh==CargoTrike.BatteryKWh && tank.Seconds==TrikeTether.Capacity,
                "service resumes and stops at both tank limits");
            yield return Tap(Key.R);
            Require(!trike.Servicing,"disconnect the full trike before departure");
        }

        static IEnumerator TrikeRun()
        {
            // Take a real pickup off the ship and back through the same
            // route. The freight checks subsequently load and deliver it.
            var trike=game.Trike;
            var shipment=game.Freight.CarriedBy(game.FreightPeer);
            Require(trike is { Docked:true, Riding:false, Loaded:false } && shipment!=null,
                "trike parked beside cargo aisle and case in hand");
            yield return Walk(.45f,trike.Root.position.z);
            yield return Aim(trike.Root.position+Vector3.up*.67f);
            Require(game.Prompt.Contains("Strap case"),"aim at the trike with cargo in hand");
            ShipMassChecks.Trike(game,shipment,true);
            Capture("trike-parked");
            var parked=trike.Root.position;
            yield return Tap(Key.F);
            Input(default,Key.W);
            yield return new WaitForSeconds(.3f);
            Require(game.Seat==Expedition.Station.Riding && trike.Loaded && !game.Tools.Carrying &&
                !trike.Powered && trike.Root.position==parked,"no auto launch or power when mounting");
            ShipMassChecks.Trike(game,shipment,true);
            yield return Tap(Key.I);
            Require(trike.Powered && trike.Riding,"start trike without dismounting");
            var voices=trike.Root.GetComponentsInChildren<AudioSource>();
            AudioSource Voice(string name,bool audible=true)
            {
                var clip=Resources.Load<AudioClip>("Flight/"+name);
                return clip?System.Array.Find(voices,v=>v.clip==clip && (!audible || v.volume>0)):null;
            }
            // Axle gain follows wheel speed and throttle, and can fall to zero at rest.
            var motor=Voice("TrikeLoad",false);
            Require(Voice("TrikeStart") && motor && motor.loop,"trike starter and axle loop are separate voices");
            float idle=motor.pitch;
            Require(CaseAt(trike.Model.CargoMount.position,.02f),
                "manifest case seated on the trike receiver");
            var fork=trike.Model.Fork;
            var glove=trike.Model.Body.Find("Trike rider/Right grip");
            Require(glove && glove.gameObject.activeInHierarchy &&
                Vector3.Distance(fork.InverseTransformPoint(glove.position),new(.312f,.79f,-.231f))<.004f,
                "rider holds the handlebar");

            var obstacle=new GameObject("Trike obstruction test");
            try
            {
                obstacle.transform.position=new(parked.x,.67f,-15.7f);
                obstacle.AddComponent<BoxCollider>().size=new(1.6f,1,.05f);
                Input(default,Key.W);
                yield return new WaitForSeconds(1.25f);
                Require(trike.Root.position.z>-14.61f && trike.Root.position.z<parked.z-.18f &&
                    Mathf.Abs(trike.Root.position.x-parked.x)<.02f,"brake against solid obstacle without centering");
            }
            finally { Object.DestroyImmediate(obstacle); }

            Input(default,Key.W);
            for(int i=0;i<100 && trike.Root.position.z>-20;i++) yield return null;
            Require(game.Outside && trike.Riding && game.RampBlocked && !game.ToggleCargoRamp() &&
                Mathf.Abs(parked.x)>.6f && Mathf.Abs(trike.Root.position.x-parked.x)<.15f,
                "loaded trike retains its off-centre line and blocks ramp retraction");
            Require(motor.pitch>idle && Voice("TrikeLoad"),"motor speeds up and carries load under throttle");
            float descending=trike.Speed;
            yield return Tap(Key.F);
            Require(trike.Riding && trike.Powered && trike.Speed>0 && trike.Speed<descending,
                "releasing W slows the loaded trike downhill while F cannot eject a moving rider");
            float suit=game.SuitSeconds;
            float bottle=trike.Tether.Seconds;
            Input(default,Key.W);
            for(int i=0;i<120 && trike.Root.position.z>game.CargoRamp.Tip.z-1.45f;i++) yield return null;
            Input(default,Key.Space);
            yield return new WaitForSeconds(.6f);
            Require(trike.Root.position.z<game.CargoRamp.Tip.z-1.35f && game.SuitSeconds==suit &&
                trike.Tether.Connected && trike.Tether.Seconds<bottle,"off the ramp the rider drains only the trike bottle");
            if(OceanWorld.World is 0 or 2)
            {
                FoulAir.Set(game,false);
                yield return new WaitForSeconds(.5f);
                bottle=trike.Tether.Seconds;
                suit=game.SuitSeconds;
                yield return new WaitForSeconds(1);
                Require(!game.OnSuit && !trike.Tether.Connected && trike.Tether.Seconds==bottle && game.SuitSeconds>=suit,
                    "in clean air the rider needs neither the hose nor the suit");
                FoulAir.Set(game,true);
                yield return new WaitForSeconds(.6f);
                Require(trike.Tether.Connected,"foul air brings the hose back");
            }
            var port=trike.Model.AirPort;
            var hose=port.Find("Air hose").GetComponent<MeshRenderer>();
            var reach=hose.bounds;
            reach.Expand(.002f);
            Require(hose.enabled && reach.Contains(port.TransformPoint(trike.Tether.Coupling)) && reach.Contains(port.position) &&
                System.Array.TrueForAll(hose.sharedMaterials,m=>!m.HasProperty("_Wear")),"the hose stays drawn along its whole length and never chips");
            ShipMassChecks.Trike(game,shipment,false);
            Require(Voice("OxygenLock"),"oxygen fitting seats when the rider is supplied");
            CheckPin("STERN RAMP",game.CargoRamp.Tip);
            Input(default,Key.Space,Key.D);
            yield return new WaitForSeconds(.25f);
            Require(Quaternion.Angle(fork.localRotation,Quaternion.identity)>20 &&
                Vector3.Distance(fork.InverseTransformPoint(glove.position),new(.312f,.79f,-.231f))<.004f,
                "glove follows the steering head through a turn");
            Capture("trike-riding");
            Input(default,Key.Space);
            yield return new WaitForSeconds(.4f);
            yield return Tap(Key.I);
            Require(!trike.Powered && trike.Riding,"stop engine while still riding");
            Require(Voice("TrikeStop"),"axle shutdown is audible before dismount");
            yield return Tap(Key.F);
            Require(game.Seat==Expedition.Station.Walking && !trike.Riding && !trike.Docked &&
                !trike.Loaded && game.Tools.Carrying,"step onto terrain and recover the freight case");
            yield return Aim(trike.Root.position+trike.Root.up*.62f);
            Capture("trike-outside");
            yield return Tap(Key.F);
            Require(trike.Riding && trike.Loaded,"remount from terrain without consuming F twice");
            yield return Tap(Key.I);
            Input(default,Key.S);
            for(int i=0;i<170 && trike.Root.position.z< -14.7f;i++) yield return null;
            Input(default,Key.Space);
            yield return new WaitForSeconds(.6f);
            Require(!game.Outside && trike.Root.position.z> -15,"back up the slope into the cargo aisle");
            var stopped=trike.Root.position;
            var heading=trike.Root.rotation;
            yield return Tap(Key.F);
            yield return new WaitForSeconds(.4f);
            Require(game.Seat==Expedition.Station.Walking && trike.Docked && !trike.Loaded &&
                game.Tools.Carrying && game.Freight.CarriedBy(game.FreightPeer)==shipment &&
                trike.Root.position==stopped && trike.Root.rotation==heading && !trike.Powered,
                "park exactly where the rider stopped and return the original case");
            ShipMassChecks.Trike(game,shipment,true);
            Require(Voice("OxygenRelease"),"oxygen fitting releases on return to the hold");
            yield return Aim(trike.Root.position+trike.Root.up*.62f);
            float reserve=trike.Tether.Seconds;
            Require(trike.ChargeKWh<CargoTrike.BatteryKWh && reserve<TrikeTether.Capacity &&
                game.Prompt.Contains("R   Connect"),"spent charge and oxygen on return to the open hold");
            yield return Tap(Key.R);
            for(int i=0;i<200 && trike.ChargeKWh<CargoTrike.BatteryKWh;i++) yield return null;
            Require(trike.Servicing && trike.ChargeKWh==CargoTrike.BatteryKWh &&
                trike.Tether.Seconds==reserve && !trike.Riding,"vented bay permits charging but cannot supply oxygen");
            yield return Tap(Key.R);
            Require(!trike.Servicing && game.Tools.Carrying,"disconnect and retain the shipment");
        }
    }
}
