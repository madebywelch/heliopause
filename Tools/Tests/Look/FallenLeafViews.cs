using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // What lies under three kinds of tree, from standing height with the
        // crowns out of the picture, on level ground and on a slope. Ends with
        // a dig through one handful.
        [LookView("fallen-leaves")]
        static IEnumerator FallenLeaves(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            HideShip(true);
            var field=game.weather.GetComponent<FloraField>();
            (double e,double n,float y) last=default;
            var missing=new List<string>();
            foreach(bool slope in new[]{true,false})
            {
                // Every stop serves all kinds still wanted, as the way there is slow.
                var wanted=new List<string>{"Needlekeep","Skirtleaf",FloraField.WillowFronds};
                for(int attempt=0;attempt<9 && wanted.Count>0;attempt++)
                {
                    var kind=FloraGeometry.Trees.FirstOrDefault(t=>t.Name==wanted[attempt%wanted.Count]);
                    bool Site(double x,double z)
                    {
                        if(!OceanWorld.TryLand(x,z,out float deck,out var normal)) return false;
                        var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                        return bed.Suitable(0) && bed.Wooded>.28f && bed.Zone.Celsius>3 &&
                            (slope ? normal.y is >.966f and <.985f : normal.y>.992f) &&
                            (kind==null || kind.Suits(in bed,grassyGap:true,wetGap:true));
                    }
                    yield return Settle(311+attempt,Site,0,6,(x,z)=>{});
                    for(int frame=0;frame<120;frame++)
                    {
                        game.weather.Simulate(game,1f/60);
                        field.Refresh(true);
                        yield return Frames(1);
                    }
                    var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
                    var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,Vector3.up).normalized;
                    var brush=field.Portraits(1,Vector3.zero,45).Concat(field.Portraits(0,Vector3.zero,45)).ToArray();
                    foreach(string name in wanted.ToArray())
                    {
                        var sites=field.FallenLeaves(name);
                        Log($"{name} slope={slope} attempt {attempt}: {sites.Count} handfuls in the open");
                        bool found=false;
                        foreach(var p in sites.Take(60))
                        {
                            float tilt=Grade(p.e,p.n);
                            if(slope ? tilt<8 : tilt>7) continue;
                            for(int k=0;k<12 && !found;k++)
                            {
                                var way=Quaternion.AngleAxis(30*((k+1)/2)*(k%2==0?1:-1),Vector3.up)*sun;
                                double x=p.e+1.35*way.x,z=p.n+1.35*way.z;
                                if(!Bare(x,z,out float floor) || Mathf.Abs(floor-p.y)>.5f || field.UnderLowCrown(x,z,.3f)) continue;
                                var middle=new Vector3((float)(p.e-game.Latitude*OceanWorld.Radius),0,
                                    (float)(p.n-game.SurfaceAngle*OceanWorld.Radius))+way*.7f;
                                if(brush.Any(b=>Vector3.ProjectOnPlane(b.at-middle,Vector3.up).sqrMagnitude<.8f)) continue;
                                Log($"{name} slope={slope} at {p.e:F1},{p.n:F1} grade {tilt:F1} score {p.score:F1}");
                                // The plants around a new eye point settle over a few frames.
                                var eye=Place(x,z,floor+1.7f);
                                var rest=game.eyes.transform.localPosition;
                                game.eyes.transform.position=eye;
                                for(int frame=0;frame<60;frame++) { field.Refresh(true); yield return Frames(1); }
                                yield return Still($"{name.ToLowerInvariant().Replace(' ','-')}-{(slope?"slope":"level")}",eye,Place(p.e,p.n,p.y),up,58);
                                game.eyes.transform.localPosition=rest;
                                last=(p.e,p.n,p.y);
                                found=true;
                            }
                            if(found) break;
                        }
                        if(found) wanted.Remove(name);
                    }
                }
                missing.AddRange(wanted.Select(name=>$"{name} slope={slope}"));
            }

            Log($"litter {field.LitterCost()}");
            var saved=GroundLog.Capture();
            try
            {
                var before=field.ScrapsNear(last.e,last.n,8);
                var cut=new GroundChange(GroundKind.Dig,last.e,last.y,last.n,default(float3),.35f,(uint)game.EcologyTime);
                if(!GroundLedger.Submit(cut)) throw new InvalidOperationException("The dig was refused.");
                for(int frame=0;frame<900 && !GroundLedger.Disturbed(last.e,last.n);frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    yield return Frames(1);
                }
                // The notice to the plants follows the survey once the ground is shown.
                for(int frame=0;frame<180;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(true);
                    yield return Frames(1);
                }
                var after=field.ScrapsNear(last.e,last.n,8);
                int gone=before.Keys.Count(k=>!after.ContainsKey(k)),strange=after.Keys.Count(k=>!before.ContainsKey(k));
                int changed=after.Count(a=>before.TryGetValue(a.Key,out var b) && (b.scale!=a.Value.scale || b.mesh!=a.Value.mesh));
                double far=before.Keys.Where(k=>!after.ContainsKey(k)).Select(k=>math.length(new double2(k.e-last.e,k.n-last.n))).DefaultIfEmpty().Max();
                Log($"dig took {gone} of {before.Count} scraps, the farthest at {far:F2} m, {strange} new, {changed} changed, litter {field.LitterCost()}");
                if(after.ContainsKey((last.e,last.n))) throw new InvalidOperationException("The dug handful still lies there.");
                if(strange+changed>0 || far>3) throw new InvalidOperationException("The dig shuffled its neighbours.");
            }
            finally { GroundLog.Restore(saved); }
            HideShip(false);
            game.enabled=true;
            // Last, so that the pictures and the dig come home all the same.
            if(missing.Count>0) throw new InvalidOperationException($"No clear view of litter: {string.Join(", ",missing)}.");
        }
    }
}
