using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // Sunlight scattered by mist between the eye and the first
    // surface, cut by the same cascades that shade the ground.
    // Damp air near the ground, from DampAir, also hides what is behind it.
    sealed class LightShafts : ScriptableRenderPass, IDisposable
    {
        static readonly int Air=Shader.PropertyToID("_ShaftAir");
        static readonly int March=Shader.PropertyToID("_ShaftMarch");
        readonly Expedition game;
        readonly UniversalAdditionalCameraData eyes;
        readonly Material material;

        public static LightShafts Create(Expedition game)
        {
            var shader=Resources.Load<Shader>("LightShafts");
            return shader && shader.isSupported && SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null
                ? new LightShafts(game,shader) : null;
        }

        LightShafts(Expedition owner,Shader shader)
        {
            game=owner;
            eyes=owner.eyes.GetUniversalAdditionalCameraData();
            material=CoreUtils.CreateEngineMaterial(shader);
            // The outer terrain is drawn with the transparent queue.
            renderPassEvent=RenderPassEvent.AfterRenderingTransparents;
            ConfigureInput(ScriptableRenderPassInput.Depth);
            RenderPipelineManager.beginCameraRendering+=Begin;
        }

        void Begin(ScriptableRenderContext context,Camera camera)
        {
            if(!game || camera!=game.eyes || !game.Settings.haze || game.Waters.Eye>0 || game.CraneSeen) return;
            var sun=game.weather.daylight;
            var air=game.weather.LocalAir;
            // On Vesper DampAir says where the clear air holds water. A veil over
            // all of it only bleached the clouds beside the sun.
            float dry=OceanWorld.World==0 ? .0002f : .0009f;
            float haze=game.weather.Airflow.Density*(dry+.009f*Mathf.Clamp01(air.Rain+air.Coverage*air.Storm));
            if(sun.intensity<.05f || sun.shadows==LightShadows.None || haze<.00005f) return;
            // Look farther only where there is something to see.
            bool damp=game.weather.Damp.Wood>.002f;
            material.SetVector(Air,new Vector4(haze,damp?220:100,0,0));
            eyes.scriptableRenderer.EnqueuePass(this);
        }

        sealed class Data
        {
            public Material material;
            public TextureHandle march;
        }

        public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
        {
            var resources=frame.Get<UniversalResourceData>();
            if(resources.isActiveTargetBackBuffer || !resources.cameraDepthTexture.IsValid() ||
                !resources.mainShadowsTexture.IsValid()) return;
            var screen=graph.GetTextureDesc(resources.activeColorTexture);
            var half=graph.CreateTexture(new TextureDesc((screen.width+1)/2,(screen.height+1)/2)
            {
                format=GraphicsFormat.R16G16B16A16_SFloat, filterMode=FilterMode.Point, name="Shaft march"
            });
            using(var builder=graph.AddRasterRenderPass<Data>("Light shaft march",out var data))
            {
                data.material=material;
                builder.UseTexture(resources.cameraDepthTexture);
                builder.UseTexture(resources.mainShadowsTexture);
                builder.SetRenderAttachment(half,0,AccessFlags.WriteAll);
                builder.SetRenderFunc(static (Data data,RasterGraphContext context) =>
                    context.cmd.DrawProcedural(Matrix4x4.identity,data.material,0,MeshTopology.Triangles,3));
            }
            using(var builder=graph.AddRasterRenderPass<Data>("Light shafts",out var data))
            {
                data.material=material;
                data.march=half;
                builder.UseTexture(half);
                builder.UseTexture(resources.cameraDepthTexture);
                builder.SetRenderAttachment(resources.activeColorTexture,0);
                builder.SetRenderFunc(static (Data data,RasterGraphContext context) =>
                {
                    data.material.SetTexture(March,data.march);
                    context.cmd.DrawProcedural(Matrix4x4.identity,data.material,1,MeshTopology.Triangles,3);
                });
            }
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering-=Begin;
            CoreUtils.Destroy(material);
        }
    }
}
