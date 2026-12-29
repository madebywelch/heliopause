using System;
using Unity.Scripting.LifecycleManagement;

namespace Heliopause
{
    // What the ground carries. Whoever lives in it knows of a step or a spade long
    // before he sees anything. The callers say where and how far it can be felt,
    // and everything that hides reads the list with a counter of its own.
    [AutoStaticsCleanup]
    internal static partial class Tremor
    {
        internal struct Beat
        {
            public int World;
            public double East,North,Time;
            public float Reach; // Metres from the middle
            public bool Digging;
        }
        const int Kept=64;
        static readonly Beat[] beats=new Beat[Kept];
        static int count;

        internal const float Step=3.4f, Run=6;

        internal static void Feel(double east,double north,float reach,bool digging=false)
        {
            if(!(reach>0) || !float.IsFinite(reach)) return;
            beats[count++%Kept]=new Beat{World=OceanWorld.World,East=east,North=north,Time=BinarySystem.Time,Reach=reach,Digging=digging};
        }

        // The next one that this reader has not had. A reader that was away for long misses the oldest.
        internal static bool Next(ref int seen,out Beat beat)
        {
            if(seen>count) seen=count;
            seen=Math.Max(seen,count-Kept);
            while(seen<count)
            {
                beat=beats[seen++%Kept];
                if(beat.World==OceanWorld.World) return true;
            }
            beat=default;
            return false;
        }
    }
}
