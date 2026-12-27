using UnityEngine;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        // A lead animal can see a new patch beyond muzzle search distance.
        // Do not reserve a plant until someone can actually approach it.
        internal bool TryPasture(int index,out Vector2 direction)
        {
            ref readonly var a=ref animals[index];
            direction=default;
            if(!flora || !flora.Foraging || !flora.FindFood(in a.pose,a.ground,a.slope,
                double.PositiveInfinity,0,out var target,wideSearch:true)) return false;
            direction=target.Offset(in a.pose);
            return true;
        }
    }

    public sealed partial class FloraField
    {
        // Do plants stand in full here? Farther out there is only turf to crop.
        internal bool Resident(double e,double n)
        {
            if(!Foraging) return false;
            float range=layers[3].far*.92f;
            double x=e-browseX,z=n-browseZ;
            return x*x+z*z<range*range;
        }
    }
}
