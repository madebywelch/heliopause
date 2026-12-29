using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Copied beside the field by render.sh, whose private rows hold every plant.
    public sealed partial class FloraField
    {
        internal void SilverDetail(int detail)
        {
            for(int age=0;age<silverFans.Length;age++)
            {
                if(silverFans[age]) Destroy(silverFans[age]);
                silverFans[age]=SilverFan(age,detail);
            }
        }

        // Grown, whole and standing by themselves, the clearest first.
        internal List<(Vector3 at,float tall,string name)> Portraits(int species,Vector3 near,float within)
        {
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            float height=game.Local.Position.y;
            var layer=layers[species];
            var all=new List<(Vector3 at,float tall,string name,float score)>();
            foreach(var patch in layer.patches)
                foreach(ref readonly var plant in patch.plants[..patch.count])
                {
                    if(plant.ecology.Stage!=FloraStage.Mature || plant.harm.Any || plant.buried || plant.remaining<.95f) continue;
                    var at=new Vector3((float)(patch.x*(double)layer.side+plant.root.x-east),plant.ground-height,
                        (float)(patch.z*(double)layer.side+plant.root.z-north));
                    float away=(at-near).magnitude;
                    if(away<=within) all.Add((at,plant.scale*Body(plant.line).Height,lines[plant.line].Name,plant.scale-away*.008f));
                }
            all.Sort((a,b)=>b.score.CompareTo(a.score));
            return all.ConvertAll(p=>(p.at,p.tall,p.name));
        }
    }
}
