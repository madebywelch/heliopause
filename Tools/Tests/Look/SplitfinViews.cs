using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-splitfin")]
        static IEnumerator VesperSplitfin(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            HideShip(true);
            game.enabled=false;
            game.SelectTerrain(4);
            int kind=Array.FindIndex(FloraGeometry.Trees,t=>t.Name=="Splitfin");
            for(int pop=0;pop<FloraLineage.Populations;pop++)
            for(int lod=0;lod<3;lod++)
            {
                var line=FloraLineage.For(0,0,0,pop).AsTree(kind);
                var mesh=FloraGeometry.Build(line,lod);
                Log($"Splitfin variant {line.Variant} population {pop} lod {lod} triangles {mesh.GetIndexCount(0)/3}");
                UnityEngine.Object.Destroy(mesh);
            }

            bool BankSite(double x,double z)
            {
                if(OceanWorld.Waterline(x,z)<=OpenOcean.Draft ||
                    !OceanWorld.TryLand(x,z,out float deck,out var normal)) return false;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                return FloraField.RiverBank(in bed) && bed.Suitable(0) && bed.Zone.Celsius>1 &&
                    bed.Moisture>=.54f && bed.Soil>=.32f && bed.Wooded>.2f;
            }

            var field=game.weather.GetComponent<FloraField>();
            for(int attempt=0;attempt<6;attempt++)
            {
                yield return Settle(492+attempt,BankSite,0,6,(x,z)=>{});
                for(int frame=0;frame<90;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(false);
                    yield return Frames(1);
                }
                field.Refresh(true);
                var facing=new Dictionary<Vector3,Vector3>();
                var wood=field.Portraits(0,Vector3.zero,240,facing);
                var fans=wood.Where(t=>t.name=="Splitfin").OrderByDescending(t=>t.tall).ToArray();
                Log($"Vesper terrain {ReliefMap.Revision}, mature trees {wood.Count}, Splitfins {fans.Length}");
                var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,Vector3.up).normalized;
                // See the fan broadside from dry ground with a clear line to the fork.
                float best=float.NegativeInfinity;
                Vector3 eye=default,target=default;
                foreach(var tree in fans.Take(24))
                for(int i=0;i<16;i++)
                {
                    var way=Quaternion.AngleAxis(i*22.5f,Vector3.up)*sun;
                    float distance=Mathf.Max(10,tree.tall*1.65f);
                    var at=tree.at+distance*way;
                    double x=game.Latitude*OceanWorld.Radius+at.x,z=game.SurfaceAngle*OceanWorld.Radius+at.z;
                    if(!Bare(x,z,out float floor)) continue;
                    at.y=floor+1.7f-game.Local.Position.y;
                    float room=8;
                    foreach(var other in wood)
                    {
                        if(other.at==tree.at) continue;
                        var delta=other.at-tree.at;
                        room=Mathf.Min(room,(delta-way*Mathf.Clamp(Vector3.Dot(delta,way),0,distance)).magnitude);
                    }
                    float score=room+8*Mathf.Abs(Vector3.Dot(way,facing[tree.at]))+3*Vector3.Dot(way,sun)
                        +.4f*tree.tall-Mathf.Abs(at.y-tree.at.y-1.7f);
                    if(score<=best) continue;
                    best=score;
                    eye=at;
                    target=tree.at+Vector3.up*(tree.tall*.5f);
                }
                if(float.IsNegativeInfinity(best)) continue;
                double e=game.Latitude*OceanWorld.Radius+eye.x,n=game.SurfaceAngle*OceanWorld.Radius+eye.z;
                float y=game.Local.Position.y+eye.y;
                Log($"Splitfin bank eye {e:F1},{n:F1} height {y:F1} aim {target-eye}");
                game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,y,Vector3.zero);
                for(int frame=0;frame<150;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    yield return Frames(1);
                }
                var inv=Quaternion.Inverse(game.Rotation);
                var camera=Place(e,n,y);
                yield return Still("splitfin-bank",camera,camera+inv*(target-eye),inv*Vector3.up,48);
                HideShip(false);
                game.enabled=true;
                yield break;
            }
            throw new InvalidOperationException("No mature Splitfin on the surveyed river banks.");
        }
    }
}
