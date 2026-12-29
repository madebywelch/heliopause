using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        PulseMask pulseMask;
        void Start() => pulseMask=new PulseMask(this);

        // IMGUI has no guarantee of seeing the main camera's depth attachment.
        // Inside, show the scan through glass. Outside, exclude glass and hull.
        sealed class PulseMask : ScriptableRenderPass, System.IDisposable
        {
            readonly Instruments hud;
            readonly ShaderTagId pane=new("SRPDefaultUnlit");
            readonly ShaderTagId hull=new("UniversalForwardOnly");
            Material pen;
            RTHandle mask;
            int drawn=-1;

            internal PulseMask(Instruments owner)
            {
                hud=owner;
                renderPassEvent=RenderPassEvent.BeforeRenderingTransparents;
                RenderPipelineManager.beginCameraRendering+=Begin;
            }

            void Begin(ScriptableRenderContext context,Camera camera)
            {
                var game=hud.game;
                if(!game || camera!=game.eyes) return;
                drawn=-1;
                if(!hud.isActiveAndEnabled || game.Seat!=Expedition.Station.Helm ||
                    !game.avionics || !game.avionics.OreMode || !Glowing(game.avionics.Minerals) ||
                    !game.Settings.hud || !game.Settings.markers || game.Map.Open || game.Paused || !hud.CanShowPin())
                {
                    ReleaseMask();
                    return;
                }
                if(!pen)
                {
                    var shader=Resources.Load<Shader>("PulseWindow");
                    if(!shader || !shader.isSupported) return;
                    pen=CoreUtils.CreateEngineMaterial(shader);
                }
                if(camera.TryGetComponent(out UniversalAdditionalCameraData data))
                    data.scriptableRenderer.EnqueuePass(this);
            }

            static bool Glowing(OreSweep sweep) =>
                sweep.Active && sweep.Age<sweep.Descent+sweep.Travel+OreSweep.GlowSeconds;

            sealed class Data
            {
                internal RendererListHandle panes,skin;
                internal bool exterior;
                internal PulseMask owner;
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var resources=frame.Get<UniversalResourceData>();
                if(resources.isActiveTargetBackBuffer || !resources.activeDepthTexture.IsValid()) return;
                var view=frame.Get<UniversalCameraData>();
                var screen=view.cameraTargetDescriptor;
                var target=new RenderTextureDescriptor(screen.width,screen.height,GraphicsFormat.R8_UNorm,0)
                    { msaaSamples=screen.msaaSamples };
                RenderingUtils.ReAllocateHandleIfNeeded(ref mask,target,FilterMode.Bilinear,TextureWrapMode.Clamp,name:"Scan windows");
                var output=graph.ImportTexture(mask,new ImportResourceParams {clearOnFirstUse=true,clearColor=Color.black});
                using var builder=graph.AddRasterRenderPass<Data>("Scan windows",out var data);
                // Glass.shader is unlit at Transparent-10. The crane picture shares
                // that queue but has a different LightMode. Instruments use -20.
                const int glass=(int)RenderQueue.Transparent-10;
                data.panes=graph.CreateRendererList(new RendererListDesc(pane,frame.Get<UniversalRenderingData>().cullResults,view.camera)
                {
                    renderQueueRange=new RenderQueueRange(glass,glass),
                    overrideMaterial=pen, overrideMaterialPassIndex=1
                });
                data.exterior=hud.game.Exterior;
                if(data.exterior)
                {
                    data.skin=graph.CreateRendererList(new RendererListDesc(hull,frame.Get<UniversalRenderingData>().cullResults,view.camera)
                    {
                        renderQueueRange=RenderQueueRange.opaque,
                        renderingLayerMask=HullFinish.Lamplit|HullFinish.Sunlit|HullFinish.Merged,
                        overrideMaterial=pen, overrideMaterialPassIndex=1
                    });
                    builder.UseRendererList(data.skin);
                }
                data.owner=this;
                builder.UseRendererList(data.panes);
                builder.SetRenderAttachment(output,0);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture,AccessFlags.Read);
                builder.SetRenderFunc(static (Data data,RasterGraphContext context) =>
                {
                    if(data.exterior) context.cmd.DrawRendererList(data.skin);
                    context.cmd.DrawRendererList(data.panes);
                    data.owner.drawn=Time.frameCount;
                });
            }

            internal Material Pen(float w,float h)
            {
                if(drawn!=Time.frameCount || mask==null) return null;
                pen.SetFloat("_Exterior",hud.game.Exterior?1:0);
                pen.SetTexture("_Pane",mask.rt);
                pen.SetVector("_PaneScale",new Vector4(1/w,1/h,.25f/mask.rt.width,.25f/mask.rt.height));
                return pen;
            }

            void ReleaseMask()
            {
                if(mask==null) return;
                pen.SetTexture("_Pane",null);
                mask.Release();
                mask=null;
            }

            public void Dispose()
            {
                RenderPipelineManager.beginCameraRendering-=Begin;
                ReleaseMask();
                CoreUtils.Destroy(pen);
            }
        }
    }
}
