using System;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // March the clouds for one pixel in each block and gather the rest from the
    // frames before. The gathered image has half the resolution of the screen,
    // which the sky filters behind its own features. Reflection captures keep
    // marching inside the sky shader.
    public sealed class CloudMarch : ScriptableRenderPass, IDisposable
    {
        static readonly int Clouds=Shader.PropertyToID("_CloudMarch"), Distance=Shader.PropertyToID("_CloudDistance"), Passed=Shader.PropertyToID("_CloudPassed");
        static readonly int Depth=Shader.PropertyToID("_CameraDepthTexture");
        static readonly int Fresh=Shader.PropertyToID("_CloudFresh"), Past=Shader.PropertyToID("_CloudPast");
        static readonly int Memory=Shader.PropertyToID("_CloudMemory"), Noise=Shader.PropertyToID("_CloudGrain");
        static readonly int Turn=Shader.PropertyToID("_CloudTurn"), Moved=Shader.PropertyToID("_CloudMoved");
        static readonly int Pattern=Shader.PropertyToID("_CloudPattern"), Bolts=Shader.PropertyToID("_CloudBolt");
        static readonly GlobalKeyword Marched=GlobalKeyword.Create("_CLOUD_MARCH");
        static readonly Vector2[] Order={new(0,0),new(1,1),new(1,0),new(0,1)};
        // Alternate rows as we visit all six pixels. Keep the same history
        // resolution and the same number of samples along each ray.
        static readonly Vector2[] WideOrder={new(0,0),new(1,1),new(2,0),new(0,1),new(1,0),new(2,1)};
        static readonly int Block=Shader.PropertyToID("_CloudBlock");
        readonly Expedition game;
        readonly Camera eyes;
        readonly UniversalAdditionalCameraData data;
        readonly Material material;
        readonly CloudAtlas atlas;
        readonly CommandBuffer reset=new() { name="Cloud march reset" }, same=new() { name="Cloud march idle" };
        readonly RTHandle[] history=new RTHandle[2], memory=new RTHandle[2];
        readonly Vector4[] bolts=new Vector4[3];
        static readonly int Share=Shader.PropertyToID("_FarShare"), Storms=Shader.PropertyToID("_FarStorms");
        float far; // share of the sky drawn whole in the sky shader, see FarClouds.hlsl
        double3 before;
        float clock, aired; // seconds of the weather now and in the last image
        Matrix4x4 turned;
        int frame, rendered=-10;
        // Frames in a row that this image has gathered.
        internal int Gathered {get;private set;}

        public static CloudMarch Create(Expedition game)
        {
            var shader=Resources.Load<Shader>("CloudMarch");
            if(!shader || !shader.isSupported || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return null;
            return CloudAtlas.Create() is CloudAtlas atlas ? new CloudMarch(game,shader,atlas) : null;
        }

        CloudMarch(Expedition owner,Shader shader,CloudAtlas maps)
        {
            game=owner;
            atlas=maps;
            eyes=game.eyes;
            data=eyes.GetUniversalAdditionalCameraData();
            material=CoreUtils.CreateEngineMaterial(shader);
            material.SetTexture(Noise,GraphicsSettings.GetRenderPipelineSettings<UniversalRenderPipelineRuntimeTextures>().blueNoise64LTex);
            reset.DisableKeyword(Marched);
            same.EnableKeyword(Marched);
            // Run ahead of the opaque pass. Splitting it from the sky would
            // store and reload the whole frame on a tiled GPU.
            renderPassEvent=RenderPassEvent.AfterRenderingPrePasses;
            ConfigureInput(ScriptableRenderPassInput.Depth);
            RenderPipelineManager.beginCameraRendering+=Begin;
        }

        // After the weather has moved and before any camera draws it.
        public void Simulate(Squall air)
        {
            atlas.Update(game,air);
            clock=air.Seconds;
            Strike(air);
            // The march holds up as long as it can gather frames. Hand over above the
            // air, where a warp can begin and the heaps have run together in both.
            Vector4 disc=Shader.GetGlobalVector("_PlanetDeparture");
            int world=disc.w>0 ? FlightScenery.Nearest : OceanWorld.World;
            float height=disc.w>0 ? (float)OceanWorld.RadiusOf(world)*(1/disc.w-1) : game.InOrbit ? game.Altitude : game.Local.Position.y;
            height/=Squall.TopFor(world);
            far=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.15f,1.75f,height));
            Shader.SetGlobalFloat(Share,far);
            Shader.SetGlobalFloat(Storms,Mathf.SmoothStep(1,0,Mathf.InverseLerp(1.75f,2.5f,height)));
        }

        static float Hash(int slot,int channel) =>
            OceanWorld.SiteSeed(OceanWorld.World,slot,channel)*(1f/4294967296f);

        // The discharge that is heard lights the cloud from within. Storms too
        // far away to be heard flicker as well, wherever the forecast has them.
        void Strike(Squall air)
        {
            var up=OceanWorld.Point(game.Latitude,game.SurfaceAngle)/(float)OceanWorld.Radius+Vector3.up;
            Vector3 east=Shader.GetGlobalVector("_SphereEast"), north=Shader.GetGlobalVector("_SphereNorth");
            float height=Mathf.Max(0,game.Local.Position.y);
            var bolt=air.Discharge;
            float soft=game.Settings.Flash;
            var at=OceanWorld.Point(game.Latitude,game.SurfaceAngle)+up*(height+bolt.y+1500)+east*bolt.x+north*bolt.z;
            bolts[0]=new Vector4(at.x,at.y,at.z,9*soft*Mathf.Min(1,air.Flash));
            for(int i=1;i<bolts.Length;i++)
            {
                float period=3.1f+1.7f*i, clock=air.Seconds/period;
                int slot=Mathf.FloorToInt(clock);
                float age=(clock-slot)*period-.8f*Hash(slot,40+i);
                float pulse=age<0 ? 0 : Mathf.Exp(-age*7)+.7f*Mathf.Exp(-Mathf.Abs(age-.19f)*24);
                bolts[i]=Vector4.zero;
                if(pulse<.01f || game.InOrbit || game.Route.Active) continue;
                float range=14000+70000*Hash(slot,50+i), bearing=2*Mathf.PI*Hash(slot,60+i);
                double latitude=game.Latitude+range*Math.Sin(bearing)/OceanWorld.Radius;
                double angle=game.SurfaceAngle+range*Math.Cos(bearing)/(OceanWorld.Radius*Math.Cos(latitude));
                var there=air.Front(latitude,angle);
                if(there.Storm<.6f || there.Coverage<.5f) continue;
                var origin=OceanWorld.Point(latitude,angle);
                // A fixed rise can put both pulses above a shallow Vesper bank.
                float rise=Hash(slot,70+i);
                float altitude=OceanWorld.World==0
                    ? Mathf.Lerp(there.CloudBase,there.CloudTop,.40f+.32f*rise)
                    : there.CloudBase+2600+2400*rise;
                at=origin+(origin/(float)OceanWorld.Radius+Vector3.up)*altitude;
                bolts[i]=new Vector4(at.x,at.y,at.z,14*soft*pulse);
            }
            Shader.SetGlobalVectorArray(Bolts,bolts);
        }

        void Begin(ScriptableRenderContext context,Camera camera)
        {
            // No other camera may sample this one's image, nor this one a stale one.
            context.ExecuteCommandBuffer(reset);
            if(!eyes || camera!=eyes || camera.clearFlags!=CameraClearFlags.Skybox) return;
            // From space there is nothing to march. Keep the variant of the sky that
            // the display is warm for: another one would be built in mid flight.
            if(far>=1) context.ExecuteCommandBuffer(same);
            else data.scriptableRenderer.EnqueuePass(this);
        }

        // Where a direction of the planet frame falls on this camera's image.
        Matrix4x4 Project(out double3 eye)
        {
            double latitude=game.Latitude, angle=game.SurfaceAngle;
            double c=Math.Cos(latitude), s=Math.Sin(latitude);
            var up=new double3(s,c*Math.Cos(angle),c*Math.Sin(angle));
            var east=new double3(c,-s*Math.Cos(angle),-s*Math.Sin(angle));
            var north=new double3(0,-Math.Sin(angle),Math.Cos(angle));
            Vector3 local=game.Rotation*eyes.transform.position;
            double height=game.InOrbit ? game.Altitude : game.Local.Position.y;
            eye=up*(OceanWorld.Radius+height+local.y)+east*local.x+north*local.z;
            var tangent=Matrix4x4.identity;
            tangent.SetRow(0,new Vector4((float)east.x,(float)east.y,(float)east.z,0));
            tangent.SetRow(1,new Vector4((float)up.x,(float)up.y,(float)up.z,0));
            tangent.SetRow(2,new Vector4((float)north.x,(float)north.y,(float)north.z,0));
            var view=eyes.worldToCameraMatrix;
            view.SetColumn(3,new Vector4(0,0,0,1));
            // The camera draws into a texture, which some platforms keep upside down.
            return GL.GetGPUProjectionMatrix(eyes.projectionMatrix,true)*view*Matrix4x4.Rotate(Quaternion.Inverse(game.Rotation))*tangent;
        }

        sealed class March
        {
            public Material material;
            public TextureHandle depth, fresh, distance, past, memory;
        }

        public override void RecordRenderGraph(RenderGraph graph,ContextContainer frames)
        {
            var resources=frames.Get<UniversalResourceData>();
            if(!resources.cameraDepthTexture.IsValid()) return;
            var screen=frames.Get<UniversalCameraData>().cameraTargetDescriptor;
            int width=(screen.width+1)/2, height=(screen.height+1)/2;
            var kind=new RenderTextureDescriptor(width,height,GraphicsFormat.R16G16B16A16_SFloat,0);
            var age=new RenderTextureDescriptor(width,height,GraphicsFormat.R8_UNorm,0);
            bool made=false;
            for(int i=0;i<2;i++)
            {
                // RenderScale changes the size in flight. The last image is read
                // at the size it was drawn in, or the sky would blur at each step.
                if(i!=frame%2 && history[i]!=null) continue;
                made|=history[i]==null;
                RenderingUtils.ReAllocateHandleIfNeeded(ref history[i],kind,FilterMode.Bilinear,TextureWrapMode.Clamp,name:i==0 ? "Cloud history 0" : "Cloud history 1");
                RenderingUtils.ReAllocateHandleIfNeeded(ref memory[i],age,FilterMode.Bilinear,TextureWrapMode.Clamp,name:i==0 ? "Cloud age 0" : "Cloud age 1");
            }
            var project=Project(out var eye);
            // Metres since the last frame, taken in doubles. The origin of the
            // scene travels with the ship and says nothing about its speed.
            // The clouds themselves drift through it, as CloudRay moves them.
            var moved=(float3)(eye-before)+(new float3(1.45f,.64f,-.88f)-(float3)Squall.Flow(OceanWorld.World))*(clock-aired);
            bool lost=made || Time.frameCount-rendered>2 || game.Route.Active || math.length(moved)>30000;
            material.SetMatrix(Turn,turned);
            material.SetVector(Moved,new Vector4(moved.x,moved.y,moved.z,lost ? 0 : 1));
            Gathered=lost ? 0 : Gathered+1;
            var order=game.Settings.clouds==2 ? WideOrder : Order;
            int columns=order.Length/2;
            var offset=order[frame%order.Length];
            material.SetVector(Block,new Vector4(columns,2,0,0));
            // How far off heaps run together goes by the window. By the size drawn,
            // whole fields of cloud would change their look when RenderScale steps.
            material.SetVector(Pattern,new Vector4(offset.x,offset.y,frame%64,
                4*Mathf.Tan(eyes.fieldOfView*Mathf.Deg2Rad*.5f)/eyes.pixelHeight));
            before=eye;
            aired=clock;
            turned=project;
            rendered=Time.frameCount;
            frame++;
            var past=graph.ImportTexture(history[frame%2]);
            var now=graph.ImportTexture(history[(frame+1)%2]);
            var known=graph.ImportTexture(memory[frame%2]);
            var kept=graph.ImportTexture(memory[(frame+1)%2]);
            var small=new TextureDesc((width+columns-1)/columns,(height+1)/2)
            {
                format=GraphicsFormat.R16G16B16A16_SFloat, filterMode=FilterMode.Bilinear, name="Cloud march"
            };
            var fresh=graph.CreateTexture(small);
            small.format=GraphicsFormat.R32_SFloat;
            small.name="Cloud distance";
            var distance=graph.CreateTexture(small);
            small.format=GraphicsFormat.R8G8B8A8_UNorm;
            small.name="Cloud passed";
            var passed=graph.CreateTexture(small);
            using(var builder=graph.AddRasterRenderPass<March>("Cloud march",out var pass))
            {
                pass.material=material;
                pass.depth=resources.cameraDepthTexture;
                builder.UseTexture(resources.cameraDepthTexture);
                builder.SetRenderAttachment(fresh,0,AccessFlags.WriteAll);
                builder.SetRenderAttachment(distance,1,AccessFlags.WriteAll);
                builder.SetRenderAttachment(passed,2,AccessFlags.WriteAll);
                builder.SetGlobalTextureAfterPass(passed,Passed);
                builder.SetRenderFunc(static (March pass,RasterGraphContext context) =>
                {
                    // The global binding only follows once the opaque pass begins.
                    pass.material.SetTexture(Depth,pass.depth);
                    context.cmd.DrawProcedural(Matrix4x4.identity,pass.material,0,MeshTopology.Triangles,3);
                });
            }
            using(var builder=graph.AddRasterRenderPass<March>("Cloud gather",out var pass))
            {
                pass.material=material;
                pass.fresh=fresh;
                pass.distance=distance;
                pass.past=past;
                pass.memory=known;
                builder.UseTexture(fresh);
                builder.UseTexture(distance);
                builder.UseTexture(past);
                builder.UseTexture(known);
                builder.SetRenderAttachment(now,0,AccessFlags.WriteAll);
                builder.SetRenderAttachment(kept,1,AccessFlags.WriteAll);
                builder.SetGlobalTextureAfterPass(now,Clouds);
                builder.SetGlobalTextureAfterPass(distance,Distance);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (March pass,RasterGraphContext context) =>
                {
                    pass.material.SetTexture(Fresh,pass.fresh);
                    pass.material.SetTexture(Distance,pass.distance);
                    pass.material.SetTexture(Past,pass.past);
                    pass.material.SetTexture(Memory,pass.memory);
                    context.cmd.DrawProcedural(Matrix4x4.identity,pass.material,1,MeshTopology.Triangles,3);
                    context.cmd.EnableKeyword(Marched);
                });
            }
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering-=Begin;
            Shader.DisableKeyword(Marched);
            Shader.SetGlobalVectorArray(Bolts,new Vector4[3]);
            Shader.SetGlobalFloat(Share,0);
            foreach(var image in history) image?.Release();
            foreach(var image in memory) image?.Release();
            reset.Release();
            same.Release();
            atlas.Dispose();
            CoreUtils.Destroy(material);
        }
    }
}
