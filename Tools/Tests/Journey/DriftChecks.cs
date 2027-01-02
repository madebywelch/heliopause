#if UNITY_EDITOR
using UnityEngine;
using Unity.Mathematics;
namespace Heliopause
{
    public static partial class JourneyPlayChecks
    {
        static void MeasureDrift(Expedition game)
        {
            var walk=game.Walk;
            game.Local.Exit();
            CheckExits(game,null);
            Set(game,"Cruising",false);
            foreach(string run in new[]{"step","rest","edge","powered","turn","slow"})
            {
                Orbiting(game);
                var path=game.Path;
                if(run=="edge")
                {
                    path.Separate(Vector3.up*(Squall.AtmosphereTop+10-(float)path.Altitude));
                    path.CaptureCourse(path.Heading);
                }
                if(run=="slow") path.Thrust(Vector3.back*200);
                bool power=run is "powered" or "turn" or "slow";
                typeof(Expedition).GetProperty("EngineOn").SetValue(game,power);
                Set(game,"EngineSpool",power?1f:0f);
                Set(game,"ThrustCut",false);
                Field(game,"minding",false);
                Doors(game,true,false);
                Ashore(game,AtHatch);
                game.Atmosphere.Reset(0,0);
                Live(game,5,game.Hull.Side.Out,until:()=>walk.Floating);
                Debug.Log($"DRIFT {run} door {game.transform.position:F3} {walk.State} {walk.Velocity:F3} height {game.Altitude} safe {game.Path.OrbitSafe}");
                Require(walk.Floating && walk.Holds(Lifeline.Rail.Hatch),run+" left through the hatch on the line");
                if(run=="rest") walk.Shove(Vector3.zero);
                if(run=="turn") { Field(game,"turnRate",new Vector2(20,0)); Set(game,"Leveling",true); }
                var start=walk.Position;
                float far=0,peak=0;
                const float dt=1f/30;
                for(int i=1;i<=18000;i++)
                {
                    Call(game,"Flight",null,dt);
                    walk.Tick(dt);
                    float gap=(walk.Position-start).magnitude;
                    far=Mathf.Max(far,gap);
                    peak=Mathf.Max(peak,walk.Load);
                    if(i is 1 or 30 or 300 or 1800 or 9000 or 18000 || !walk.Floating)
                        Debug.Log($"DRIFT {run} {i*dt:F2}s gap {gap:F4} max {far:F4} speed {walk.Velocity.magnitude:F5} line {walk.Line.Way:F2} N {walk.Load:F2} peak {peak:F2} mind {game.Minding} {walk.State} at {walk.Position:F2}");
                    if(i==1800)
                        Require(far<1 && peak<1,run+" stays within one metre for a minute on a slack line");

                    if(!walk.Floating) break;
                }
                Require(walk.Floating && walk.Holds(Lifeline.Rail.Hatch),run+" still on the line at ten minutes");
            }
            // Optional flight snapshot, supplied privately to the editor run.
            string snapshot=System.Environment.GetEnvironmentVariable("HELIOPAUSE_DRIFT_RECORD");
            if(!string.IsNullOrEmpty(snapshot))
            {
                var saved=JsonUtility.FromJson<JourneyRecord>(snapshot);
                game.Stand(saved.Now);
                game.damage.Restore(saved);
                CheckExits(game,saved);
            }
        }

        static void CheckExits(Expedition game,JourneyRecord saved)
        {
            var walk=game.Walk;
            foreach(int km in new[]{80,120,300,0})
            foreach(bool cruise in new[]{false,true})
            {
                if(km==0 && saved==null) continue;
                Orbiting(game);
                if(km==0) game.Stand(saved.Now);
                var path=game.Path;
                if(km!=0)
                {
                    path.Separate(Vector3.up*(1000*km-(float)path.Altitude));
                    path.CaptureCourse(path.Heading);
                }
                string run=$"{(km==0?"save":km+"km")} {(saved==null?"clean":"leaks")} {(cruise?"cruise":"off")}";
                Set(game,"EngineOn",cruise);
                Set(game,"EngineSpool",cruise?1f:0f);
                Set(game,"ThrustCut",false);
                Set(game,"Holding",false);
                Set(game,"Cruising",cruise);
                if(cruise)
                {
                    if(km==0) Call(game,"SetCruise",saved.Now.CruiseDirection,saved.Now.Pace,saved.Now.CruiseBoost);
                    else Call(game,"SetCruise",Vector3.forward,(float)path.Speed,false);
                }
                Field(game,"minding",false);
                Doors(game,true,false);
                Ashore(game,km==0?saved.Now.Pilot.Feet:AtHatch);
                if(saved==null) game.Atmosphere.Reset(0,0);
                else game.RestoreAir(saved.Air);
                Live(game,5,game.Hull.Side.Out,until:()=>walk.Floating);
                Require(walk.Floating && walk.Holds(Lifeline.Rail.Hatch),run+" crossed the sill");
                var start=walk.Position;
                double kg=game.Mass.Kilograms;
                double mu=BinarySystem.Mu(path.World);
                (double energy,double3 angular) Pair()
                {
                    var r=path.RelativePosition;
                    var v=path.RelativeVelocity;
                    var suit=r+path.Inertial(game.Rotation*walk.Position);
                    var speed=v+path.Inertial(game.Rotation*walk.Velocity);
                    return (kg*(.5*math.lengthsq(v)-mu/math.length(r))+Spacewalk.Mass*(.5*math.lengthsq(speed)-mu/math.length(suit)),
                        kg*math.cross(r,v)+Spacewalk.Mass*math.cross(suit,speed));
                }
                var initial=Pair();
                double energy=0,angular=0;
                float peak=0,fast=0;
                const float dt=1f/30;
                for(int i=0;i<=1800;i++)
                {
                    if(i!=0)
                    {
                        Call(game,"Flight",null,dt);
                        walk.Tick(dt);
                    }
                    var now=Pair();
                    energy=math.max(energy,math.abs(now.energy/initial.energy-1));
                    angular=math.max(angular,math.length(now.angular-initial.angular)/math.length(initial.angular));
                    peak=Mathf.Max(peak,walk.Load);
                    fast=Mathf.Max(fast,walk.Velocity.magnitude);
                    if(i is 0 or 30 or 150 or 300 or 900 or 1800)
                        Debug.Log($"EXIT {run} {i/30}s gap {(walk.Position-start).magnitude:F4} line {walk.Line.Way:F3} speed {walk.Velocity.magnitude:F5} max {fast:F5} peakN {peak:F1} dE {energy:E2} dL {angular:E2} cruise {game.Cruising} holes {game.damage.Leaks.Count}");
                }
                Require(walk.Holds(Lifeline.Rail.Hatch) && game.Cruising==cruise,run+" stayed attached with drive unchanged");
                if(!cruise) Require(fast<.3f && energy<.01 && angular<.01,run+" free fall");
            }
        }
    }
}
#endif
