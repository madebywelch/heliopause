using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A second set of Tuftlings that starts late on the same herd, as on the
    // machine of a guest. It must come out where the first one is.
    public sealed partial class FaunaField
    {
        readonly List<(TuftlingFlock own,TuftlingFlock late)> witnesses=new();

        internal void LateTuftlings()
        {
            foreach(var (herd,flock) in tuftlings) witnesses.Add((flock,new TuftlingFlock(herd,game)));
        }

        // Ticks the late ones and answers how far the worst of them is from its twin.
        internal float LateGap(float dt)
        {
            float worst=0;
            foreach(var (own,late) in witnesses)
            {
                late.Tick(this,LifeClock.Now,dt,false);
                worst=Mathf.Max(worst,own.Apart(late));
            }
            return worst;
        }

        sealed partial class TuftlingFlock
        {
            internal float Apart(TuftlingFlock other)
            {
                float worst=0;
                for(int i=0;i<birds.Length;i++)
                    worst=Mathf.Max(worst,Mathf.Sqrt(DistanceSq(birds[i].east-other.birds[i].east,birds[i].north-other.birds[i].north)));
                return worst;
            }
        }
    }
}
