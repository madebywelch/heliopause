using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Only in WINDOWS_RECORD=1 players. A fallback to Vulkan must never
    // overwrite a Direct3D 12 flight, even when both use the same save folder.
    static class PipelineRecorder
    {
        static GraphicsStateCollection states;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Record()
        {
            if(Application.isEditor) return;
            var api=SystemInfo.graphicsDeviceType;
            if(api!=GraphicsDeviceType.Direct3D12 && api!=GraphicsDeviceType.Vulkan) return;
            states=new GraphicsStateCollection();
            bool tracing=states.BeginTrace();
            Debug.Log($"Recording pipelines {tracing} for {api}");
            if(tracing) Application.quitting+=Save;
        }

        static void Save()
        {
            states.EndTrace();
            var api=SystemInfo.graphicsDeviceType;
            if(states.graphicsDeviceType!=api || states.variantCount==0 || states.totalGraphicsStateCount==0)
            {
                Debug.LogError($"Discarding empty or mismatched pipeline recording for {api}");
                return;
            }
            string name=api==GraphicsDeviceType.Vulkan ? "PipelinesVulkan" : "Pipelines";
            string file=Path.Combine(Application.persistentDataPath,name+".graphicsstate");
            Debug.Log($"Recorded {states.variantCount} variants, {states.totalGraphicsStateCount} states, saved {states.SaveToFile(file)} to {file}");
        }
    }
}
