using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        static CharacterController Body => game.GetComponent<CharacterController>();
        static Vector3 Up => Quaternion.Inverse(game.Rotation)*Vector3.up;

        // The soil under a point of the ship's frame, whatever else is there.
        static bool Soil(Vector3 at,out Vector3 point)
        {
            point=at;
            float best=float.PositiveInfinity;
            foreach(var hit in Physics.RaycastAll(at+Up*12,-Up,30,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(GroundBed.Terrain(hit.collider) && hit.distance<best) { best=hit.distance; point=hit.point; }
            return best<30;
        }

        static void PutPilot(Vector3 feet)
        {
            var body=Body;
            body.enabled=false;
            game.transform.position=feet+Up*.03f;
            body.enabled=!game.Feet.GravityWalk;
            game.Feet.Reset();
            typeof(Expedition).GetField("suitSeconds",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,560d);
            Physics.SyncTransforms();
        }

        // Push against the ship from every side for some seconds each, on foot
        // and jumping or crouched, then turn around and walk away.
        static IEnumerator Push(string state,params Vector3[] starts)
        {
            using var drawn=new SolidSweep(Ship);
            float deepest=0;
            int pushes=0;
            foreach(bool low in new[]{false,true})
            foreach(var start in starts)
            {
                if(!Soil(start,out var ground) || Mathf.Abs(ground.y-start.y)>3) continue;
                // The ground ray can hit the side of a boulder. A capsule
                // starting inside it cannot sweep its way back out.
                var feetAtStart=ground+Up*.03f;
                if(Physics.OverlapCapsule(feetAtStart+Up*Body.radius,feetAtStart+Up*(SolidSweep.Standing-Body.radius),
                    Body.radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore).Any(c=>c!=Body)) continue;
                PutPilot(ground);
                yield return null;
                pushes++;
                // Straight in, then along the hull both ways to find a gap.
                float side=Mathf.Abs(start.x)>4?-Mathf.Sign(start.x):0;
                var ahead=side!=0?Vector3.right*side:Vector3.back*Mathf.Sign(start.z);
                var across=Vector3.Cross(Vector3.up,ahead);
                for(int i=0;i<150;i++)
                {
                    var course=i<90?ahead:i<120?ahead+across*.8f:ahead-across*.8f;
                    var keys=low?new[]{Key.W,Key.LeftCtrl}:i%12==11?new[]{Key.W,Key.Space}:new[]{Key.W};
                    Input(Turn(course-Vector3.up*.2f),keys);
                    yield return null;
                    if(!game.Outside) break;
                    var feet=game.transform.position;
                    float depth=drawn.Reach(feet,game.transform.up,Body.height);
                    deepest=Mathf.Max(deepest,depth);
                    if(depth>=SolidSweep.Deepest) Require(false,$"{state}, {(low?"crouched":"standing")} from {start:F1}, " +
                        $"{depth:F2} m inside '{drawn.Name(feet,game.transform.up,Body.height,.12f)}'");
                    Afoot(state);
                }
                if(!game.Outside) continue;
                // Straight back out, or any other way past a leg.
                var stop=game.transform.position;
                for(int turn=0;turn<8 && Vector3.Distance(stop,game.transform.position)<=1;turn++)
                {
                    var way=Quaternion.Euler(0,(turn%2==0?1:-1)*((turn+1)/2)*45,0)*-ahead;
                    for(int i=0;i<40;i++)
                    {
                        Input(Turn(way-Vector3.up*.2f),low?new[]{Key.W,Key.LeftCtrl}:new[]{Key.W});
                        yield return null;
                    }
                }
                Input();
                Afoot(state);
                if(Vector3.Distance(stop,game.transform.position)<=1)
                    Require(false,$"{state}, {(low?"crouched":"standing")}, stuck after pushing from {start:F1}");
            }
            Require(pushes>starts.Length,$"{state}, {pushes} pushes against the ship on foot and crouched, plates come to {deepest:F2} m");
        }

        static void Afoot(string state)
        {
            var feet=game.transform.position;
            if(!Soil(feet,out var ground)) return;
            float sunk=Vector3.Dot(ground-feet,Up);
            if(sunk>.12f || game.Lost) Require(false,$"{state}, boots {sunk:F2} m under the ground at {feet:F2}");
        }

        static Vector3[] Round()
        {
            var size=game.Hull.Size;
            float y=LandingGear.Feet.Min(f=>f.y), aft=-size.z*.5f, fore=size.z*.5f;
            var points=new System.Collections.Generic.List<Vector3>();
            for(float z=aft-2;z<fore;z+=2.2f)
            {
                points.Add(new(size.x*.5f+1.5f,y,z));
                points.Add(new(-size.x*.5f-1.5f,y,z));
            }
            for(float x=-3.6f;x<4;x+=1.2f)
            {
                points.Add(new(x,y,fore+1));
                points.Add(new(x,y,aft-(game.CargoRamp?.Open==true?10:4)));
            }
            return points.ToArray();
        }

        // Drive at the hull from every side, and up the ramp in some lanes.
        static IEnumerator DriveAgainst(string state,params float[] lanes)
        {
            var trike=game.Trike;
            var ramp=game.CargoRamp;
            var (park,parked)=(trike.Root.position,trike.Root.rotation);
            trike.RestoreCharge(CargoTrike.BatteryKWh);
            PutPilot(new(.6f,.05f,trike.Root.position.z));
            yield return Aim(trike.Root.position+Vector3.up*.67f);
            yield return Tap(Key.F);
            yield return Tap(Key.I);
            Require(trike.Riding && trike.Powered,state+", mount the trike");
            using var drawn=new SolidSweep(Ship,trike.Root);
            const string climb="on the ramp";
            // Leave the bumper and the ground clearance out. The nose may brush the
            // tread that it climbs.
            void Whole(string where)
            {
                var root=trike.Root;
                string inside=drawn.Inside(root.position+root.up*.73f,new(.29f,.34f,.87f),root.rotation);
                if(inside!="") Require(false,$"{state}, trike {where} at {root.position:F2} is inside '{inside}'");
            }
            IEnumerator Drive(Key way,float seconds,string where)
            {
                Input(default,way);
                for(float t=0;t<seconds;t+=Frame) { yield return null; Whole(where); }
                Input(default,Key.Space);
                yield return new WaitForSeconds(.8f);
            }
            int runs=0;
            foreach(var start in Round())
            {
                if(Mathf.Abs(start.x)<4 && start.z<0 || !Soil(start,out var ground) || Mathf.Abs(ground.y-start.y)>3) continue;
                var ahead=Mathf.Abs(start.x)>4?Vector3.left*Mathf.Sign(start.x):Vector3.back;
                trike.Root.SetPositionAndRotation(ground,Quaternion.LookRotation(Vector3.ProjectOnPlane(ahead,Up),Up));
                yield return Drive(Key.W,3,"driving at the hull");
                var stop=trike.Root.position;
                yield return Drive(Key.S,1.5f,"backing away");
                Require(Vector3.Distance(stop,trike.Root.position)>.8f,$"{state}, trike backs away from the hull at {stop:F1}");
                runs++;
            }
            trike.RestoreCharge(CargoTrike.BatteryKWh);
            foreach(float x in lanes)
            {
                Require(Soil(new(x,ramp.Tip.y,ramp.Tip.z-2.5f),out var ground),state+", ground below the ramp");
                trike.Root.SetPositionAndRotation(ground,Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.forward,Up),Up));
                Input(default,Key.W);
                for(int i=0;i<240 && trike.Root.position.z<ramp.Sill.z+2;i++) { yield return null; Whole(climb); }
                Input(default,Key.Space);
                yield return new WaitForSeconds(.8f);
                Require(trike.Root.position.z>ramp.Sill.z+1.9f && trike.Inside,$"{state}, trike climbs the ramp {x:F1} m off its middle, now at {trike.Root.position:F2} beside "+
                    string.Join(", ",Physics.OverlapBox(trike.Root.position+trike.Root.up*.73f+trike.Root.forward*.15f,new(.52f,.57f,1.1f),
                        trike.Root.rotation).Select(c=>c.name).Distinct()));
                Input(default,Key.S);
                for(int i=0;i<240 && trike.Root.position.z>ramp.Tip.z-2;i++) { yield return null; Whole(climb); }
                Input(default,Key.Space);
                yield return new WaitForSeconds(.8f);
                Require(trike.Root.position.z<ramp.Tip.z-1.8f,$"{state}, trike backs down the ramp to {trike.Root.position:F2}");
            }
            yield return Tap(Key.I);
            yield return Tap(Key.F);
            // The ship does not lift off without it.
            Require(!trike.Riding && trike.RestorePark(park,parked),state+", trike back in the hold");
            Require(runs>10,$"{state}, trike stops at the plates in {runs} runs and gets up the ramp");
        }

        // A dry slope within a few kilometres that the ship can stand on.
        static IEnumerator LandOnSlope(float steepest)
        {
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius,x=0,z=0;
            float best=0;
            for(int i=0;i<6000;i++)
            {
                double a=i*2.399963,r=120+i*.8,e=east+r*System.Math.Cos(a),n=north+r*System.Math.Sin(a);
                if(!OceanWorld.TryLand(e,n,out _,out var up)) continue;
                float tilt=Vector3.Angle(up,Vector3.up);
                if(tilt<best || tilt>steepest) continue;
                (best,x,z)=(tilt,e,n);
            }
            Require(best>steepest*.6f,$"found a slope of {best:F1} degrees");
            game.transform.position=KestrelWalk.HelmExit;
            yield return TakeHelm();
            yield return Lift();
            // Let the landscape load and the legs extend before the short descent.
            OceanWorld.TryLand(x,z,out float deck,out var lean);
            game.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,deck+30,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            yield return null;
            if(!game.GearDown) yield return Tap(Key.L);
            yield return new WaitForSeconds(2.5f);
            game.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,deck+.35f,Vector3.zero);
            game.StopTurn(Quaternion.FromToRotation(Vector3.up,lean));
            Input(default,Key.C);
            for(int i=0;i<300 && game.Hovering;i++) yield return null;
            Input();
            for(int i=0;i<200 && !game.steps.CanOpen;i++) yield return null;
            Require(!game.Hovering && !game.Lost && game.damage.LegsIntact==4 && game.steps.CanOpen,"touch down on the slope");
            yield return Tap(Key.I);
            yield return LeaveHelm();
            Require(game.Feet!=null && Vector3.Angle(Up,Vector3.up)>steepest*.4f,$"stand on ground that leans {Vector3.Angle(Up,Vector3.up):F1} degrees");
        }

        // The struts give way with a pilot crouched under the lowest place that
        // still lets one in. The hull must push the suit out, not into itself.
        static IEnumerator SettleOn(int leg)
        {
            float y=LandingGear.Feet.Min(f=>f.y);
            Vector3 lowest=default;
            float room=float.PositiveInfinity;
            for(float z=-game.Hull.Size.z*.5f;z<0;z+=.25f)
            for(float x=-2;x<=2;x+=.5f)
            {
                if(!Soil(new(x,y,z),out var ground) || !Physics.Raycast(ground+Up*.3f,Up,out var plate,3) ||
                    Physics.CheckCapsule(ground+Up*.36f,ground+Up*.94f,.3f)) continue;
                if(plate.distance<room) { room=plate.distance; lowest=ground; }
            }
            Require(room<1.6f,$"room to crouch under the hull, {room+.3f:F2} m at {lowest:F1}");
            PutPilot(lowest);
            // Reset stands the suit up. The first push out of the hull runs
            // before the crouch key can lower it.
            game.Feet.Kneel(true);
            for(int i=0;i<20;i++) { Input(default,Key.LeftCtrl); yield return null; }
            Afoot("under the hull");
            typeof(HullDamage).GetMethod("BreakLeg",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(game.damage,new object[]{leg,Vector3.up,false});
            for(int i=0;i<200;i++)
            {
                Input(default,Key.LeftCtrl);
                yield return null;
                if(i<60) continue;
                Afoot("under a falling hull");
            }
            using var drawn=new SolidSweep(Ship);
            var feet=game.transform.position;
            float depth=drawn.Reach(feet,game.transform.up,Body.height);
            Require(depth<SolidSweep.Deepest && !game.Lost,$"leg {leg} gives way over a crouched pilot, who ends {Vector3.Distance(feet,lowest):F1} m away and {depth:F2} m from a plate");
        }
    }
}
