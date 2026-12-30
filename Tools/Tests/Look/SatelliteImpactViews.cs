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
            // Just touching the bow, then the same speed with only one leaf in the way.
            foreach(float x in new[]{0f,1.42f,-1.42f})
            {
                var tug=new Orbit(0,0,0);
                var origin=tug.RelativePosition;
                var orbit=tug.Preview();
                orbit.Separate(new Vector3(x,1,x==0?12.721f:12.83f));
                var body=new Satellite(1,0,orbit,Vector3.back,true);
                tug.Thrust(Vector3.forward*.5f);
                tug.Advance(.9);
                if(!body.Sweep(tug,origin,
                    orbit.Epoch,Quaternion.identity,20000,out _,out _) ||
                    body.BrokenLeaf!=(x>0) || body.BrokenRight!=(x<0) || (body.Spin>0)!=(x!=0))
                    throw new Exception($"Wrong contact at {x}, spin {body.Spin}, leaves {body.BrokenLeaf}/{body.BrokenRight}");
                orbit.Advance(body.Path.Epoch-orbit.Epoch);
                double delta=math.distance(orbit.RelativeVelocity,body.Path.RelativeVelocity);
                if(Math.Abs(delta-.64935)>.005) throw new Exception($"Bad nudge {delta}");
                Log($"nudge at {x}, delta {delta:F3}, spin {body.Spin:F2}");
            }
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
                Math.Abs(recoil.z+expected*20/kg)>.001 || target.Spin>1 || !target.BrokenLeaf)
                throw new Exception($"Bad satellite impulse {kick} or recoil {recoil}");
            var state=JsonUtility.FromJson<SatelliteRecord>(JsonUtility.ToJson(target.Capture()));
            var saved=new Satellite(state);
            double impact=target.Path.Epoch;
            saved.Advance(impact+2,2);
            target.Advance(impact+2,2);
            if(!state.Valid || !saved.BrokenLeaf || saved.Spin!=target.Spin || saved.SpinStart!=target.SpinStart ||
                saved.Path.Epoch<=impact || !saved.Capture().Equals(target.Capture())) throw new Exception("Lost satellite damage, spin or orbit on reload");
            Log($"satellite crossing {speed} m/s, kick {kick.z:F3}, recoil {recoil.z:F3}, saved {saved.Spin} deg/s");
        }

        [LookView("satellite-impact")]
        static IEnumerator SatelliteImpact(Vector3 spot,Vector3 light)
        {
            if(game.Hull!=ShipType.Kestrel) throw new Exception("Select Kestrel");
            CheckSatellitePass();
            var hud=game.GetComponent<Instruments>();
            hud.enabled=false;
            Call(game,"SetStation",Expedition.Station.Helm);
            Set("Exterior",false);
            var sun=Sunlight(0);
            double angle=Math.Atan2(sun.z,sun.y)+1.05;
            bool film=Environment.GetEnvironmentVariable("HELIOPAUSE_IMPACT_FILM")=="1";
            foreach(bool escape in new[]{true,false})
            {
                string label=escape?"out":"down";
                var turn=Quaternion.Euler(0,escape?0:180,0);
                Fly(new Orbit(angle,0,0));
                game.StopTurn(turn);
                yield return Frames(60);
                game.enabled=false;
                Time.timeScale=0;
                var helm=game.eyes.transform.position;
                Log($"helm {helm}");
                float speed=escape?620:30;
                var ship=new Orbit(angle,0,0);
                Fly(ship);
                game.StopTurn(turn);
                var release=ship.Preview();
                release.Separate(turn*new Vector3(.34f,1.72f,30));
                ship.Thrust(turn*Vector3.forward*speed);
                var relay=new Satellite(1,0,release,ship.PlanetFrame(turn*Vector3.back),true);
                game.Satellites.Add(relay);
                var eye=new Vector3(6,3.6f,9);
                var focus=new Vector3(.34f,1.72f,15);
                int hits=0;
                for(int i=0;i<48;i++)
                {
                    var start=ship.RelativePosition;
                    double since=ship.Epoch;
                    double dt=i<18?1/speed:i<35?1.6/speed:escape?.015:.05;
                    ship.Advance(dt);
                    BinarySystem.Reset(ship.Epoch);
                    if(relay.Sweep(ship,start,since,turn,game.Mass.Kilograms,out _,out var recoil))
                    {
                        hits++;
                        Log($"{label} hit frame {i}, spin {relay.Spin:F2}, ship recoil {recoil.magnitude:F3}, satellite speed {relay.Path.Speed:F2}");
                    }
                    relay.Advance(ship.Epoch,2);
                    relay.Draw(game);
                    if(!film && i!=17) continue;
                    foreach(bool outside in new[]{false,true})
                    {
                        var at=outside?eye:helm;
                        game.eyes.transform.SetPositionAndRotation(at,Quaternion.LookRotation(focus-at));
                        game.eyes.fieldOfView=outside?46:64;
                        if(i==0)
                        {
                            yield return Frames(10);
                            while(ShaderUtil.anythingCompiling) yield return Frames(1);
                        }
                        yield return Frames(2);
                        Save($"{label}-{(outside?"side":"helm")}-{i:000}");
                    }
                }
                if(hits!=1 || relay.BrokenLeaf!=escape || relay.BrokenRight) throw new Exception($"Unexpected {label} strike, {hits} hits");
                game.eyes.transform.SetPositionAndRotation(helm,Quaternion.identity);
                hud.enabled=true;
                game.Map.Show(game);
                ((StarPlot)Get(game.Map,"plot")).Focus(0,Math.PI*.5,angle);
                yield return Frames(24);
                Save(label+"-map");
                game.Map.Close();
                hud.enabled=false;
                var departure=relay.Capture();
                double hit=relay.Path.Epoch;
                while(!relay.Lost && relay.Path.World==0 && relay.Path.Epoch-hit<180000)
                    relay.Advance(relay.Path.Epoch+60,60);
                Log($"{label} after {relay.Path.Epoch-hit:F0} s world {relay.Path.World}, altitude {relay.Path.Altitude:F1}, lost {relay.Lost}");
                if(escape)
                {
                    var state=JsonUtility.FromJson<SatelliteRecord>(JsonUtility.ToJson(relay.Capture()));
                    var saved=new Satellite(state);
                    saved.Advance(state.Epoch+10,10);
                    if(!state.Valid || state.World==0 || saved.Lost || saved.Path.Epoch<=state.Epoch ||
                        math.distance(saved.Path.RelativePosition,state.Position)<1) throw new Exception("Escape did not survive reload");
                }
                else if(!relay.Lost || relay.Path.World!=0 || relay.Path.Altitude>Squall.TopFor(0))
                    throw new Exception("Missed the atmosphere");
                if(!escape)
                {
                    // A second ship coasts alongside for the final seconds.
                    var falling=new Satellite(departure);
                    falling.Advance(relay.Path.Epoch-2.9,10000);
                    var escort=falling.Path.Preview();
                    escort.Separate(new Vector3(-24,4,0));
                    Fly(escort);
                    game.StopTurn(Quaternion.identity);
                    game.eyes.transform.SetPositionAndRotation(new Vector3(15,0,-2),
                        Quaternion.LookRotation(new Vector3(9,-4,0)));
                    game.eyes.fieldOfView=32;
                    relay.Hide();
                    for(int i=0;i<84;i++)
                    {
                        escort.Advance(1d/24);
                        BinarySystem.Reset(escort.Epoch);
                        falling.Advance(escort.Epoch,2);
                        falling.Draw(game);
                        if(!film && i!=62) continue;
                        yield return Frames(2);
                        Save($"entry-{i:000}");
                    }
                    if(!falling.Lost) throw new Exception("Entry replay survived");
                    falling.Hide();
                }
                relay.Hide();
                game.Satellites.Remove(relay);
                Time.timeScale=1;
                game.enabled=true;
            }
        }
    }
}
