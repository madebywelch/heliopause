using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Local wind along the fan, positive toward the right. Existing deposits
    // stay on their straw when the wind changes. Times are specimen hours.
    internal struct FloraHoarbroom
    {
        public float Left, Right, Leaves;
        public float Ice => Left+Right;

        public void Advance(float hours,float localHour,float celsius,float fog,float wind)
        {
            if(celsius>0)
            {
                float remaining=Max(0,Ice-hours*celsius*.25f);
                float fraction=Ice>0?remaining/Ice:0;
                Left*=fraction;
                Right*=fraction;
            }
            else if(celsius<0 && wind!=0)
            {
                // Four hours of dense freezing fog in a steady breeze fills the fan.
                float gain=Min(1-Ice,hours*.25f*Clamp01(fog)*Clamp01(Abs(wind)/5));
                if(wind>0) Left+=gain;
                else Right+=gain;
            }
            float light=InverseLerp(6,7,localHour)*InverseLerp(12,11,localHour);
            float safe=InverseLerp(1,4,celsius)*InverseLerp(31,26,celsius);
            Leaves=Min(safe,MoveTowards(Leaves,light*safe,hours*6));
        }

        public float Brush()
        {
            float load=Ice;
            Left=Right=0;
            return load;
        }
    }
}
