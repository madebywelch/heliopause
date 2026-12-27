using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // Holds the frame rate when the GPU alone cannot. The window stays at its
    // full size and so does the HUD. The scene is drawn smaller and enlarged by
    // FSR, which keeps edges but softens fine texture. Native resolution is the
    // normal state, without the filter, and is tried again whenever it holds.
    public sealed class RenderScale : MonoBehaviour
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

            public readonly float Scale => Steps[level];

            // True when the scale changed.
            public bool Tick(float dt,bool missed)
            {
                if(missed) late++;
                held+=dt;
                steady+=dt;
                if(++frames<Window) return false;
                float share=late/(float)frames;
                frames=late=0;
                if(share>.25f && level<Steps.Length-1)
                {
                    // Falling straight back means the larger image does not
                    // fit here. Wait longer before the next try.
                    patience=climbed && held<4 ? Mathf.Min(patience*2,60) : 6;
                    Move(1);
                    return true;
                }
                if(share>.02f) steady=0;
                else if(level>0 && steady>patience)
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
            public void Forget() => frames=late=0;
        }

        readonly FrameTiming[] latest=new FrameTiming[1];
        UniversalRenderPipelineAsset asset;
        Governor governor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if(Application.isEditor || Application.isBatchMode || !FrameTimingManager.IsFeatureEnabled() ||
                GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset urp) return;
            var keeper=new GameObject("Render scale").AddComponent<RenderScale>();
            DontDestroyOnLoad(keeper.gameObject);
            keeper.asset=urp;
        }

        void Update()
        {
            FrameTimingManager.CaptureFrameTimings();
            int rate=Application.targetFrameRate;
            // The title and the cabin behind it are drawn together for a while. A
            // smaller image chosen then would sharpen in front of the player.
            if(rate<30 || !Application.isFocused || TitleView.Current) { governor.Forget(); return; }
            if(FrameTimingManager.GetLatestTimings(1,latest)==0) return;
            // A late frame counts only while the GPU is what kept it. A capped
            // GPU lowers its clock, so its time alone proves nothing.
            float budget=1000f/rate, dt=Time.unscaledDeltaTime;
            double gpu=latest[0].gpuFrameTime;
            if(!governor.Tick(dt,dt*1000>1.2f*budget && gpu>.95f*budget && gpu>latest[0].cpuMainThreadFrameTime)) return;
            Apply(asset,governor.Scale);
        }

        // At full scale the pipeline leaves the filter out of the picture.
        public static void Apply(UniversalRenderPipelineAsset asset,float scale)
        {
            asset.renderScale=scale;
            (RenderPipelineManager.currentPipeline as UniversalRenderPipeline)?.SetUpscaler("amd.fsr1");
        }

        void OnDestroy()
        {
            if(asset) asset.renderScale=1;
        }
    }
}
