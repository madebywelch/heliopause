using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The first draw with a shader variant compiles it for this GPU. That took
    // 50 to 300 ms each time, in the middle of a walk or a climb. The asset
    // lists every variant and render state a survey flight met. Build them all
    // before the first picture. Metal keeps the results, so only the first
    // launch with changed shaders waits longer. A missing entry costs one
    // hitch, never a wrong image. Tools/Tests/Perf/perf.py survey renews it.
    static class Pipelines
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Build()
        {
            // The editor compiles its own variants on demand.
            if(Application.isEditor || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            var states=Resources.Load<GraphicsStateCollection>("Pipelines");
            if(states && states.graphicsDeviceType==SystemInfo.graphicsDeviceType) states.WarmUp();
        }
    }
}
