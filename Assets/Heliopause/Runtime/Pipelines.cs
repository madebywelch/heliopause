using System.Collections.Generic;
using Unity.Jobs;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The first draw with a shader variant compiles it for this GPU. That took
    // 50 to 300 ms each time, in the middle of a walk or a climb. The asset
    // PipelinesFirst covers the first minute. The full survey follows at the
    // idle title, on pause and on later loading screens. Metal keeps the results,
    // so only the first launch with changed shaders takes long. A missing entry
    // costs one hitch, never a wrong image. Tools/Tests/Perf/perf.py survey
    // renews the list.
    [AutoStaticsCleanup]
    static partial class Pipelines
    {
        // Keep the menu responsive. While loading, let more single states overlap
        // so a slow job at the head of the queue blocks fewer requests.
        const int Overlap=6, Rush=64;
        static GraphicsStateCollection states;
        static readonly Queue<JobHandle> work=new();
        static bool arrived, quitting;
        static Lists lists;
        static int total;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void BeginPlay() => Application.quitting+=Stop;

        // The pause menu can submit a warmup even on the frame that selects
        // Quit. Finish only those jobs before Unity tears down graphics.
        static void Stop()
        {
            Application.quitting-=Stop;
            quitting=true;
            int count=work.Count;
            CompleteWork();
            if(count>0) Debug.Log($"Completed {count} pipeline warmup jobs at quit");
        }

        static void CompleteWork()
        {
            while(work.Count>0) work.Dequeue().Complete();
        }

        // Only the first list holds up the cabin. The full list can include
        // states already cached by Metal, so count entries still to visit.
        static int Remaining => states ? total-states.completedWarmupCount : 0;
        public static bool Ready => lists.Ready;

        internal struct Lists
        {
            internal bool Ready {get;private set;}
            internal bool Done => Ready && !surveyPending;
            bool surveyPending;
            int readyFrame;

            // Called only with no collection in hand. A full-only recording
            // still gates the cabin. A missing survey is tried just once.
            internal void LoadNext(int frame,System.Func<string,bool> load)
            {
                if(!Ready)
                {
                    surveyPending=load("PipelinesFirst");
                    if(!surveyPending) Ready=!load("Pipelines");
                }
                else if(surveyPending && frame!=readyFrame)
                {
                    surveyPending=false;
                    load("Pipelines");
                }
            }

            internal void Finish(int frame)
            {
                // The idle title can call Build twice in one frame.
                readyFrame=frame;
                Ready=true;
            }
        }

        // This machine meets these shaders for the first time, so that a step can hold
        // the picture for a second.
        public static bool Cold {get;private set;}
        public static float Progress => Ready || !states ? Ready ? 1 : 0 : (float)states.completedWarmupCount/Mathf.Max(1,total);

        public static void Arrive()
        {
            arrived=true;
            Debug.Log($"Cabin ready with {Remaining} pipeline states left to visit");
        }

        // Hand out states until the time is up. One that Metal already knows takes
        // a fraction of a millisecond. One that it has to compile can take a
        // second, so never ask for more than one at a time, and let the rest of
        // that work overlap on other threads. Rehearsals need only the short list.
        public static bool Build(double until)
        {
            Build(until,Overlap);
            return Ready;
        }

        // The same behind the way in, where a slower picture is worth an earlier flight.
        public static void Hurry()
        {
            // Keep the title drawing on four-thread Windows machines even
            // during New Journey. A queue of 64 cold jobs can occupy every worker.
            if(!Ready && Application.platform==RuntimePlatform.WindowsPlayer)
                Build(Time.realtimeSinceStartupAsDouble+.006,Overlap);
            else if(!Ready) Build(Time.realtimeSinceStartupAsDouble+.03,Rush);
            else if(arrived) Build(0,Overlap);
        }

        static void Build(double until,int most)
        {
            if(quitting) return;
            do if(Step(most)) return;
            while(work.Count<most && Time.realtimeSinceStartupAsDouble<until);
        }

        static bool Load(string name)
        {
            if(Application.platform==RuntimePlatform.WindowsPlayer && SystemInfo.graphicsDeviceType==GraphicsDeviceType.Vulkan)
                name+="Vulkan";
            states=Resources.Load<GraphicsStateCollection>(name);
            if(states && states.graphicsDeviceType!=SystemInfo.graphicsDeviceType) states=null;
            total=states ? states.totalGraphicsStateCount : 0;
            return states;
        }

        static bool Step(int most)
        {
            if(!states)
            {
                if(lists.Done) return true;
                // The editor compiles its own variants on demand.
                if(Application.isEditor || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
                    lists.Finish(Time.frameCount);
                else lists.LoadNext(Time.frameCount,Load);
                return Ready;
            }
            if(!states.isWarmedUp)
            {
                while(work.Count>0 && work.Peek().IsCompleted) work.Dequeue().Complete();
                if(work.Count>=most) return false;
                double began=Time.realtimeSinceStartupAsDouble;
                work.Enqueue(states.WarmUpProgressively(1));
                if(!Ready) Cold|=Time.realtimeSinceStartupAsDouble-began>.04;
                return false;
            }
            CompleteWork();
            Debug.Log(System.FormattableString.Invariant($"Built {total} pipeline states by {Time.realtimeSinceStartup:F1} s"));
            Resources.UnloadAsset(states);
            states=null;
            lists.Finish(Time.frameCount);
            return true;
        }
    }
}
