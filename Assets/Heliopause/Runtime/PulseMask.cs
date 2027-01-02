using System.Collections.Generic;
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
            Material pen,radar;
            bool scanning;
            RTHandle mask;
            int drawn=-1;

            internal PulseMask(Instruments owner)
            {
                hud=owner;
                readWindows=ReadWindows;
                // After the scene, see RecordRenderGraph.
                renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing;
                RenderPipelineManager.beginCameraRendering+=Begin;
            }

            void Begin(ScriptableRenderContext context,Camera camera)
            {
                var game=hud.game;
                if(!game || camera!=game.eyes) return;
                drawn=-1;
                scanning=game.avionics && game.avionics.GroundSeen;
                bool pulse=hud.isActiveAndEnabled && game.Seat==Expedition.Station.Helm &&
                    game.avionics && game.avionics.OreMode && Glowing(game.avionics.Minerals) &&
                    game.Settings.hud && game.Settings.markers && !game.Map.Open && !game.Paused && hud.CanShowPin();
                if(!scanning && !pulse)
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
                if(scanning && !radar)
                {
                    var shader=Resources.Load<Shader>("ShipRadar");
                    if(shader && shader.isSupported) radar=CoreUtils.CreateEngineMaterial(shader);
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
                internal TextureHandle mask, depth;
                internal PulseMask owner;
            }

            sealed class RadarData
            {
                internal Material ink;
                internal TextureHandle panes,terrain;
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
                var output=graph.ImportTexture(mask,new ImportResourceParams());
                // A raster pass would merge with the pass that draws the scene. Its new
                // layout made Metal build every shader in view again: 3.4 s at the
                // first pulse. An unsafe pass never merges.
                using(var builder=graph.AddUnsafePass<Data>("Scan windows",out var data))
                {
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
                    data.mask=output;
                    data.depth=resources.activeDepthTexture;
                    builder.UseTexture(data.mask,AccessFlags.WriteAll);
                    builder.UseTexture(data.depth);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc(static (Data data,UnsafeGraphContext context) =>
                    {
                        context.cmd.SetRenderTarget(data.mask,RenderBufferLoadAction.DontCare,RenderBufferStoreAction.Store,
                            data.depth,RenderBufferLoadAction.Load,RenderBufferStoreAction.Store);
                        context.cmd.ClearRenderTarget(false,true,Color.black);
                        if(data.exterior) context.cmd.DrawRendererList(data.skin);
                        context.cmd.DrawRendererList(data.panes);
                        data.owner.drawn=Time.frameCount;
                    });
                }
                if(!scanning || !radar) return;
                hud.game.avionics.GroundReadings(radar);
                using(var builder=graph.AddRasterRenderPass<RadarData>("Terrain radar",out var data))
                {
                    data.ink=radar;
                    data.panes=output;
                    builder.UseTexture(output);
                    // The camera depth copy predates ReliefView.Depth. Sample the
                    // final depth attachment so distant ranges join the contact tiles.
                    data.terrain=resources.activeDepthTexture;
                    builder.UseTexture(data.terrain);
                    builder.SetRenderAttachment(resources.activeColorTexture,0);
                    builder.SetRenderFunc(static (RadarData data,RasterGraphContext context) =>
                    {
                        data.ink.SetTexture("_Pane",data.panes);
                        data.ink.SetTexture("_RadarDepth",data.terrain);
                        context.cmd.DrawProcedural(Matrix4x4.identity,data.ink,0,MeshTopology.Triangles,3);
                    });
                }
            }

            // DrawPin reserves 28 pixels for a 30 pixel sign. Leave a little space around its ink.
            static Vector4 MarkerBounds(Rect r) => r.width>0
                ? new Vector4(r.xMin-2,r.yMin-2,r.xMax+2,r.yMax+2) : Vector4.zero;

            internal Material Pen(float w,float h,Rect card=default,(Rect icon,Rect caption) oreMark=default)
            {
                if(drawn!=Time.frameCount || mask==null) return null;
                pen.SetFloat("_Exterior",hud.game.Exterior?1:0);
                pen.SetVector("_QuestCard",new Vector4(card.xMin,card.yMin,card.xMax,card.yMax));
                pen.SetVector("_OreIcon",MarkerBounds(oreMark.icon));
                pen.SetVector("_OreCaption",MarkerBounds(oreMark.caption));
                pen.SetTexture("_Pane",mask.rt);
                pen.SetVector("_PaneScale",new Vector4(1/w,1/h,.25f/mask.rt.width,.25f/mask.rt.height));
                return pen;
            }

            // The post sits in front of continuous glass on Swift. Read the depth-tested
            // mask, not the glazing mesh. Keep just one small transfer in flight.
            const int Columns=256,Rows=144;
            readonly List<Rect> frame=new();
            readonly int[] lastStrip=new int[Columns];
            RenderTexture pending;
            Matrix4x4 requested,received;
            int sampled=-100;
            readonly System.Action<AsyncGPUReadbackRequest> readWindows;

            internal void Windows(List<Rect> blocked,float w,float h)
            {
                if(!SystemInfo.supportsAsyncGPUReadback) return;
                var eye=hud.game.eyes;
                var view=eye.projectionMatrix*eye.worldToCameraMatrix;
                if(!pending && (Time.frameCount-sampled>=12 || view!=requested))
                {
                    sampled=Time.frameCount;
                    requested=view;
                    pending=RenderTexture.GetTemporary(Columns,Rows,0,RenderTextureFormat.R8);
                    var prior=RenderTexture.active;
                    Graphics.Blit(mask.rt,pending);
                    RenderTexture.active=prior;
                    AsyncGPUReadback.Request(pending,0,readWindows);
                }
                if(frame.Count==0) return;
                // The ship lives in deck space. Carry the last completed image
                // through head turns and zoom while the next one is in flight.
                var turn=view*received.inverse;
                Vector2 Pixel(float x,float y)
                {
                    var p=turn*new Vector4(x,y,1,1);
                    float depth=Mathf.Max(.01f,p.w);
                    return new Vector2((1+p.x/depth)*w*.5f,(1-p.y/depth)*h*.5f);
                }
                foreach(var strip in frame)
                {
                    var a=Pixel(strip.x,strip.y);
                    var b=Pixel(strip.xMax,strip.y);
                    var c=Pixel(strip.x,strip.yMax);
                    var d=Pixel(strip.xMax,strip.yMax);
                    var lo=Vector2.Min(Vector2.Min(a,b),Vector2.Min(c,d));
                    var hi=Vector2.Max(Vector2.Max(a,b),Vector2.Max(c,d));
                    if(lo.y<h*.58f && hi.y>0 && hi.x>0 && lo.x<w)
                        blocked.Add(Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y));
                }
            }

            void ReadWindows(AsyncGPUReadbackRequest read)
            {
                RenderTexture.ReleaseTemporary(pending);
                pending=null;
                if(read.hasError) return;
                received=requested;
                frame.Clear();
                var pixels=read.GetData<byte>();
                System.Array.Fill(lastStrip,-1);
                for(int y=0;y<Rows;y++)
                {
                    // Match PulseWindow's v = 1 - hudY / height. The blit copies
                    // texture rows, unlike a screen capture on Metal.
                    int row=y*Columns;
                    int x=0;
                    while(x<Columns)
                    {
                        if(pixels[row+x]>=224) { x++; continue; }
                        int start=x++;
                        while(x<Columns && pixels[row+x]<224) x++;
                        int prior=lastStrip[start];
                        var next=Rect.MinMaxRect(2f*start/Columns-1,2f*y/Rows-1,2f*x/Columns-1,2f*(y+1)/Rows-1);
                        if(prior>=0 && Mathf.Approximately(frame[prior].yMax,next.y) &&
                            Mathf.Approximately(frame[prior].xMax,next.xMax))
                        {
                            next.yMin=frame[prior].y;
                            frame[prior]=next;
                            continue;
                        }
                        lastStrip[start]=frame.Count;
                        frame.Add(next);
                    }
                }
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
                CoreUtils.Destroy(radar);
            }
        }
    }
}
