using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The drawings of the newer ships keep their big surfaces quiet. Their paint is newer than that of the ships
    // that carry freight.
    static class QuietPaint
    {
        // Chips is the one finish whose edges show bare metal.
        internal static void Apply(IReadOnlyList<KestrelModel.Part> parts,string chips)
        {
            foreach(var part in parts)
            {
                var paint=part.Renderer.sharedMaterial;
                if(!paint.HasFloat("_Relief")) continue;
                bool outside=HullFinish.Site(part.Material) is HullFinish.Place.Gear or HullFinish.Place.Drive;
                if(paint.GetFloat("_Metallic")>.5f)
                {
                    paint.SetFloat("_Relief",paint.GetFloat("_Grain")==0 ? .012f : .045f);
                    paint.SetFloat("_Soil",outside ? .2f : .1f);
                    // A room has no sky for bare metal to mirror. Without some body of its own it is a black hole.
                    if(!outside) paint.SetFloat("_Metallic",.55f);
                }
                if(!part.Material.EndsWith("Enamel",StringComparison.OrdinalIgnoreCase)) continue;
                // Orange peel shows as leather under a lamp two metres away.
                paint.SetFloat("_Relief",.004f);
                paint.SetFloat("_Wear",part.Material==chips ? .05f : 0);
                paint.SetFloat("_Soil",outside ? .5f : .12f);
                // Boots scuff the floor. On a dark cupboard the same scuffs are pale smears.
                if(!outside) paint.SetFloat("_Deck",0);
            }
        }
    }
}
