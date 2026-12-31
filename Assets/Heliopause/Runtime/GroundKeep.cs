using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // Most of the picture's time on foot went into working out what the ground looks
    // like, which hardly changes. That look is kept on the screen and moved along with
    // the eye. Each frame works out one share of the tiles and what came into view, and
    // a short shader lights the rest. A beach is kept dry, and the shader
    // lays the water of the moment over it. Prints in it, exposed ore and tube walls are only
    // marked, and the plain shader draws them afterwards as it always did.
    // Nehab et al. 2007, Accelerating Real-Time Shading with Reverse Reprojection Caching.
    sealed class GroundKeep : ScriptableRenderPass, IDisposable
    {
        // Frames until every tile is new. Eight is hardly cheaper and softer in motion.
        const int Phases=4;
        // Basalt.shader is alone in it.
        static readonly RenderQueueRange Ground=new(2002,2002);
        static readonly string[] Names={"Colour","Normal","Wear","Light","Far","Snow"};
        static readonly GraphicsFormat[] Formats={GraphicsFormat.R8G8B8A8_UNorm,GraphicsFormat.R16G16_SNorm,
            GraphicsFormat.R8G8B8A8_UNorm,GraphicsFormat.R8G8B8A8_UNorm,GraphicsFormat.R16_SFloat,GraphicsFormat.R8G8B8A8_UNorm};
        static readonly int[] Now=Array.ConvertAll(Names,n=>Shader.PropertyToID("_Kept"+n));
        static readonly int[] Past=Array.ConvertAll(Names,n=>Shader.PropertyToID("_Past"+n));
        static readonly GlobalKeyword Kept=GlobalKeyword.Create("GROUND_KEPT");
        static readonly int Marked=Shader.PropertyToID("_GroundRest");
        // Two pictures of 22 bytes a pixel, 161 MB at 2419 x 1517.
        readonly RTHandle[] images=new RTHandle[2*Names.Length];
        readonly Vector2Int[] sizes=new Vector2Int[2];
        readonly Expedition game;
        readonly Material material;
        readonly Rest rest;
        // Where the ship, which is the origin, stands on the land and how it is turned.
        (double east,double north,double height,Quaternion turn) stand, stood;
        Matrix4x4 before;
        Vector3 eye;
        Quaternion gaze;
        int frame, drawn=-9;

        // The marked ground, right after everything else that is opaque.
        sealed class Rest : ScriptableRenderPass
        {
            sealed class Data { public RendererListHandle ground; }
            static readonly ShaderTagId Tag=new("UniversalForwardOnly");
            // CameraResponse.cs has the depth of the whole picture laid before any colour, and
            // the pass before this one draws only what lies exactly there. Ground that the
            // depth pass left out belongs to the far terrain, which comes later.
            static readonly RenderStateBlock Seen=new(RenderStateMask.Depth) { depthState=new DepthState(false,CompareFunction.Equal) };
            readonly GroundKeep keep;
            public Rest(GroundKeep owner)
            {
                keep=owner;
                renderPassEvent=RenderPassEvent.AfterRenderingOpaques;
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frames)
            {
                if(keep.drawn!=Time.frameCount) return;
                var resources=frames.Get<UniversalResourceData>();
                var scene=frames.Get<UniversalRenderingData>();
                using var builder=graph.AddRasterRenderPass<Data>("Ground marked",out var data);
                builder.UseAllGlobalTextures(true);
                if(resources.mainShadowsTexture.IsValid()) builder.UseTexture(resources.mainShadowsTexture);
                if(resources.additionalShadowsTexture.IsValid()) builder.UseTexture(resources.additionalShadowsTexture);
                if(resources.ssaoTexture.IsValid()) builder.UseTexture(resources.ssaoTexture);
                builder.SetRenderAttachment(resources.activeColorTexture,0);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture,AccessFlags.ReadWrite);
                data.ground=graph.CreateRendererList(new RendererListDesc(Tag,scene.cullResults,frames.Get<UniversalCameraData>().camera)
                    {sortingCriteria=SortingCriteria.CommonOpaque,renderQueueRange=Ground,rendererConfiguration=scene.perObjectData,stateBlock=Seen});
                builder.UseRendererList(data.ground);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data data,RasterGraphContext context) =>
                {
                    context.cmd.DisableKeyword(Kept);
                    context.cmd.SetGlobalFloat(Marked,1);
                    context.cmd.DrawRendererList(data.ground);
                    context.cmd.SetGlobalFloat(Marked,0);
                });
            }
        }

        public static GroundKeep Create(Expedition game)
        {
            var shader=Resources.Load<Shader>("GroundKeep");
            return shader && shader.isSupported && SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null ? new GroundKeep(game,shader) : null;
        }

        GroundKeep(Expedition owner,Shader shader)
        {
            game=owner;
            material=CoreUtils.CreateEngineMaterial(shader);
            rest=new Rest(this);
            renderPassEvent=RenderPassEvent.AfterRenderingPrePasses;
            ConfigureInput(ScriptableRenderPassInput.Depth);
            RenderPipelineManager.beginCameraRendering+=Begin;
        }

        internal void Stand(double east,double north,double height,Quaternion turn) => stand=(east,north,height,turn);

        void Begin(ScriptableRenderContext context,Camera camera)
        {
            // Only the pass for the shade in corners draws the ground before the picture.
            if(!game || camera!=game.eyes || !game.Settings.keepGround || game.Settings.corners==0 ||
                game.InOrbit || game.CraneSeen || game.Waters.Eye>0 || !OceanWorld.HasAir(OceanWorld.World)) return;
            // Keep the ground through lift-off and approach. At 30 m/s even a
            // 30 Hz frame moves only half the two metres allowed by reprojection.
            bool near=game.Local.Clearance<=60 && game.Local.Velocity.sqrMagnitude<=30*30;
            // Warm the outdoor terrain passes on the first covered look toward the hatch.
            bool rehearse=game.Way is { Aboard:true, Frames:1 } && TitleView.Covers;
            // An open door or ramp shows as much ground as the foot of the stairs, where the
            // pilot first counts as outside. Painting all of it anew took 32 ms there, not 14.
            // The windows of the helm show the same.
            bool seen=(game.Exterior || game.DoorOpen || game.Seat==Expedition.Station.Helm) && !game.AtTitle && (!game.Hovering || near);
            if(!rehearse && !game.Outside && !seen) return;
            var renderer=camera.GetUniversalAdditionalCameraData().scriptableRenderer;
            renderer.EnqueuePass(this);
            renderer.EnqueuePass(rest);
        }

        sealed class Data
        {
            public Material material;
            public TextureHandle depth;
            public TextureHandle[] past=new TextureHandle[Names.Length];
            public RendererListHandle ground;
        }

        void Fit(int set,Vector2Int size)
        {
            for(int i=0;i<Names.Length;i++)
            {
                var kind=new RenderTextureDescriptor(size.x,size.y,Formats[i],0);
                RenderingUtils.ReAllocateHandleIfNeeded(ref images[Names.Length*set+i],kind,FilterMode.Bilinear,TextureWrapMode.Clamp,name:"Ground kept "+Names[i]+set);
            }
            sizes[set]=size;
        }

        public override void RecordRenderGraph(RenderGraph graph,ContextContainer frames)
        {
            var resources=frames.Get<UniversalResourceData>();
            if(!resources.cameraDepthTexture.IsValid()) return;
            var lens=frames.Get<UniversalCameraData>();
            var size=new Vector2Int(lens.cameraTargetDescriptor.width,lens.cameraTargetDescriptor.height);
            int now=frame&1, past=1-now;
            // The picture before may have another size. It is read by its share of the screen.
            Fit(now,size);
            if(images[Names.Length*past]==null) Fit(past,size);

            bool lost=Time.frameCount-drawn>1;
            if(lost) stood=stand;
            // The same spot of the land lay elsewhere in the last picture when the ship has moved.
            double around=2*Math.PI*OceanWorld.Radius;
            var moved=new Vector3((float)(stand.east-stood.east),(float)(stand.height-stood.height),
                (float)Math.IEEERemainder(stand.north-stood.north,around));
            var back=Quaternion.Inverse(stood.turn);
            var shift=Matrix4x4.TRS(back*moved,back*stand.turn,Vector3.one);
            var view=lens.camera.transform;
            var from=shift.inverse.MultiplyPoint3x4(eye);
            // A cut to another view has nothing to move along.
            lost|=!((view.position-from).sqrMagnitude<4) ||
                Quaternion.Angle(back*stand.turn*view.rotation,gaze)>40;
            material.SetMatrix("_KeepBefore",before*shift);
            material.SetVector("_KeepEye",new Vector4(from.x,from.y,from.z,lost ? 0 : 1));
            material.SetVector("_KeepTurn",new Vector4(size.x,size.y,Phases,frame%Phases));
            material.SetVector("_KeepPast",(Vector2)sizes[past]);
            before=GL.GetGPUProjectionMatrix(lens.camera.projectionMatrix,true)*lens.camera.worldToCameraMatrix;
            (eye,gaze)=(view.position,view.rotation);
            stood=stand;
            drawn=Time.frameCount;
            frame++;

            var depth=graph.CreateTexture(new TextureDesc(size.x,size.y){format=GraphicsFormat.D32_SFloat,clearBuffer=true,name="Ground keep depth"});
            using var builder=graph.AddRasterRenderPass<Data>("Ground keep",out var data);
            data.material=material;
            data.depth=resources.cameraDepthTexture;
            builder.UseTexture(data.depth);
            for(int i=0;i<Names.Length;i++)
            {
                data.past[i]=graph.ImportTexture(images[Names.Length*past+i]);
                builder.UseTexture(data.past[i]);
                var image=graph.ImportTexture(images[Names.Length*now+i]);
                builder.SetRenderAttachment(image,i,AccessFlags.WriteAll);
                builder.SetGlobalTextureAfterPass(image,Now[i]);
            }
            builder.SetRenderAttachmentDepth(depth,AccessFlags.ReadWrite);
            data.ground=graph.CreateRendererList(new RendererListDesc(new ShaderTagId("GroundPaint"),
                frames.Get<UniversalRenderingData>().cullResults,lens.camera)
                {sortingCriteria=SortingCriteria.CommonOpaque,renderQueueRange=Ground});
            builder.UseRendererList(data.ground);
            builder.AllowPassCulling(false);
            builder.AllowGlobalStateModification(true);
            builder.SetRenderFunc(static (Data data,RasterGraphContext context) =>
            {
                data.material.SetTexture("_KeepDepth",data.depth);
                for(int i=0;i<Names.Length;i++) data.material.SetTexture(Past[i],data.past[i]);
                context.cmd.DrawProcedural(Matrix4x4.identity,data.material,0,MeshTopology.Triangles,3);
                context.cmd.DrawRendererList(data.ground);
                context.cmd.EnableKeyword(Kept);
            });
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering-=Begin;
            Shader.SetKeyword(Kept,false);
            Shader.SetGlobalFloat(Marked,0);
            foreach(var image in images) image?.Release();
            CoreUtils.Destroy(material);
        }
    }
}
