using UnityEngine;

namespace Heliopause
{
    // What the pilot carries on his back and in his hands, and what that does to him.
    // Heavy is slow and never forbidden. At base, up to sixty kilograms nobody feels anything,
    // at 240 he has half his pace, and even with everything on him he still creeps on.
    internal readonly struct Burden
    {
        internal const float Free=60, Half=180, Least=.04f;
        internal readonly float Kg;
        internal Burden(float kg) => Kg=kg;

        // Jump and climb always use the original allowance.
        internal float Pace => PaceAt(Free);
        internal float PaceAt(float allowance)
        {
            float over=Mathf.Max(0,Kg-allowance)/Half;
            return Mathf.Max(Least,1/(1+over*over));
        }
        // Every kilogram rises on each rung, even below the walking allowance.
        // At Half the extra mass doubles the time for a step.
        internal float Climb => Mathf.Clamp(Half/(Half+Kg),Least,Pace);

        // From nothing to all that a back can take.
        internal float Strain => 1-Pace;
    }

    public sealed partial class Expedition
    {
        internal float HandsKg => (Freight?.CarriedBy(FreightPeer)?.Kilograms??0)+(Cells?.Held!=null?FuelCell.Kilograms:0);
        internal Burden Load => new(Pack.Store.Kg+HandsKg);

        // Warn when the pack first shows less than 100%, once per heavy load.
        bool groaned;
        void Groan()
        {
            float pace=GroundPace();
            if(pace>=1) groaned=false;
            if(groaned || pace>=.995f || AtTitle || Seat!=Station.Walking) return;
            // Let the craft or pickup receipt finish. A window's answer vanishes on close.
            if(ScreenNow!=Surface.World || Answer.Length>0) return;
            groaned=true;
            Notify($"{Load.Kg:0} kg on you. You walk at {100*pace:0}% of your pace",4);
        }
    }
}
