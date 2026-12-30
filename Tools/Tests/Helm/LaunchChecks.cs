#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // HELIOPAUSE_FREIGHT_TEST=launch Tools/Tests/Freight/freight-tests.sh
    public static partial class HelmChecks
    {
        static IEnumerator Supports(LandingGear gear)
        {
            var damage=game.damage;
            var local=game.Local;
            yield return new WaitForSeconds(2);
            var start=local.Position;
            Vector3 Up() => Quaternion.Inverse(game.Rotation)*Vector3.up;
            var upright=Up();
            var seat=game.eyes.transform.position;
            yield return Tap(Key.V);
            Check(game.Exterior && game.pilot.gameObject.activeSelf && Vector3.Distance(game.eyes.transform.position,seat)>5,
                "V shows the pilot from outside");
            Physics.SyncTransforms();
            for(int i=0;i<4;i++)
            {
                var shoe=gear.Parts(i)[0];
                var sole=new Vector3(0,float.PositiveInfinity,0);
                foreach(var vertex in ShipDetail.PhysicalMesh(shoe.GetComponent<MeshFilter>()).vertices)
                {
                    var point=shoe.TransformPoint(vertex);
                    if(point.y<sole.y) sole=point;
                }
                float gap=float.PositiveInfinity;
                foreach(var hit in Physics.RaycastAll(sole+Vector3.up,Vector3.down,2))
                    if(hit.collider is MeshCollider tile && tile.name=="Ocean island" &&
                        tile.GetComponent<MeshRenderer>().enabled && tile.sharedMesh==tile.GetComponent<MeshFilter>().sharedMesh)
                        gap=Mathf.Min(gap,hit.distance-1);
                // The drawn shoe sits in its dent, the terrain collider stays at grade.
                float depth=gear.Sunk(i);
                Check(Mathf.Abs(gap+depth)<.01f,$"shoe {i} gap {gap*1000:F1} mm on soil dented {depth*1000:F1} mm");
            }
            yield return Tap(Key.V);
            Check(!game.Exterior && Vector3.Distance(game.eyes.transform.position,seat)<.05f,
                "V returns to the pilot's eye");
            damage.Touchdown(8.1f,Vector3.up,true,false);
            damage.Touchdown(8.1f,Vector3.up,true,false);
            Check(damage.LegsIntact==2,"successive hard landings load different legs");
            damage.Service();
            for(int i=0;i<4;i++)
            {
                var corner=LandingGear.Feet[i];
                var parts=gear.Parts(i);
                damage.Contact(corner,Vector3.up,11,i+2);
                yield return new WaitForSeconds(4);
                Check(!damage.LegIntact(i) && damage.LegsIntact==3 && damage.Integrity==100 && damage.CanSeal &&
                    Array.TrueForAll(parts,t=>!t.gameObject.activeSelf),$"leg {i} detaches without breaching the hull");
                var feet=Shader.GetGlobalVectorArray("_FloraSupports");
                Check(feet is {Length:8} && feet[2*i].w==0 && feet[2*((i+1)%4)].w==1,
                    $"only the missing shoe {i} releases the grass");
                // Position tracks the cabin. Measure the drop at the failed corner and amidships.
                var change=Up()-upright;
                var middle=Vector3.forward*LandingSupport.Midships;
                corner.y=0;
                float tilt=Vector3.Dot(change,corner-middle);
                float drop=start.y-local.Position.y-Vector3.Dot(change,middle);
                Check(local.Bedded && drop-tilt>KestrelGear.Sag && drop>-.03f && tilt< -KestrelGear.Sag,
                    $"leg {i} lost, corner down {drop-tilt:F3} m, centre down {drop:F3} m, bedded {local.Bedded}");
                damage.Service();
                yield return new WaitForSeconds(4);
                Check(damage.LegsIntact==4 && Array.TrueForAll(parts,t=>t.gameObject.activeSelf) &&
                    Shader.GetGlobalVectorArray("_FloraSupports")[2*i].w==1 && Mathf.Abs(local.Position.y-start.y)<.01f,
                    $"leg {i} restored with its footprint, height change {local.Position.y-start.y:F3} m");
            }
            Check(Vector3.Distance(start,local.Position)<.15f,$"four repairs shift the ship {Vector3.Distance(start,local.Position):F3} m");
        }

        static IEnumerator Launch()
        {
            var e=game;
            var gear=e.damage.skin.GetComponent<LandingGear>();
            yield return Supports(gear);
            var start=e.Local.Position;
            yield return Tap(Key.H);
            yield return Tap(Key.Space);
            Check(e.GearDown && !e.EngineOn && !e.Hovering && !e.InOrbit && Vector3.Distance(start,e.Local.Position)<.01f,
                "cold engines leave the ship on its feet");
            // Measure battery endurance without the reactor supplying the idle load.
            e.Power.Reactor.TogglePower();
            var voices=e.sounds.GetComponentsInChildren<AudioSource>();
            AudioSource Voice(AudioClip clip) => Array.Find(voices,v=>clip && v.clip==clip && !v.loop && v.volume>0);
            AudioSource Drive(string name) => Voice(Resources.Load<AudioClip>("Flight/"+name));
            yield return Tap(Key.I);
            Check(e.EngineOn && e.DriveReady && Drive("DriveCrank"),"I closes the starter and enables control immediately");
            var filter=e.engines.GetComponent<AudioLowPassFilter>();
            yield return new WaitForSeconds(.45f);
            Check(e.Starting && e.EngineSpool is >0 and <1 && e.engines.volume>0 && Drive("SpoolUp"),
                $"ignition audible at {e.EngineSpool:P0}");
            yield return new WaitForSeconds(DriveResponse.StartSeconds);
            float surface=filter.cutoffFrequency;
            float pack=e.PowerPercent;
            yield return new WaitForSeconds(1.2f);
            Check(filter.enabled && e.EngineSpool==1 && e.engines.volume>0 && e.PowerPercent<pack && e.PowerDraw is >31 and <40,
                $"filtered idle at {surface:F0} Hz draws {e.PowerDraw:F1} kW");
            double hours=e.Power.HoursLeft;
            yield return Tap(Key.I);
            yield return new WaitForSeconds(.45f);
            Check(!e.EngineOn && e.PowerDraw<1 && e.Power.HoursLeft>hours*25 && e.EngineSpool is >0 and <1 &&
                e.engines.volume>0 && Drive("SpoolDown"),$"rundown at {e.EngineSpool:P0} on {e.PowerDraw:F2} kW");
            yield return new WaitForSeconds(DriveResponse.StopSeconds);
            e.Power.Reactor.TogglePower();
            var jets=e.weather.exhaust;
            Check(e.EngineSpool==0 && e.engines.volume<.001f && jets.ChamberDrive==0 && jets.MainDrive==0 &&
                Shader.GetGlobalVector("_Exhaust").w==0,"rundown silences the drive and extinguishes the chambers");
            yield return Tap(Key.I);
            yield return new WaitForSeconds(DriveResponse.StartSeconds+.2f);
            foreach(var (speed,label) in new[]{(10f,"10 M/S"),(300f,"300 M/S"),(2500f,"2.5 KM/S")})
            {
                e.SetLimiter(Expedition.LimiterAt(speed));
                Check(Mathf.Abs(e.SpeedCap-speed)<.02f*speed && e.LimitText==label,
                    $"limiter at {speed} m/s allows {e.SpeedCap} and reads {e.LimitText}");
            }
            e.SetLimiter(1);
            Check(e.SpeedCap>=ProximityFlight.Unlimited,"MAX leaves the envelope open");
            Press(Key.W);
            yield return new WaitForSeconds(.5f);
            Check(!e.Hovering && Vector3.Distance(start,e.Local.Position)<.01f && e.Output<.05f,"W cannot drag a parked ship");
            yield return Tap(Key.H);
            yield return new WaitForSeconds(.15f);
            Check(e.Local.Clearance is >=0 and <.1f && jets.LiftDrive>.04f && Voice(e.sounds.lift),
                $"lift cue and jet load {jets.LiftDrive:P0} before release at {e.Local.Clearance:F3} m");
            yield return new WaitForSeconds(1.6f);
            float pitch=e.Attitude.y,bank=e.Bank;
            yield return new WaitForSeconds(3.2f);
            Check(!e.Local.Lifting && e.Local.Clearance>1.3f && e.Holding && e.PilotSpeed<.08f && e.Local.HoldJets.sqrMagnitude>0 &&
                Mathf.Abs(e.Attitude.y-pitch)<.2f && Mathf.Abs(Mathf.DeltaAngle(bank,e.Bank))<.2f && e.Warning.Text=="",
                $"H holds attitude without warning at {e.Local.Clearance:F2} m, drift {e.PilotSpeed:F3} m/s");
            yield return Tap(Key.H);
            yield return new WaitForSeconds(.75f);
            Check(!e.Holding && e.Local.HoldJets==Vector3.zero && e.PilotSpeed>.02f,$"H releases drift at {e.PilotSpeed:F2} m/s");
            var mouths=Shader.GetGlobalVectorArray(EngineWash.JetMouth);
            var axes=Shader.GetGlobalVectorArray(EngineWash.JetDirection);
            Check(mouths.Length==EngineWash.OutletCount && axes.Length==mouths.Length &&
                mouths[6].w>0 && mouths[7].w>0 && axes[6].y<-.99f && axes[7].y<-.99f,"both aft lift jets blow down");
            Check(jets.LiftDrive>.12f && jets.MainDrive<.1f && jets.ChamberDrive>.1f &&
                Mathf.Abs(Shader.GetGlobalVector("_Exhaust").w-jets.ChamberDrive)<.001f,"hover lights idle chambers on belly thrust");
            yield return Tap(Key.H);
            yield return new WaitForSeconds(1.2f);
            Press(Key.C);
            float deadline=Time.time+20;
            while(e.Hovering && !e.Lost && Time.time<deadline && e.VerticalSpeed> -1.5f) yield return null;
            Press();
            while(e.Hovering && !e.Lost && Time.time<deadline) yield return null;
            Check(!e.Hovering && !e.Lost && !e.Afloat && e.GearDown && e.damage.Integrity==100 && e.damage.LegsIntact==4,
                $"C settles on four legs, clearance {e.Local.Clearance:F2} m, speed {e.VerticalSpeed:F2} m/s");
            yield return LaunchManoeuvres(gear,surface);
        }

        static IEnumerator LaunchManoeuvres(LandingGear gear,float surface)
        {
            var e=game;
            var damage=e.damage;
            var jets=e.weather.exhaust;
            Reset(Quaternion.identity,e.Local.Latitude*OceanWorld.Radius,e.Local.Longitude*OceanWorld.Radius,1500,Vector3.zero);
            Press(Key.LeftCtrl);
            yield return new WaitForSeconds(.45f);
            Check(e.Translation.y<0 && e.VerticalSpeed<0,"Ctrl descends like C");
            yield return Tap(Key.H);
            yield return new WaitForSeconds(2);
            var shoe=gear.Parts(0)[0];
            float y=shoe.position.y;
            yield return Tap(Key.L);
            yield return new WaitForSeconds(1.9f);
            var clip=Resources.Load<AudioClip>("Flight/GearUp");
            var motor=Array.Find(e.sounds.GetComponentsInChildren<AudioSource>(),v=>clip && v.clip==clip);
            Check(!e.GearDown && shoe.position.y>y+.5f && motor && Mathf.Approximately(motor.pitch,1),
                "L raises the shoe with the gear motor at normal pitch");
            var wind=new Vector3(40,0,500);
            damage.AirLoad(1,wind,60);
            Check(damage.LegsIntact==4 && damage.GearLoad==0,"stowed legs withstand the slipstream");
            yield return Tap(Key.L);
            yield return new WaitForSeconds(1.9f);
            Check(e.GearDown && Mathf.Abs(shoe.position.y-y)<.1f && motor && motor.clip==clip && Mathf.Approximately(motor.pitch,.92f),
                "L lowers the shoe with the same motor at lower pitch");
            damage.AirLoad(0,wind,60);
            damage.AirLoad(1,Vector3.forward*250,60);
            Check(damage.LegsIntact==4 && damage.GearLoad is >0 and <1,"exposed legs survive vacuum and subcritical flow");
            damage.AirLoad(1,wind,.1f);
            Check(damage.GearLoad>1 && damage.LegsIntact==4,"a short gust strains the legs without loss");
            damage.AirLoad(1,wind,.6f);
            Check(damage.LegsIntact==3 && !damage.LegIntact(1),"the windward forward strut goes first");
            damage.AirLoad(1,wind,4);
            Check(damage.LegsIntact==0 && damage.CanSeal && damage.Integrity==100,"sustained flow strips the legs alone");
            var held=e.Local.Position;
            yield return Tap(Key.F);
            yield return new WaitForSeconds(1);
            int balance=e.Manifest.Credits;
            Check(e.Seat==Expedition.Station.Walking && e.Holding && Vector3.Distance(held,e.Local.Position)<.08f,
                $"F leaves hold engaged, drift {Vector3.Distance(held,e.Local.Position):F3} m");
            Check(!e.Prompt.Contains("Patch") && e.Manifest.RepairCost(e)>=440 && !e.Manifest.Repair(e) &&
                e.Manifest.Credits==balance && damage.LegsIntact==0,"sheared legs require service on the ground");
            damage.Service();
            SeatPilot();
            yield return Tap(Key.Z);
            yield return new WaitForSeconds(.5f);
            Check(e.Cruising && !e.Holding && Body.z>1 && jets.MainDrive>.1f,"Z drives the main engines without W");
            float speed=Body.z;
            yield return Tap(Key.F);
            yield return new WaitForSeconds(.48f);
            Check(e.Seat==Expedition.Station.Walking && e.Cruising && Body.z>speed,"cruise accelerates after leaving the helm");
            SeatPilot();

            // Cross the boundary under thrust, close enough to exercise the actual transition in a few frames.
            Reset(Quaternion.identity,e.Local.Latitude*OceanWorld.Radius,e.Local.Longitude*OceanWorld.Radius,
                Squall.AtmosphereTop-40,Vector3.up*110);
            yield return Tap(Key.L);
            Check(!e.GearDown,"L folds the legs at speed");
            yield return Tap(Key.L);
            Check(e.GearDown,"L extends the legs at speed");
            Press(Key.Space);
            yield return new WaitForSeconds(.4f);
            Press();
            Check(e.InOrbit && !e.Path.OrbitSafe && e.VerticalSpeed>0 && e.Warning.Text=="" && !e.Warning.Urgent,
                $"rising ballistic exit without terrain warnings at {e.Altitude:F0} m");
            yield return Tap(Key.H);
            Check(e.Holding,"H commands a brake burn in space");
            for(float end=Time.time+20;e.PilotSpeed>=1 && Time.time<end;) yield return null;
            Check(e.PilotSpeed<1,$"space brake slows to {e.PilotSpeed:F2} m/s");
            yield return Tap(Key.H);
            yield return Tap(Key.T);
            Check(!e.Holding && e.Warp==1 && !e.Path.OrbitSafe,"T leaves unsafe flight at normal speed");
            yield return new WaitForSeconds(.85f);
            float cutoff=e.engines.GetComponent<AudioLowPassFilter>().cutoffFrequency;
            Check(cutoff<surface && Mathf.Abs(cutoff-900)<5,$"engine filter drops from {surface:F0} to {cutoff:F0} Hz");
            yield return Tap(Key.V);
            yield return new WaitForSeconds(.65f);
            Check(e.Exterior && e.engines.volume<.001f,"exterior exhaust is silent in vacuum");
            yield return Tap(Key.V);
            e.StopTurn(Quaternion.Euler(30,37,-24));
            yield return Tap(Key.R);
            Check(e.Leveling && !e.Holding,"R levels without hold");
            for(float end=Time.time+6;e.Leveling && Time.time<end;) yield return null;
            Check(!e.Leveling && Mathf.Abs(e.Attitude.y)<.5f && Mathf.Abs(e.Bank)<.5f && Mathf.Abs(e.Attitude.x-37)<1,
                $"R preserves heading {e.Attitude.x:F1}, pitch {e.Attitude.y:F1}, bank {e.Bank:F1}");
            foreach(var key in new[]{Key.E,Key.Q})
            {
                float level=e.Bank,sign=key==Key.E?-1:1;
                float Firing() => sign*(jets.StarboardDrive-jets.PortDrive);
                Press(key);
                yield return new WaitForSeconds(.1f);
                Check(sign*e.RollTorque>0 && Firing()>0,$"{key} fires the correct roll bank");
                yield return new WaitForSeconds(1.55f);
                float roll=sign*Mathf.DeltaAngle(level,e.Bank);
                Check(e.Seat==Expedition.Station.Helm && Firing()>0 && roll>25,$"{key} rolls {roll:F1} degrees under thrust");
                Press();
                yield return new WaitForSeconds(.12f);
                Check(Firing()<0 && sign*e.RollTorque<0,$"releasing {key} fires the opposite bank");
                yield return new WaitForSeconds(.95f);
            }
        }
    }
}
#endif
