using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        // relief:oil-edge on Swift. Visit the nearest three seeps with a landing.
        [LookView("oil-edge")]
        static IEnumerator OilEdge(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            bool pictures=Environment.GetEnvironmentVariable("HELIOPAUSE_EDGE_CHECK")!="1";
            for(double d=0;d<SolarSystem.DayOf(0)*1.2;d+=300)
                if(SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,5,BinarySystem.Time+d).Direction.y>.36f)
                { BinarySystem.Advance(d); break; }
            Time.captureDeltaTime=1f/30;
            var beds=new List<Pool>();
            var drill=game.Drill;
            drill.Finder.Scan(new Place(0,game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,0),4500,drill.Store,beds);
            int count=0;
            foreach(var bed in beds)
            {
                if(!bed.Seep) continue;
                var mark=drill.Seep(0,bed.East,bed.North);
                int x=bed.East+(int)mark.x,z=bed.North+(int)mark.y;
                LandingSite site=default;
                for(int a=0;a<32 && !site.Valid;a++)
                {
                    int e=x+(int)Math.Round(22*Math.Cos(a*.7)),n=z+(int)Math.Round(22*Math.Sin(a*.7));
                    if(LandingSite.Fits(e,n,out var pad)) site=pad;
                }
                if(!site.Valid) continue;
                game.Local.Park(site);
                game.StopTurn(site.Pose);
                yield return Frames(150);
                var pack=game.Pack.Store;
                game.Pack.Reset();
                pack.Slots[0]=ItemStack.Of(Inventory.Tool.Canister);
                pack.Revision++;
                var centre=Local3(x,OceanWorld.Height(x,z),z);
                Place(centre+Vector3.back*5,0);
                yield return Frames(40);
                yield return Grip(Inventory.Tool.Canister);
                var hud=game.GetComponent<Instruments>();
                hud.enabled=true;
                game.Settings.hud=true;
                typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
                int wet=0,missed=0,retry=0;
                for(int i=0;i<16;i++)
                {
                    float yaw=72*(i%5)+retry*29;
                    var dir=Quaternion.Euler(0,yaw,0)*Vector3.back;
                    float r=i==0?0:i<=5?2.72f:i<=10?3.06f:3.65f;
                    var target=Ground(centre+dir*r);
                    Place(target+dir*.9f,yaw);
                    yield return Frames(8);
                    for(int j=0;j<6;j++) { Look(target); yield return Frames(1); }
                    var eye=game.eyes.transform;
                    if(!Physics.Raycast(eye.position,eye.forward,out var hit,2.5f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                        || !GroundBed.Terrain(hit.collider) || hit.collider.name=="Fractured basalt" || (hit.point-target).sqrMagnitude>.04f)
                    {
                        if(++retry>12) throw new InvalidOperationException("No clear stance for aim "+i);
                        i--;
                        continue;
                    }
                    retry=0;
                    var vent=Shader.GetGlobalVector("_OilSeep");
                    var p=game.Rotation*hit.point;
                    var q=new Vector2(p.x-vent.x,p.z-vent.y);
                    bool oil=Drilling.Film(q)<vent.z && (game.Rotation*hit.normal).y>.78f;
                    if(i==0 && (!oil || q.magnitude>.2f)) throw new InvalidOperationException("Missed mark "+q);
                    var before=pack.Slots[0].Charge;
                    Squeeze(MouseButton.Left); Press();
                    for(int j=0;j<40 && pack.Slots[0].Charge==before;j++) yield return Frames(1);
                    bool filled=pack.Slots[0].Charge>before;
                    Debug.Log($"LOOK seep {count} aim {i} at {q} wet {oil} filled {filled} prompt {game.Prompt}");
                    if(oil!=filled || !oil && game.Cutter.TreePrompt!="Aim further in")
                        throw new InvalidOperationException("Oil mismatch "+i);
                    if(oil) wet++;
                    if(oil && q.sqrMagnitude>vent.z*vent.z*.75f && ++missed==1 && count==0 && pictures)
                    {
                        yield return Frames(8);
                        Save("oil-edge-fill");
                    }
                    Squeeze(null); Press();
                    yield return Frames(4);
                    if(pictures && i==15 && count==0) Save("oil-edge-dry");
                }
                Debug.Log($"LOOK seep {bed.Key} wet {wet} dry {16-wet} formerly missed {missed}");
                if(++count==3) { Time.captureDeltaTime=0; yield break; }
            }
            throw new InvalidOperationException("Only "+count+" seeps");
        }
    }
}
