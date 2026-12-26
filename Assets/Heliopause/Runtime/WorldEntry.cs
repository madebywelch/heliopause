using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        WorldEntry entry;
        static float pendingResolution;
        public bool EnteringWorld => entry!=null;
        public float EntryProgress => entry?.Progress??0;

        // Menu clicks and Enter share this path. Automated launches, loading a
        // saved mooring and joining a crew do not replace an existing journey.
        public void RequestWorldEntry()
        {
            if(!AtTitle || EnteringWorld || nextSite.HasValue || Crew.Connecting || Crew.MenuOpen) return;
            entry=new WorldEntry(eyes,weather.GetComponent<FloraField>(),pendingResolution);
            pendingResolution=0;
            if(!PrepareFlight(Departure.Solo,PreviewSounder,siteSeed) && entry.Load==null)
                EndWorldEntry();
        }

        void EndWorldEntry()
        {
            entry?.Dispose();
            entry=null;
        }

        bool AdvanceWorldEntry()
        {
            if(entry==null) return false;
            if(Keyboard.current?.escapeKey.wasPressedThisFrame==true)
            {
                if(entry.Load!=null)
                {
                    // Scene activation cannot be aborted after an async request.
                    // Keep the preview alive and open the selected ship's menu.
                    nextDeparture=Departure.Title;
                    nextReveal=false;
                    pendingResolution=0;
                }
                else
                {
                    EndWorldEntry();
                    if(Model && titlePreview==null) titlePreview=TitlePreview.Prepare(this);
                    Preview(0);
                    return true;
                }
            }
            if(entry.Advance(this))
            {
                EndWorldEntry();
                NewJourney();
            }
            else if(nextReveal) pendingResolution=entry.Progress;
            return true;
        }
    }

    public sealed partial class FaunaField
    {
        // Reuse the normal population order and the same support tests.
        // Do not advance AI, damage, hunger, weather or the expedition clock.
        internal void WarmLanding(ref int patches)
        {
            if(patches==0) Tick(0,false);
            int x=(int)Math.Floor(eyeX/Side+.5),z=(int)Math.Floor(eyeZ/Side+.5);
            double until=Time.realtimeSinceStartupAsDouble+.0015;
            int limit=Math.Min(25,patches+3);
            while(patches<limit)
            {
                int k=(search+12)%25;
                Populate(x+k%5-2,z+k/5-2);
                search=(search+1)%25;
                patches++;
                if(Time.realtimeSinceStartupAsDouble>=until) break;
            }
            Tick(0);
        }
    }

    // Resolve the camera's actual colour and depth buffers. Nothing is read
    // back from the GPU and no second scene or substitute planet is drawn.
    internal sealed class WorldEntry : ScriptableRenderPass,IDisposable
    {
        readonly Camera eyes;
        readonly FloraField flora;
        readonly Material material;
        readonly UniversalAdditionalCameraData data;
        int patches;
        float elapsed;

        internal AsyncOperation Load;
        internal float Progress {get;private set;}

        internal WorldEntry(Camera camera,FloraField plants,float start)
        {
            eyes=camera;
            flora=plants;
            Progress=start;
            var shader=Resources.Load<Shader>("WorldEntry");
            if(!shader || !shader.isSupported) return;
            material=CoreUtils.CreateEngineMaterial(shader);
            data=eyes.GetUniversalAdditionalCameraData();
            renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing;
            ConfigureInput(ScriptableRenderPassInput.Depth);
            RenderPipelineManager.beginCameraRendering+=Begin;
        }

        void Begin(ScriptableRenderContext context,Camera camera)
        {
            if(camera!=eyes || Progress>=1) return;
            material.SetFloat("_Resolve",Progress);
            data.scriptableRenderer.EnqueuePass(this);
        }

        internal bool Advance(Expedition game)
        {
            if(Progress>=1) return true;
            float dt=Mathf.Min(.10f,Time.unscaledDeltaTime);
            elapsed+=dt;
            // Fly a short arc outside the landing gear. Cut to the saved
            // cabin eye at full resolution without passing through the hull.
            float t=Mathf.SmoothStep(0,1,Progress);
            var eye=Vector3.Lerp(new(17,25,40),new(10,9,28),t);
            eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(new Vector3(0,1.6f,0)-eye));
            eyes.fieldOfView=Mathf.Lerp(53,45,t);
            game.weather.Simulate(game,dt);
            if(Load!=null)
            {
                Progress=Mathf.MoveTowards(Progress,.16f*Load.progress,dt*.75f);
                return false;
            }
            game.Fauna.WarmLanding(ref patches);

            var site=LandingSite.Current;
            int tiles=0;
            for(int z=-1;z<=1;z++)
            for(int x=-1;x<=1;x++)
                if(OceanWorld.TryFloor(site.East+x*IslandStream.Side,site.North+z*IslandStream.Side,out _))
                    tiles++;

            // Terrain can already be resident after reading the title. Cap the
            // rate of the reveal and bound the wait for a failed distant tile.
            float ready=.62f*(tiles/9f)+.38f*(patches/25f);
            if(flora && flora.PreviewPending) ready=Mathf.Min(ready,.86f);
            if(elapsed>=2.4f) ready=1;
            Progress=Mathf.MoveTowards(Progress,Mathf.Max(Progress,ready),dt/1.25f);
            return false;
        }

        public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
        {
            var resources=frame.Get<UniversalResourceData>();
            if(resources.isActiveTargetBackBuffer || !resources.cameraDepthTexture.IsValid()) return;
            var source=resources.activeColorTexture;
            var desc=graph.GetTextureDesc(source);
            desc.name="Landing survey";
            desc.clearBuffer=false;
            desc.msaaSamples=MSAASamples.None;
            desc.bindTextureMS=false;
            var target=graph.CreateTexture(desc);
            var blit=new RenderGraphUtils.BlitMaterialParameters(source,target,material,0);
            using(var builder=graph.AddBlitPass(blit,passName:desc.name,returnBuilder:true))
                builder.UseTexture(resources.cameraDepthTexture,AccessFlags.Read);
            resources.cameraColor=target;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering-=Begin;
            if(material) CoreUtils.Destroy(material);
        }
    }
}
