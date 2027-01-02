using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    [DisallowMultipleComponent]
    public sealed class CameraResponse : MonoBehaviour
    {
        public float MeteredLuminance { get; private set; }
        public float ExposureEV => grade.postExposure.value;
        public float BlurIntensity => blur.intensity.value;

        Expedition game;
        UniversalAdditionalCameraData cameraData;
        ColorAdjustments grade;
        VolumeProfile volume;
        MotionBlur blur;
        DepthOfField swim; // Sight that fails in heat or cold
        Meter meter;
        Submersion water;
        Shimmer shimmer;
        float baseline, target, previousFov, saturation;
        bool graded;
        Vector3 previousPosition;
        Quaternion previousRotation;
        bool previousExterior, tracking, pending, discard, snapping;
        int readings;
        // How often the pilot's view has been drawn.
        internal int Images { get; private set; }
        double nextSample;

        // Behind the loading view the exposure follows each reading at once. It has
        // settled when several readings in a row ask for the same.
        internal bool Settled => meter==null || readings>=3;
        internal void Snap() => snapping=true;
        internal void Release() => (snapping,readings)=(false,0);

        public static void Install(Expedition game)
        {
            var volume = GameObject.Find("Exposure")?.GetComponent<Volume>();
            if (!volume || !volume.profile.TryGet<ColorAdjustments>(out var grade)) return;
            var eyes = game.eyes;
            if (eyes.TryGetComponent<CameraResponse>(out _)) return;
            var lens = eyes.gameObject.AddComponent<CameraResponse>();
            lens.game = game;
            lens.cameraData = eyes.GetUniversalAdditionalCameraData();
            // One undefined pixel from any material would otherwise bloom white.
            lens.cameraData.stopNaN = true;
            lens.grade = grade;
            lens.volume = volume.profile;
            lens.saturation = grade.saturation.value;
            lens.graded = grade.saturation.overrideState;
            lens.target = lens.baseline = grade.postExposure.value;
            if (!volume.profile.TryGet(out lens.blur))
            {
                lens.blur = volume.profile.Add<MotionBlur>();
                // Whoever asks for it wants to see it, without dots in the smear.
                lens.blur.clamp.Override(.03f);
                lens.blur.quality.Override(MotionBlurQuality.High);
            }
            lens.blur.intensity.Override(0);
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null && SystemInfo.supportsAsyncGPUReadback &&
                SystemInfo.IsFormatSupported(Meter.Format,GraphicsFormatUsage.Render) &&
                SystemInfo.IsFormatSupported(Meter.Format,GraphicsFormatUsage.ReadPixels))
                lens.meter = new Meter(lens);
        }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += BeginCamera;

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            if(game && game.weather && game.weather.sea) game.weather.sea.Separate(null);
            Shader.SetGlobalVector("_DiveOptics",Vector4.zero);
            Shader.SetGlobalFloat("_DiveFloor",0);
            water?.Release();
            water=null;
            shimmer?.Release();
            shimmer=null;
            if (grade)
            {
                grade.postExposure.value = baseline;
                grade.saturation.value = saturation;
                grade.saturation.overrideState = graded;
            }
            if (blur) blur.intensity.value = 0;
            tracking = false;
            discard = true;
        }

        void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if(!game) return;
            // Occlusion already draws every depth first, so shade only the
            // surface that won. That spares every hidden layer its lights. The
            // probes and the mirror have no such pass, and streamed rock
            // would vanish from their images.
            if(cameraData.scriptableRenderer is UniversalRenderer drawer)
                drawer.depthPrimingMode=camera==game.eyes ? DepthPrimingMode.Forced : DepthPrimingMode.Disabled;
            var sea=game.weather.sea;
            if(camera!=game.eyes)
            {
                if(sea) sea.Separate(null);
                return;
            }
            Images++;
            bool ocean=sea && sea.isActiveAndEnabled && !game.InOrbit;
            bool chase=ocean && game.Exterior;
            bool nearSea=false;
            if(chase)
            {
                // The pilot can be over a dry bank while the lens dips into a river.
                // Use the water under the lens for both height limits.
                bool rivers=ReliefMap.SurfaceRevision==4 && ReliefMap.Covers(OceanWorld.World);
                var ship=rivers ? game.Underfoot : game.Stance;
                var lens=ship.turn*transform.position;
                float standing=rivers ? OceanWorld.Waterline(ship.latitude*OceanWorld.Radius+lens.x,
                    ship.angle*OceanWorld.Radius+lens.z) : 0;
                chase=ship.height<standing+28;
                nearSea=chase && ship.height+lens.y<standing+9;
            }
            if(sea && sea.Separate(camera) is {} surface) cameraData.scriptableRenderer.EnqueuePass(surface);
            // The chase lens can cross the surface while the pilot stays dry.
            // Sample it at render time so the bed and wave ceiling agree.
            bool inWater=ocean && !game.AtTitle && (chase
                ? nearSea && game.Waters.Under(transform.position)>-.7f
                : game.Waters.Eye>-.7f);
            Shader.SetGlobalVector("_DiveOptics",new Vector4(ocean?game.Local.WaterImpact:0,
                chase?1:0,game.Exterior?1:0,inWater?1:0));
            Shader.SetGlobalFloat("_DiveFloor",inWater?Wading.DeepestSuit+30:0);
            // The pressure cabin never receives the camera pass. Individual
            // windows sample the water at their own curved glass surfaces.
            if(inWater || nearSea)
            {
                water??=new Submersion();
                cameraData.scriptableRenderer.EnqueuePass(water);
            }
            // The air boils over ground that the sun has baked.
            float baked=game.InOrbit || game.Lost ? 0 : Mathf.InverseLerp(42,95,game.Elements.Open)*
                Mathf.InverseLerp(700,80,game.Altitude)*(1-game.weather.LocalAir.Rain)*(game.Waters.Eye>0?0:1);
            if(baked>.02f && OceanWorld.HasAir(OceanWorld.World))
            {
                shimmer??=new Shimmer();
                shimmer.Set(baked,Quaternion.Inverse(game.Rotation)*Vector3.up);
                cameraData.scriptableRenderer.EnqueuePass(shimmer);
            }
            game.Visor.Draw(game,cameraData.scriptableRenderer);
            if (meter == null || pending || game.Halted) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextSample && !snapping) return;
            nextSample = now + 1.0 / 6;
            cameraData.scriptableRenderer.EnqueuePass(meter);
        }

        void LateUpdate()
        {
            Sightlines.Mask(game,game.eyes);
            float dt = Time.unscaledDeltaTime;
            float fov = game.eyes.fieldOfView;
            float angle = tracking ? Quaternion.Angle(previousRotation,transform.rotation) : 0;
            bool cut = !tracking || previousExterior != game.Exterior || angle > 38 ||
                (previousPosition-transform.position).sqrMagnitude > 1;
            if (cut) discard = true;
            bool still = cut || game.Halted || game.Lost || game.ChangingSeat || game.pointer.Free ||
                Mathf.Abs(fov-previousFov) > .05f || dt <= 0 || dt > .15f;
            bool restart = game.ShowingRestart;
            float haze = restart ? 1 : game.Lost || game.Paused || game.Exterior ? 0 : game.Elements.Haze;
            float grey = game.Lost || game.Paused || game.Exterior ? 0 : game.Grey;
            grade.saturation.overrideState = graded || grey > 0;
            grade.saturation.value = Mathf.Lerp(saturation, -100, grey);
            if (haze > 0 && !swim && !volume.TryGet(out swim)) swim = volume.Add<DepthOfField>();
            if (swim)
            {
                float focus = restart ? 0 : 1-haze*(.75f+.25f*Mathf.Sin(Time.time*1.3f));
                swim.active = haze > 0;
                swim.mode.Override(haze > 0 ? DepthOfFieldMode.Gaussian : DepthOfFieldMode.Off);
                swim.gaussianStart.Override(Mathf.Lerp(0,14,focus*focus));
                swim.gaussianEnd.Override(Mathf.Lerp(.4f,40,focus*focus));
                swim.gaussianMaxRadius.Override(1.5f);
            }
            blur.intensity.value = still ? 0 : game.Settings.blur*.004f * Mathf.SmoothStep(0,1,Mathf.InverseLerp(65,210,angle/dt));
            previousPosition = transform.position;
            previousRotation = transform.rotation;
            previousExterior = game.Exterior;
            previousFov = fov;
            tracking = !game.Halted;

            if (game.Halted || MeteredLuminance <= 0) return;
            // Close the iris faster than it opens when moving into shelter.
            float rate = target < ExposureEV ? 4 : 1.1f;
            grade.postExposure.value = Mathf.Lerp(ExposureEV,target,1-Mathf.Exp(-rate*Mathf.Min(dt,.1f)));
        }

        void ReadMeter(AsyncGPUReadbackRequest request)
        {
            pending = false;
            if (!this || discard || !isActiveAndEnabled || game.Halted) return;
            if (request.hasError)
            {
                Debug.LogWarning("Camera meter readback failed. Restoring the film exposure.",this);
                meter = null;
                grade.postExposure.value = baseline;
                MeteredLuminance = 0;
                return;
            }
            var pixels = request.GetData<Color>();
            // A bounded geometric mean prevents one instrument or a pinprick
            // of sun from controlling the exposure of the whole cabin.
            float sum = 0;
            int count = 0;
            foreach (var c in pixels)
            {
                float luminance = .2126f*c.r + .7152f*c.g + .0722f*c.b;
                if (!float.IsFinite(luminance)) continue;
                sum += Mathf.Log(Mathf.Clamp(luminance,.004f,4));
                ++count;
            }
            if (count == 0) return;
            MeteredLuminance = Mathf.Clamp(Mathf.Exp(sum/count),.004f,4);
            // Limit compensation so unlit corners and the night sky stay dark.
            float before = target;
            target = baseline + Mathf.Clamp(.27f*Mathf.Log(.108f/MeteredLuminance,2),-.58f,.48f);
            if (!snapping) return;
            readings = Mathf.Abs(target-before) < .01f ? readings+1 : 0;
            grade.postExposure.value = target;
        }

        sealed class Submersion : ScriptableRenderPass
        {
            readonly Material material;

            public Submersion()
            {
                renderPassEvent=RenderPassEvent.AfterRenderingTransparents;
                ConfigureInput(ScriptableRenderPassInput.Depth);
                material=CoreUtils.CreateEngineMaterial(Resources.Load<Shader>("Submersion"));
            }

            public void Release() => CoreUtils.Destroy(material);

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var resources=frame.Get<UniversalResourceData>();
                if(resources.isActiveTargetBackBuffer || !resources.cameraDepthTexture.IsValid()) return;
                var source=resources.activeColorTexture;
                var desc=graph.GetTextureDesc(source);
                desc.name="Submerged observer";
                desc.clearBuffer=false;
                desc.msaaSamples=MSAASamples.None;
                desc.bindTextureMS=false;
                var target=graph.CreateTexture(desc);
                var blit=new RenderGraphUtils.BlitMaterialParameters(source,target,material,0);
                using(var builder=graph.AddBlitPass(blit,passName:desc.name,returnBuilder:true))
                    builder.UseTexture(resources.cameraDepthTexture,AccessFlags.Read);
                resources.cameraColor=target;
            }
        }

        sealed class Shimmer : ScriptableRenderPass
        {
            readonly Material material=CoreUtils.CreateEngineMaterial(Resources.Load<Shader>("HeatShimmer"));

            public Shimmer()
            {
                renderPassEvent=RenderPassEvent.AfterRenderingTransparents+1;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public void Set(float strength,Vector3 up)
            {
                material.SetVector("_Shimmer",new Vector4(strength,Mathf.Repeat(Time.time,600)));
                material.SetVector("_ShimmerUp",up);
            }

            public void Release() => CoreUtils.Destroy(material);

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var resources=frame.Get<UniversalResourceData>();
                if(resources.isActiveTargetBackBuffer || !resources.cameraDepthTexture.IsValid()) return;
                var source=resources.activeColorTexture;
                var desc=graph.GetTextureDesc(source);
                desc.name="Heat shimmer";
                desc.clearBuffer=false;
                desc.msaaSamples=MSAASamples.None;
                desc.bindTextureMS=false;
                var target=graph.CreateTexture(desc);
                var blit=new RenderGraphUtils.BlitMaterialParameters(source,target,material,0);
                using(var builder=graph.AddBlitPass(blit,passName:desc.name,returnBuilder:true))
                    builder.UseTexture(resources.cameraDepthTexture,AccessFlags.Read);
                resources.cameraColor=target;
            }
        }

        sealed class Meter : ScriptableRenderPass
        {
            public const GraphicsFormat Format = GraphicsFormat.R32G32B32A32_SFloat;
            readonly CameraResponse lens;
            readonly System.Action<AsyncGPUReadbackRequest> complete;

            public Meter(CameraResponse lens)
            {
                this.lens = lens;
                complete = lens.ReadMeter;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            }

            sealed class Readback
            {
                public TextureHandle texture;
                public Meter meter;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;
                // Sample linear scene light before grading to avoid feeding this
                // frame's compensation back into the next measurement.
                var small = graph.CreateTexture(new TextureDesc(48,27) { format = Format, name = "Meter samples" });
                graph.AddBlitPass(resources.activeColorTexture,small,Vector2.one,Vector2.zero,passName:"Meter light");
                using var builder = graph.AddUnsafePass<Readback>("Read light meter",out var data);
                data.texture = small;
                data.meter = this;
                builder.UseTexture(small,AccessFlags.Read);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Readback data, UnsafeGraphContext context) =>
                {
                    data.meter.lens.discard = false;
                    data.meter.lens.pending = true;
                    context.cmd.RequestAsyncReadback((Texture)data.texture,0,data.meter.complete);
                });
            }
        }
    }
}
