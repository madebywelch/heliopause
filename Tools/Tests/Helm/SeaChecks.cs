#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // HELIOPAUSE_FREIGHT_TEST=sea Tools/Tests/Freight/freight-tests.sh
    public static partial class HelmChecks
    {
        static IEnumerator Sea(double calm,double gale)
        {
            // Only Swift supports soft descent and diving.
            if(game.Hull==ShipType.Swift)
            {
                // L2 counts only at the helm, and the hands learn of the seat in the next frame.
                for(int i=0;i<600 && game.Hands.Context!=Ctx.Flight;i++) yield return null;
                Check(game.Hands.Context==Ctx.Flight,"the hands are at the helm");
                Sky(calm);
                SinkToLand();
                SinkToWater(0);
                SinkToWater(10);
                HoldIntoWater(calm,"C",on => Press(on ? new[]{Key.C} : Array.Empty<Key>()));
                HoldIntoWater(calm,"L2",on => Put(game.Hands,"left2",on ? 1f : 0f));
                yield break;
            }
            var pad=LandingSite.Current;
            Reset(pad.Pose,pad.East,pad.North,pad.Deck,Vector3.zero);
            game.Local.Park(pad);
            Sky(calm);
            CheckSeaFloor(game,false);
            LocalShower(game);
            FullLift(false);
            yield return DryWash(game);

            Reset(Quaternion.identity,East+beachRange*Math.Sin(beachCourse*Mathf.Deg2Rad),
                North+beachRange*Math.Cos(beachCourse*Mathf.Deg2Rad),15,Vector3.zero);
            game.HelmAction("Hover");
            yield return new WaitForSeconds(2);
            CheckSeaFloor(game,true,shoal:true);

            Reset(Quaternion.identity,East,North,.3f,Vector3.down*.3f);
            Sky(gale);
            game.HelmAction("Engine");
            Fly(8);
            yield return Swell(game);
            CheckSeaFloor(game,true);
            Drift(game);

            Reset(Quaternion.identity,East,North,.3f,Vector3.down*.3f);
            Sky(calm);
            Fly(8);
            FullLift(true);
            Reset(Quaternion.identity,East,North,.3f,Vector3.down*.3f);
            Sky(calm);
            Fly(8);
            yield return Wash(game);
            game.damage.Service();
            game.damage.Touchdown(86,Vector3.down,true,true);
            Check(game.damage.CanSeal && game.damage.Integrity is >=87 and <100 && !game.damage.Debris &&
                !game.damage.GlassOpen,"an inverted water impact strains the hull without puncturing it");
            Contact(game);
        }

        static void LocalShower(Expedition e)
        {
            // A clear departure can have no showers for miles. Find a dry
            // edge of a real front, then keep both observers on the same clock.
            var air=e.weather.Airflow;
            float departure=air.Seconds;
            double latitude=e.Latitude, longitude=e.SurfaceAngle;
            var origin=OceanWorld.Point(latitude,longitude);
            Vector3 rainSite=default;
            for(int ahead=0;ahead<86400 && rainSite==default;ahead+=600)
            {
                if(air.Forecast(latitude,longitude,ahead).Rain>0) continue;
                for(int distance=500;distance<=10000 && rainSite==default;distance+=500)
                for(int azimuth=0;azimuth<360;azimuth+=10)
                {
                    var offset=Quaternion.Euler(0,azimuth,0)*Vector3.forward*distance;
                    var weather=air.Forecast(latitude+offset.x/OceanWorld.Radius,
                        longitude+offset.z/(OceanWorld.Radius*Math.Cos(latitude)),ahead);
                    if(weather.Rain<=.22f) continue;
                    rainSite=offset;
                    air.Seek(departure+ahead,e.Local.Position.y,origin);
                    break;
                }
            }
            Check(rainSite!=default,$"a passing shower is within 10 km of the dry ship at {air.Seconds:F0} s");
            var station=typeof(Expedition).GetMethod("SetStation",Hidden);
            station.Invoke(e,new object[]{Expedition.Station.Walking});
            e.GetComponent<CharacterController>().enabled=false;
            e.transform.position=Quaternion.Inverse(e.Rotation)*rainSite;
            e.weather.Simulate(e,Dt);
            var shower=e.weather.shower;
            float localRain=Shader.GetGlobalFloat("_RainAmount");
            Check(e.Outside && e.weather.Airflow.Rain<.01f && localRain>.1f && shower.gameObject.activeSelf &&
                Mathf.Abs(Vector3.Distance(shower.transform.position,e.eyes.transform.position)-19)<.1f,
                $"walker encounters {localRain:P0} rain {rainSite.magnitude:F0} m away while the ship stays dry");
            station.Invoke(e,new object[]{Expedition.Station.Helm});
            e.weather.Simulate(e,Dt);
            Check(Shader.GetGlobalFloat("_RainAmount")<.01f,"returning to the helm restores local weather");
            air.Seek(departure,e.Local.Position.y,origin);
        }

        // Only an incoming dive should need the automatic stop.
        static void SinkToWater(float initialSink)
        {
            var gear=game.damage.skin.GetComponent<LandingGear>();
            bool safe=game.Settings.safeAutopilot,stopped=false;
            Put(game.Settings,"safeAutopilot",true);
            Put(game,"GearDown",false);
            gear.Restore(false);
            Reset(Quaternion.identity,East,North,50,Vector3.down*initialSink);
            Step(); // ManualEntry clears Offshore until the first surface sample.
            Press(Key.C);
            float speed=0;
            for(int i=0;i<40/Dt && !game.Afloat;i++)
            {
                speed=-game.Local.Velocity.y;
                Step();
                stopped|=game.SafeBraking;
            }
            Check(stopped==(initialSink>0) && game.Afloat && speed<=HullDamage.WaterLimit,
                $"C held with the legs up from {initialSink} m/s down, autopilot stop {stopped}, afloat {game.Afloat} at {speed:F1} m/s from 50 m");
            Press();
            Put(game,"GearDown",true);
            gear.Restore(true);
            Put(game.Settings,"safeAutopilot",safe);
        }

        // One press of C must also set her down on two legs, and without any with the gear left up.
        static void SinkToLand()
        {
            var pad=LandingSite.Current;
            bool safe=game.Settings.safeAutopilot;
            Put(game.Settings,"safeAutopilot",true);
            foreach(int lost in new[]{2,4})
            {
                Reset(pad.Pose,pad.East,pad.North,pad.Deck+20,Vector3.zero);
                for(int i=0;i<lost;i++) game.damage.Contact(LandingGear.Feet[i],Vector3.up,8,i+2);
                Put(game,"GearDown",lost<4);
                Press(Key.C);
                float speed=0;
                int n=0;
                for(;n<60/Dt && game.Hovering;n++)
                {
                    speed=-game.Local.Velocity.y;
                    Step();
                }
                Check(game.damage.LegsIntact==4-lost && !game.Hovering && speed<=HullDamage.GearLimit && game.damage.Integrity==100,
                    $"C held with {4-lost} legs lands in {n*Dt:F1} s at {speed:F1} m/s, hull {game.damage.Integrity:F0}%");
            }
            Press();
            game.damage.Service();
            Put(game,"GearDown",true);
            game.damage.skin.GetComponent<LandingGear>().Restore(true);
            game.Local.Park(pad);
            Put(game.Settings,"safeAutopilot",safe);
        }

        static void FullLift(bool water)
        {
            Check(game.EngineOn && game.EngineSpool>.95f && !game.Hovering && game.Afloat==water,
                $"warmed for Space liftoff from {(water?"water":"land")}");
            Press(Key.Space);
            for(int i=0;i<15;i++) Step();
            float release=game.Local.Clearance;
            for(int i=0;i<90;i++) Step();
            Press();
            float clearance=game.Local.Clearance;
            Check(game.Hovering && !game.Afloat && game.Local.Velocity.y>0 &&
                (water?release<1 && clearance is >.5f and <8:release<.15f && clearance is >1 and <7),
                $"open limit lift clears {(water?"swell":"ground")} by {release:F2} m at 0.25 s and {clearance:F2} m at 1.75 s");
        }

        // The press that lands her must not dive her. The next one does.
        static void HoldIntoWater(double calm,string key,Action<bool> hold)
        {
            float Depth() => game.Local.WaveHeight-game.Local.Position.y;
            Reset(Quaternion.identity,East,North,20,Vector3.zero);
            Sky(calm);
            hold(true);
            Check(game.Hands.Climb<0,$"{key} asks for down");
            for(int i=0;i<60/Dt && !game.Afloat;i++) Step();
            bool touched=game.Afloat,dived=false;
            float deepest=0;
            for(int i=0;i<3/Dt;i++)
            {
                Step();
                dived|=game.Local.Diving;
                deepest=Mathf.Max(deepest,Depth());
            }
            Check(touched && game.Afloat && !dived && deepest<1.5f,
                $"{key} held 3 s past the touch leaves her afloat, touched {touched}, dived {dived}, deepest {deepest:F2} m");
            hold(false);
            Step();
            hold(true);
            for(int i=0;i<3/Dt;i++) Step();
            Check(game.Local.Diving && Depth()>2,$"{key} pressed again dives to {Depth():F2} m in 3 s");
            hold(false);
        }

        static IEnumerator DryWash(Expedition e)
        {
            var pad=LandingSite.Current;
            Reset(pad.Pose,pad.East,pad.North,pad.Deck+4,Vector3.zero);
            e.HelmAction("Hover");
            var exhaust=e.weather.exhaust;
            int start=exhaust.DustEmitted;
            yield return new WaitForSeconds(2.5f);
            Check(e.weather.Airflow.Rain<.08f && e.Hovering && exhaust.LiftDrive>.04f &&
                exhaust.DustEmitted>start && exhaust.DustCount is >0 and <=128,
                $"dry hover at {e.Altitude:F1} m raises {exhaust.DustEmitted-start} dust particles, {exhaust.DustCount} active, " +
                $"rain {e.weather.Airflow.Rain:F2}, hovering {e.Hovering}, lift {exhaust.LiftDrive:F2}");
            e.HelmAction("Engine");
            // Landing itself kicks up a second cloud. Support the ship without a strike.
            e.Local.Park(pad);
            yield return new WaitForSeconds(4.2f);
            Check(!e.EngineOn && exhaust.LiftDrive==0 && exhaust.DustCount==0,
                $"after cutoff lift {exhaust.LiftDrive:F2}, {exhaust.DustCount} dust particles left");
        }

        static IEnumerator Swell(Expedition e)
        {
            Put(e,"Exterior",true);
            yield return null;
            var attitude=Quaternion.Euler(e.Attitude.y,e.Attitude.x,e.Bank);
            try
            {
                foreach(var residual in new[]{new Vector2(1.3f,0),new Vector2(0,-2)})
                {
                    e.StopTurn(Quaternion.Euler(residual.x,e.Attitude.x,residual.y));
                    yield return null;
                    var right=e.Rotation*e.eyes.transform.right;
                    float roll=Mathf.Asin(Mathf.Clamp(right.y,-1,1))*Mathf.Rad2Deg;
                    Check(e.Afloat && e.Exterior && Mathf.Max(Mathf.Abs(e.Attitude.y),Mathf.Abs(e.Bank))>.6f &&
                        Mathf.Abs(roll)<.25f,$"afloat camera roll {roll:F3} degrees at residual pitch {e.Attitude.y:F3}, " +
                        $"bank {e.Bank:F3}, wave rotation {e.Local.SeaRotation.eulerAngles:F2}");
                }
            }

            finally { e.StopTurn(attitude); }

            float low=e.Local.Position.y,high=low,minBank=180,maxBank=-180,worstBank=0;
            bool afloat=true;
            for(int i=0;i<480 && (i<240 || high-low<=.6f);i++)
            {
                yield return null;
                afloat&=e.Afloat && !e.Lost;
                var right=e.Rotation*e.eyes.transform.right;
                worstBank=Mathf.Max(worstBank,Mathf.Abs(Mathf.Asin(Mathf.Clamp(right.y,-1,1))*Mathf.Rad2Deg));
                low=Mathf.Min(low,e.Local.Position.y);
                high=Mathf.Max(high,e.Local.Position.y);
                float bank=Mathf.DeltaAngle(0,e.Local.SeaRotation.eulerAngles.z);
                minBank=Mathf.Min(minBank,bank);
                maxBank=Mathf.Max(maxBank,bank);
            }
            Check(e.Exterior && worstBank<.25f,$"external horizon stays level in swell, peak bank {worstBank:F2} degrees");
            Check(afloat && high-low>.6f && maxBank-minBank>3,
                $"afloat {afloat}, peak-to-peak heave {high-low:F2} m, roll {maxBank-minBank:F1} degrees");
            Put(e,"Exterior",false);
        }

        static (float pressure,float height) ReadWake()
        {
            var field=Shader.GetGlobalTexture("_SeaWake") as RenderTexture;
            if(!field || !field.IsCreated()) throw new InvalidOperationException("Missing GPU sea response");
            var prior=RenderTexture.active;
            var readback=new Texture2D(field.width,field.height,TextureFormat.RGBAHalf,false,true);
            try
            {
                RenderTexture.active=field;
                readback.ReadPixels(new Rect(0,0,field.width,field.height),0,0,false);
                float pressure=0,height=0;
                foreach(var pixel in readback.GetPixels())
                {
                    pressure=Mathf.Min(pressure,pixel.a);
                    if(pixel.a<-.05f) height=Mathf.Min(height,pixel.r);
                }
                return (pressure,height);
            }
            finally
            {
                RenderTexture.active=prior;
                Object.Destroy(readback);
            }
        }

        static IEnumerator Wash(Expedition e)
        {
            e.HelmAction("Engine");
            yield return new WaitForSeconds(2.25f);
            var calm=ReadWake();
            Check(!e.EngineOn && e.Afloat && calm.pressure>-.001f,"no jet pressure on the ocean after engine cutoff");
            int before=e.weather.sea.JetSprayCount;
            int dust=e.weather.exhaust.DustEmitted;
            e.HelmAction("Engine");
            yield return new WaitForSeconds(DriveResponse.StartSeconds+.2f);
            e.HelmAction("Hover");
            float pressure=0,height=0,earlyPressure=0;
            for(int i=0;i<4;i++)
            {
                yield return new WaitForSeconds(.3f);
                var wake=ReadWake();
                if(i<2) earlyPressure=Mathf.Min(earlyPressure,wake.pressure);
                pressure=Mathf.Min(pressure,wake.pressure);
                height=Mathf.Min(height,wake.height);
            }
            int spray=e.weather.sea.JetSprayCount-before;
            Check(e.weather.exhaust.DustEmitted==dust,"jets raise spray without creating dust over open water");
            Check(earlyPressure<-.01f && e.Hovering && e.Holding && e.Local.Velocity.y>0 && !e.Afloat,
                $"sea lift loads the surface at {earlyPressure:F2} before rising at {e.Local.Velocity.y:F2} m/s");
            Check(pressure<-.05f && height<-.01f && spray>0,
                $"jet pressure {pressure:F2}, GPU sea depression {height:F2} m, {spray} jet spray particles during liftoff");
        }

        static void Drift(Expedition e)
        {
            Vector3 Flat(Vector3 v) => new(v.x,0,v.z);
            var start=e.Local.Position;
            var expected=Vector3.zero;
            for(int i=0;i<900;i++)
            {
                e.Local.Tick(e,Vector3.zero,Dt,e.Rotation);
                expected+=e.Local.DriftVelocity*Dt;
            }
            var actual=Flat(e.Local.Position-start);
            Check(!e.EngineOn && e.Afloat && e.damage.Integrity==100 && actual.magnitude>2 &&
                (expected-actual).magnitude<Mathf.Max(1,.08f*expected.magnitude),$"unpowered drift over 15 s follows the sea by {actual}, expected {expected}");
            e.HelmAction("Engine");
            var speed=Flat(e.Local.Velocity);
            e.HelmAction("Hover");
            Check(e.DriveReady && e.Local.Lifting && e.Holding,"a single hover command engages during ignition");
            e.Local.Tick(e,Vector3.zero,Dt,e.Rotation);
            Check(e.Local.Lifting && e.Holding && speed.magnitude>.2f &&
                (Flat(e.Local.Velocity)-speed).magnitude<.25f,"sea launch carries drift into the initial lift stroke");
        }

        static void Contact(Expedition e)
        {
            Reset(Quaternion.identity,East,North,-3,new Vector3(0,-1,8));
            e.HelmAction("Engine");
            var block=GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.GetComponent<BoxCollider>().enabled=false;
            block.AddComponent<MeshCollider>().sharedMesh=block.GetComponent<MeshFilter>().sharedMesh;
            block.name="Offshore rock";
            // Kestrel’s bow ends 13.54 m forward of the deck origin.
            var obstacle=block.transform;
            block.SetActive(false);
            e.weather.Simulate(e,Dt);
            e.Local.Tick(e,Vector3.zero,Dt,e.Rotation);
            var start=e.Local.Position;
            Check(!e.EngineOn && e.Local.Offshore && e.Local.Velocity.z>7 && e.Local.ImpactCount==0,
                "an unpowered splash retains forward motion before reaching the rock");
            obstacle.localScale=new(5,4,.15f);
            obstacle.gameObject.SetActive(true);
            for(int i=0;i<24 && e.Local.ImpactCount==0;i++)
            {
                var inverse=Quaternion.Inverse(e.Rotation);
                obstacle.SetPositionAndRotation(inverse*(start+new Vector3(0,0,14.3f)-e.Local.Position),inverse);
                Physics.SyncTransforms();
                e.Local.Tick(e,Vector3.zero,Dt,e.Rotation);
            }
            float travel=e.Local.Position.z-start.z;
            Check(e.Local.ImpactCount>0 && travel is >.25f and <1 && e.Local.Velocity.z<2,
                $"floating bow stops after {travel:F2} m against a rock, forward speed {e.Local.Velocity.z:F2} m/s");
            var met=e.Local.Contacts.Latest();
            if(met.Length==0) throw new InvalidOperationException("No offshore contact recorded");
            Check(met[0].What==obstacle.name && met[0].Speed>5 && Math.Abs(met[0].North-North)<20,
                $"the hit names {met[0].What} at {met[0].Speed:F1} m/s, {met[0].East:F1} east and {met[0].North:F1} north");
            var record=typeof(Snapshots).GetMethod("Describe",Hidden).Invoke(e.GetComponent<Snapshots>(),null);
            Check(JsonUtility.ToJson(record).Contains($"\"Contacts\":[{{\"What\":\"{obstacle.name}\""),"the record of key U begins its contacts with the last hit");
            Object.Destroy(block);
        }

        static void CheckSeaFloor(Expedition e,bool water,bool shoal=false)
        {
            // Mesh vertices, physics and the sea shader must classify the same bed.
            var atlas=Shader.GetGlobalTexture("_FloorAtlas") as Texture2D;
            Check(atlas && atlas.isReadable && atlas.format==TextureFormat.RGFloat,
                $"{e.Route.Origin} coastal depth texture published");
            int dry=0,wet=0;
            float error=0;
            double east=e.Latitude*OceanWorld.Radius,north=e.SurfaceAngle*OceanWorld.Radius;
            for(int x=-64;x<=64;x+=8)
            for(int z=-64;z<=64;z+=8)
            {
                if(!OceanWorld.TryFloor(east+x,north+z,out float bed))
                    throw new InvalidOperationException($"Missing coastal tile at {east+x:F1}, {north+z:F1}");
                bool land=OceanWorld.TryLand(east+x,north+z,out float deck,out _);
                if(land)
                {
                    dry++;
                    error=Mathf.Max(error,Mathf.Abs(deck+LandingGear.Feet[0].y-bed));
                }
                else
                {
                    wet++;
                    error=Mathf.Max(error,bed+OpenOcean.Draft);
                }
            }
            Check(error<.001f && (water ? wet>0 : dry>0),
                $"{e.Route.Origin} sea floor agrees with {dry} land and {wet} submerged contacts within {error*1000:F2} mm");
            // A wave may thin to nothing over its bed. It never drops below
            // it, stands taller than its own depth allows or ends in a wall.
            var sea=new SeaState();
            sea.Sample(east,north,e.weather.Airflow,e.weather.Airflow.SeaTime);
            int shallow=0;
            float under=0,over=0,step=0;
            for(int x=-60;x<=60;x+=3)
            for(int z=-60;z<=60;z+=3)
            {
                var point=new Vector3(x,0,z);
                float level=sea.Surface(point,out float depth);
                float standing=OceanWorld.Waterline(east+x,north+z);
                if(depth>0) under=Mathf.Max(under,standing-depth-level);
                if(depth is >0 and <3)
                {
                    shallow++;
                    over=Mathf.Max(over,level-standing-depth);
                }
                step=Mathf.Max(step,Mathf.Abs(sea.Surface(point+Vector3.right*.01f)-level));
            }
            Check((!shoal || shallow>0) && under<.001f && over<1.2f && step<.05f,
                $"{e.Route.Origin} surf at {shallow} shoal samples dips {under*1000:F1} mm below its bed, {over:F2} m over shoal depth and {step*100:F1} cm in a centimetre");
            // A sheet pushes whoever stands in it the way it runs.
            float fastest=0;
            bool flat=true;
            for(int i=0;i<64;i++)
            {
                sea.Sample(east,north,e.weather.Airflow,e.weather.Airflow.SeaTime+i*.37);
                // One place in a hundred thousand rounds onto the wrong side of a beat.
                for(int x=-60;x<=60;x+=3)
                for(int z=-60;z<=60;z+=3)
                    flat&=float.IsFinite(sea.Surface(new Vector3(x,0,z)));
                for(int x=-60;x<=60;x+=12)
                for(int z=-60;z<=60;z+=12)
                {
                    var flow=sea.Sheet(new Vector3(x,0,z));
                    flat&=float.IsFinite(flow.sqrMagnitude) && flow.y==0;
                    fastest=Mathf.Max(fastest,flow.magnitude);
                }
            }
            Check(flat && (!shoal || fastest>0) && fastest<=2.51f,$"{e.Route.Origin} sheets run up and back at {fastest:F2} m/s at most");
        }

    }
}
#endif
