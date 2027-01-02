using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // Holds the frame rate when the GPU alone cannot. The window stays at its
    // full size and so does the HUD. The scene is drawn smaller and enlarged by
    // FSR, which keeps edges but softens fine texture. Native resolution is the
    // normal state, without the filter, and is tried again whenever it holds.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public sealed partial class RenderScale : MonoBehaviour
    {
        // Decides from late frames alone, so that a test can replay any load.
        public struct Governor
        {
            // 100, 77, 60 and 49 percent of the pixels.
            static readonly float[] Steps={1,.88f,.775f,.7f};
            const int Window=48;
            int level, frames, late;
            float held, steady, patience;
            bool climbed;
            ulong lastStamp;
            // The smallest size the player allows.
            public float Floor;

            public readonly float Scale => Steps[level];

            static bool Hitch(float dt,float budget) => dt>.1f && dt*1000>4*budget;

            internal bool Poll(float dt,float budget,bool active,FrameTiming[] batch,int count,
                Snapshots.Costs costs,double now)
            {
                // U keeps the entire batch even when Automatic is idle. Consume
                // the newest stamp then too, so focus cannot revive an old vote.
                int newest=count>0 ? costs.Add(batch,count,now) : 0;
                ulong stamp=count>0 ? batch[newest].frameStartTimestamp : 0;
                bool fresh=stamp==0 || stamp>lastStamp;
                if(stamp>lastStamp) lastStamp=stamp;
                if(!active || Hitch(dt,budget)) { Forget(); return false; }
                if(count==0 || !fresh) return false;

                // Unity reports pressure several frames late. Use the interval
                // from that result when present, even on an unstamped platform.
                var timing=batch[newest];
                if(timing.cpuFrameTime>0) dt=(float)(timing.cpuFrameTime*.001);
                return Tick(dt,budget,timing);
            }

            internal void Reset(float floor)
            {
                this=new Governor { Floor=floor, lastStamp=lastStamp };
            }

            public bool Tick(float dt,float budget,FrameTiming timing)
            {
                if(Hitch(dt,budget)) { Forget(); return false; }
                double gpu=timing.gpuFrameTime, main=timing.cpuMainThreadFrameTime;
                // Metal can report zero while waiting for the display. Only
                // infer GPU pressure if both CPU threads had room to spare.
                bool limited=gpu==0 ? main<.6f*budget && timing.cpuRenderThreadFrameTime<.6f*budget
                                    : gpu>.95f*budget && gpu>main;
                return Tick(dt,dt*1000>1.2f*budget && limited,gpu==0);
            }

            // True when the scale changed.
            public bool Tick(float dt,bool missed,bool inferred=false)
            {
                if(missed) late++;
                held+=dt;
                steady+=dt;
                // With no GPU time a good frame tells us little about spare
                // capacity. Probe slowly, but drop as soon as 13 misses make
                // a failed window certain, even if the other frames all fit.
                float delay=inferred ? 12 : 6;
                frames++;
                bool overloaded=inferred && missed && late>Window/4;
                if(frames<Window && !overloaded) return false;
                float share=late/(float)frames;
                frames=late=0;
                if(share>.25f && level<Steps.Length-1 && Steps[level+1]>Floor-.01f)
                {
                    // Falling straight back means the larger image does not
                    // fit here. Wait longer before the next try.
                    patience=climbed && held<4 ? Mathf.Min(patience*2,60) : delay;
                    Move(1);
                    return true;
                }
                // One miss in 48 already exceeds 2%. Let isolated misses
                // through so a nearly steady scene can try a larger picture.
                if(share>.05f) steady=0;
                else if(level>0 && steady>Mathf.Max(patience,delay))
                {
                    Move(-1);
                    return true;
                }
                return false;
            }

            void Move(int step)
            {
                level+=step;
                climbed=step<0;
                held=steady=0;
            }

            // A pause or a change of window says nothing about the load.
            public void Forget()
            {
                frames=late=0;
                steady=0;
            }
        }

        readonly FrameTiming[] latest=new FrameTiming[8];
        readonly Snapshots.Costs costs=new();
        internal static Snapshots.FrameCost[] RecentCosts(double now) =>
            keeper ? keeper.costs.Before(now) : System.Array.Empty<Snapshots.FrameCost>();
        UniversalRenderPipelineAsset asset;
        Governor governor;
        static RenderScale keeper;
        // Zero lets the governor decide.
        static float chosen;
        static int rate=60;
        static string filter="amd.fsr1";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if(Application.isEditor || Application.isBatchMode || !FrameTimingManager.IsFeatureEnabled() ||
                GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset urp) return;
            keeper=new GameObject("Render scale").AddComponent<RenderScale>();
            DontDestroyOnLoad(keeper.gameObject);
            keeper.asset=urp;
        }

        void Update()
        {
            FrameTimingManager.CaptureFrameTimings();
            int available=(int)FrameTimingManager.GetLatestTimings((uint)latest.Length,latest);
            // The title and the cabin behind it are drawn together for a while. A
            // smaller image chosen then would sharpen in front of the player.
            bool active=chosen<=0 && Application.isFocused && !TitleView.Current;
            if(!governor.Poll(Time.unscaledDeltaTime,1000f/rate,active,latest,available,
                costs,Time.realtimeSinceStartupAsDouble)) return;
            Apply(asset,governor.Scale);
        }

        // No limit has no picture that is late, so it aims for sixty.
        internal static void Choose(UniversalRenderPipelineAsset asset,FlightSettings s)
        {
            (chosen,rate)=(s.size,s.frames>0?s.frames:60);
            // FSR only enlarges. A larger picture is averaged down.
            filter=s.size>=1 || s.enlarge==1 ? "unity.bilinear" : "amd.fsr1";
            asset.fsrOverrideSharpness=true;
            asset.fsrSharpness=s.sharpness/100;
            // Start again from the full picture. The load has just changed.
            if(keeper) keeper.governor.Reset(s.floor);
            Apply(asset,chosen>0?chosen:1);
        }

        // At full scale the pipeline leaves the filter out of the picture.
        public static void Apply(UniversalRenderPipelineAsset asset,float scale)
        {
            asset.renderScale=scale;
            (RenderPipelineManager.currentPipeline as UniversalRenderPipeline)?.SetUpscaler(filter);
        }

        void OnDestroy()
        {
            if(asset) asset.renderScale=1;
        }
    }
}
