using System.Collections.Generic;
using Unity.Jobs;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The first draw with a shader variant compiles it for this GPU. That took
    // 50 to 300 ms each time, in the middle of a walk or a climb. The asset
    // lists every variant and render state a survey flight met, so the title
    // builds them behind its picture, one at a time. Metal keeps the results,
    // so only the first launch with changed shaders takes long. A missing entry
    // costs one hitch, never a wrong image. Tools/Tests/Perf/perf.py survey
    // renews the list.
    [AutoStaticsCleanup]
    static partial class Pipelines
    {
        const int Overlap=6;
        static GraphicsStateCollection states;
        static readonly Queue<JobHandle> work=new();
        static bool asked;
        static int total;

        public static bool Ready {get;private set;}
        public static float Progress => Ready || !states ? Ready ? 1 : 0 : (float)states.completedWarmupCount/Mathf.Max(1,total);

        // Hand out states until the time is up. One that Metal already knows takes
        // a fraction of a millisecond. One that it has to compile can take a
        // second, so never ask for more than one at a time, and let the rest of
        // that work overlap on other threads. True when nothing is left.
        public static bool Build(double until)
        {
            bool done;
            do done=Step();
            while(!done && work.Count<Overlap && Time.realtimeSinceStartupAsDouble<until);
            return done;
        }

        static bool Step()
        {
            if(Ready) return true;
            if(!asked)
            {
                asked=true;
                // The editor compiles its own variants on demand.
                if(!Application.isEditor && SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
                    states=Resources.Load<GraphicsStateCollection>("Pipelines");
                if(states && states.graphicsDeviceType!=SystemInfo.graphicsDeviceType) states=null;
                total=states ? states.totalGraphicsStateCount : 0;
                return Ready=!states;
            }
            if(!states.isWarmedUp)
            {
                while(work.Count>0 && work.Peek().IsCompleted) work.Dequeue().Complete();
                if(work.Count<Overlap) work.Enqueue(states.WarmUpProgressively(1));
                return false;
            }
            while(work.Count>0) work.Dequeue().Complete();
            Debug.Log(System.FormattableString.Invariant($"Built {total} pipeline states by {Time.realtimeSinceStartup:F1} s"));
            Resources.UnloadAsset(states);
            states=null;
            return Ready=true;
        }
    }
}
