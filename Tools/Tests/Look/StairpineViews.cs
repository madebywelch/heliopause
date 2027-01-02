using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The middle and far meshes change places at 86 to 110 m. One wild tree of each
        // population, side on and from below, as stills on both sides and as a walk
        // out of 120 m to 80 m and back.
        static IEnumerator StairpineShelves(FloraField field)
        {
            int kind=Array.FindIndex(FloraGeometry.Trees,t=>t.Name=="Stairpine");
            for(int pop=0;pop<FloraLineage.Populations;pop++)
                for(int lod=1;lod<3;lod++)
                {
                    var mesh=FloraGeometry.Build(FloraLineage.For(0,0,0,pop).AsTree(kind),lod);
                    Log($"Stairpine population {pop} mesh {lod}: {mesh.triangles.Length/3} triangles, {mesh.vertexCount} vertices");
                    UnityEngine.Object.Destroy(mesh);
                }
            field.Refresh(true);
            var inv=Quaternion.Inverse(game.Rotation);
            var up=inv*Vector3.up;
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            float deck=game.Local.Position.y;
            var wood=field.Portraits(0,Vector3.zero,270);
            var eyes=game.eyes;
            for(int pop=0;pop<FloraLineage.Populations;pop++)
            {
                var found=(score:float.NegativeInfinity,tree:default((Vector3 at,float tall,string name)),way:Vector3.forward,rise:0f);
                foreach(var tree in wood.Where(t=>t.name=="Stairpine" && new Vector2(t.at.x,t.at.z).magnitude<110 && field.PopulationAt(t.at)==pop))
                    for(int k=0;k<24;k++)
                    {
                        var d=Quaternion.AngleAxis(15*k,Vector3.up)*Vector3.forward;
                        float middle=tree.at.y+.5f*tree.tall,rise=16;
                        // The steepest look up that stays above the ground on the whole way.
                        for(int range=20;range<=120 && rise>=0;range+=10)
                            rise=Bare(east+tree.at.x+range*d.x,north+tree.at.z+range*d.z,out float floor)
                                ? Mathf.Min(rise,Mathf.Atan((middle-(floor-deck)-1.7f)/range)*Mathf.Rad2Deg) : -1;
                        if(rise<4) continue;
                        float clear=12;
                        foreach(var other in wood)
                        {
                            var offset=other.at-tree.at;
                            float along=offset.x*d.x+offset.z*d.z;
                            if(along<4 || along>122 || other.at.y+other.tall<middle-along*Mathf.Tan(rise*Mathf.Deg2Rad)-2) continue;
                            float aside=Mathf.Abs(offset.x*d.z-offset.z*d.x);
                            clear=Mathf.Min(clear,aside-5-7*Mathf.Max(0,1-along/120));
                        }
                        float score=clear+.5f*rise;
                        if(score>found.score) found=(score,tree,d,rise);
                    }
                if(float.IsNegativeInfinity(found.score))
                {
                    Log($"No open line to a Stairpine of population {pop}");
                    continue;
                }
                var (_,pine,way,slope)=found;
                Log($"Stairpine population {pop} at {east+pine.at.x:F1},{north+pine.at.z:F1}, height {pine.tall:F1} m, way {way}, from below {slope:F1} degrees, score {found.score:F1}");
                var heart=Place(east+pine.at.x,north+pine.at.z,deck+pine.at.y+.5f*pine.tall);
                foreach(var (leg,pitch) in new[]{("side",0f),("below",slope)})
                {
                    float a=pitch*Mathf.Deg2Rad;
                    var back=inv*(way*Mathf.Cos(a)+Vector3.down*Mathf.Sin(a));
                    string label=$"stairpine-{(pop==0 ? "a" : "b")}-{leg}";
                    // The same size in both stills, so only the mesh differs.
                    foreach(int range in new[]{82,114})
                        yield return Still($"{label}-{range}m",heart+back*range,heart,up,2*Mathf.Rad2Deg*Mathf.Atan(.62f*pine.tall/range));
                    var home=(eyes.transform.localPosition,eyes.transform.localRotation,eyes.fieldOfView);
                    eyes.fieldOfView=24;
                    using(var film=File.Create(Path.Combine(Folder,label+".mjpeg")))
                        for(int frame=-12;frame<=80;frame++)
                        {
                            var eye=heart+back*(80+Mathf.Abs(40-Mathf.Max(0,frame)));
                            eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(heart-eye,up));
                            yield return Frames(1);
                            if(frame>=0) film.Write(Jpeg());
                        }
                    (eyes.transform.localPosition,eyes.transform.localRotation,eyes.fieldOfView)=home;
                }
            }
        }
    }
}
