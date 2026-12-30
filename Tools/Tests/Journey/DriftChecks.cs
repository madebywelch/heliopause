#if UNITY_EDITOR
using UnityEngine;
namespace Heliopause
{
    public static partial class JourneyPlayChecks
    {
        static void MeasureDrift(Expedition game)
        {
            var walk=game.Walk;
            game.Local.Exit();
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
                    if(i==1800 && run!="slow")
                        Require(far<1 && peak<1,run+" stays within one metre for a minute on a slack line");
                    if(i==30 && run=="slow") Require(walk.DrivePull,"the ship holding altitude explains the pull");
                    if(!walk.Floating) break;
                }
                Require(walk.Floating && walk.Holds(Lifeline.Rail.Hatch),run+" still on the line at ten minutes");
            }
        }
    }
}
#endif
