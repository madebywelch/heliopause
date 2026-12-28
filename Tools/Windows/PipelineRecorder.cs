using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Only in a player that Tools/Windows/build.sh made with WINDOWS_RECORD=1. It notes every pipeline that is built while
    // somebody plays, and leaves the list beside the save when the game is closed. Saved as Tools/Windows/Pipelines.graphicsstate,
    // the next build prepares them behind the title, as the Mac does with its own list, and the first flight no longer stutters.
    static class PipelineRecorder
    {
        static GraphicsStateCollection states;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Record()
        {
            if(Application.isEditor) return;
            states=new GraphicsStateCollection();
            Debug.Log("Recording pipelines "+states.BeginTrace());
            Application.quitting+=Save;
        }

        static void Save()
        {
            states.EndTrace();
            string file=Path.Combine(Application.persistentDataPath,"Pipelines.graphicsstate");
            Debug.Log($"Recorded {states.variantCount} variants, {states.totalGraphicsStateCount} states, saved {states.SaveToFile(file)} to {file}");
        }
    }
}
