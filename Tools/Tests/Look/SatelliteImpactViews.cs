using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using math=Unity.Mathematics.math;

namespace Heliopause
{
    public static partial class LookViews
    {
        static void CheckSatellitePass()
        {
            // In 20 ms the case crosses the entire ship with both ends clear.
            const float speed=3000, kg=20000;
            var ship=new Orbit(0,0,0);
            var start=ship.RelativePosition;
            double since=ship.Epoch;
            var release=ship.Preview();
            release.Separate(new Vector3(0,1,30));
            release.Thrust(Vector3.back*speed);
            var target=new Satellite(1,0,release,Vector3.back,true);
            release.Separate(Vector3.right*40);
            var miss=new Satellite(2,0,release,Vector3.back,true);
            ship.Advance(.02);
            var before=ship.RelativeVelocity;
            if(miss.Sweep(ship,start,since,Quaternion.identity,kg,out _,out _) || miss.Spin!=0 ||
                miss.Path.Epoch!=since || math.distance(ship.RelativeVelocity,before)>0)
                throw new Exception("A clear pass changed an orbit");
            if(!target.Sweep(ship,start,since,Quaternion.identity,kg,out _,out var recoil))
                throw new Exception("Missed the crossing between steps");
            var free=release.Preview();
            free.Separate(Vector3.left*40);
            free.Advance(target.Path.Epoch-since);
            var kick=target.Path.RelativeVelocity-free.RelativeVelocity;
            double expected=1.3*speed*kg/(kg+20);
            if(Math.Abs(kick.z-expected)>.01 || math.length(20*kick+kg*(ship.RelativeVelocity-before))>.01 ||
                Math.Abs(recoil.z+expected*20/kg)>.001 || target.Spin<=0 || !target.BrokenLeaf)
                throw new Exception($"Bad satellite impulse {kick} or recoil {recoil}");
            var state=JsonUtility.FromJson<SatelliteRecord>(JsonUtility.ToJson(target.Capture()));
            var saved=new Satellite(state);
            saved.Advance(saved.Path.Epoch+2,2);
            if(!state.Valid || !saved.BrokenLeaf || saved.Spin!=target.Spin || saved.SpinStart!=target.SpinStart ||
                saved.Charge>=target.Charge) throw new Exception("Lost satellite damage, spin or drain on reload");
            Log($"satellite crossing {speed} m/s, kick {kick.z:F3}, recoil {recoil.z:F3}, saved {saved.Spin} deg/s");
        }

        [LookView("satellite-impact")]
        static IEnumerator SatelliteImpact(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Kestrel) throw new Exception("Select Kestrel");
            CheckSatellitePass();
            game.GetComponent<Instruments>().enabled=false;
            Call(game,"SetStation",Expedition.Station.Helm);
            Set("Exterior",true);
            var sun=Sunlight(0);
            Fly(new Orbit(Math.Atan2(sun.z,sun.y)+1.05,.15,0));
            game.StopTurn(Quaternion.Euler(0,60,0));
            yield return Frames(45);
            game.enabled=false;
            Time.timeScale=0;
            var ship=game.Path;
            var release=ship.Preview();
            release.Separate(game.Rotation*new Vector3(.55f,1,21.72f));
            release.Thrust(game.Rotation*Vector3.back*9);
            var relay=new Satellite(1,0,release,ship.PlanetFrame(game.Rotation*new Vector3(.85f,.4f,-.34f)),true);
            void Frame()
            {
                relay.Draw(game);
                var at=Quaternion.Inverse(game.Rotation)*ship.Local(relay.PositionNow-ship.RelativePosition);
                var eye=new Vector3(5.2f,3.2f,at.z-2.7f);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(at-eye-Vector3.forward*.54f));
                game.eyes.fieldOfView=36;
            }
            Frame();
            yield return Frames(40);
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            int hits=0;
            bool film=Environment.GetEnvironmentVariable("HELIOPAUSE_IMPACT_FILM")=="1";
            for(int i=0;i<96;i++)
            {
                var start=ship.RelativePosition;
                double since=ship.Epoch;
                ship.Advance(1d/24);
                BinarySystem.Reset(ship.Epoch);
                if(relay.Sweep(ship,start,since,game.Rotation,game.Mass.Kilograms,out _,out _))
                {
                    hits++;
                    Log($"satellite hit frame {i}, spin {relay.Spin:F1}");
                }
                relay.Advance(ship.Epoch,2);
                Frame();
                yield return Frames(1);
                if(film) Save($"pass-{i:000}");
                else if(i==15 || i==95) Save(i==15?"approach":"satellite-impact");
            }
            if(hits!=1 || !relay.BrokenLeaf) throw new Exception($"Expected one hard impact, saw {hits}");
            relay.Hide();
            Time.timeScale=1;
            game.enabled=true;
        }
    }
}
