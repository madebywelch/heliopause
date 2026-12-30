using System;
using UnityEngine;
namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal void FreshRange()
        {
            occupied=0;
            foreach(var layer in layers)
            foreach(var patch in layer.patches)
            for(int i=0;i<patch.count;i++) patch.plants[i].remaining=1;
        }

        internal double Replacement(in Forage.Root root,float seconds)
        {
            var patch=layers[root.kind].At(root.x,root.z);
            ref var plant=ref patch.plants[root.index];
            double fraction=seconds*(1-Stubble)/(3+.68f*plant.ecology.Forage);
            double days=fraction*(root.kind==2?40*Raintripe.Year:SolarSystem.DayOf(2))/(.55+.8*plant.ecology.Regrowth)/86400;
            return DungPat.Eaten(FaunaKinds.Lowmane,seconds)/days;
        }
    }
}
