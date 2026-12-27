using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    [DisallowMultipleComponent, DefaultExecutionOrder(500)]
    public sealed class WetMirror : MonoBehaviour
    {
        readonly Plane[] planes=new Plane[6];
        Expedition game;
        MeshRenderer glass;
        Material original,silver;
        Bounds disc;
        Camera lens;
        UniversalRenderPipeline.SingleCameraRequest request;
        VolumeStack plain;
        double nextFrame;
        int waited;
        Vector3 seenFrom;
        Quaternion seenAlong;
        // The one place in first person where the player's own helmet is drawn.
        internal bool Reflecting => silver && glass.sharedMaterial==silver;

        internal static void Install(Expedition game)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            foreach(var part in game.Model.Parts)
            {
                if(part.Material!="Kestrel  /  Silvered glass") continue;
                var mirror=part.Renderer.gameObject.AddComponent<WetMirror>();
                mirror.game=game;
                mirror.glass=part.Renderer;
                mirror.original=part.Renderer.sharedMaterial;
                mirror.disc=part.Bounds;
                return;
            }
        }

        // The Blender disc faces +X in deck space. A virtual eye behind it
        // sees exactly the aperture, even when looking in from one side.
        // Its image right is -Z, matching the UVs on the silvered face.
        public static bool Frame(Camera lens,Transform mount,Bounds disc,Vector3 viewer)
        {
            var eye=mount.InverseTransformPoint(viewer);
            float depth=eye.x-disc.max.x;
            if(depth<.04f) return false;
            eye.x-=2*depth;
            lens.transform.SetPositionAndRotation(mount.TransformPoint(eye),
                mount.rotation*Quaternion.LookRotation(Vector3.right,Vector3.up));
            float near=depth+.003f;
            float scale=near/depth;
            lens.nearClipPlane=near;
            lens.farClipPlane=near+6;
            lens.projectionMatrix=Matrix4x4.Frustum(
                (eye.z-disc.max.z)*scale,(eye.z-disc.min.z)*scale,
                (disc.min.y-eye.y)*scale,(disc.max.y-eye.y)*scale,near,lens.farClipPlane);
            return true;
        }

        void Prepare()
        {
            var shader=Resources.Load<Shader>("WetMirror");
            if(!shader || !shader.isSupported) throw new InvalidOperationException("Missing wet room mirror shader");
            lens=new GameObject("Vanity reflection"){hideFlags=HideFlags.HideAndDontSave}.AddComponent<Camera>();
            lens.enabled=false;
            lens.clearFlags=CameraClearFlags.SolidColor;
            lens.backgroundColor=Color.black;
            lens.allowMSAA=false;
            var data=lens.GetUniversalAdditionalCameraData();
            data.renderShadows=data.renderPostProcessing=data.requiresColorTexture=data.requiresDepthTexture=false;
            data.volumeLayerMask=0;
            // A single camera request reuses the last camera's volumes. The
            // cabin's screen space reflections need a colour target that this
            // camera lacks, and their error took the whole image with it.
            plain=VolumeManager.instance.CreateStack();
            VolumeManager.instance.Update(plain,null,0);
            plain.GetComponent<ScreenSpaceReflectionVolumeSettings>().mode.value=
                ScreenSpaceReflectionVolumeSettings.ReflectionMode.Disabled;
            request=new UniversalRenderPipeline.SingleCameraRequest
            {
                destination=new RenderTexture(384,384,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
                {
                    name="Vanity reflection",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear
                }
            };
            if(!request.destination.Create()) throw new InvalidOperationException("Could not allocate mirror target");
            silver=new Material(shader){name=original.name};
            silver.SetTexture("_Reflection",request.destination);
            silver.SetVector("_Disc",new Vector4(disc.center.z,disc.center.y,1/disc.size.z,1/disc.size.y));
        }

        bool Visible(Camera eyes)
        {
            if(!glass.enabled || glass.forceRenderingOff || game.Exterior || !eyes.isActiveAndEnabled ||
                (eyes.cullingMask & (1<<gameObject.layer))==0) return false;
            var delta=glass.bounds.center-eyes.transform.position;
            if(delta.sqrMagnitude>3.5f*3.5f || Vector3.Dot(delta,transform.right)>=0) return false;
            GeometryUtility.CalculateFrustumPlanes(eyes,planes);
            return GeometryUtility.TestPlanesAABB(planes,glass.bounds) &&
                !Physics.Raycast(eyes.transform.position,delta,delta.magnitude-.04f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        void LateUpdate()
        {
            // The pipeline sets itself up with the first frame it draws, which
            // would discard the volumes that this picture depends on.
            if(!game || game.Paused && !game.AtTitle || waited<3 && ++waited<3) return;
            var eyes=game.eyes.transform;
            var viewer=eyes.position;
            // Draw one picture behind the title. The first use of a shader for
            // this kind of target takes seconds, which froze the washroom door.
            bool first=!lens;
            if(!first && !Visible(game.eyes))
            {
                Restore();
                nextFrame=0;
                return;
            }
            // Every step and turn moves the image, so it follows each frame. A
            // person at rest only breathes, and that can wait.
            double now=Time.unscaledTimeAsDouble;
            if(!first && now<nextFrame && (viewer-seenFrom).sqrMagnitude<1e-7f &&
                Quaternion.Angle(eyes.rotation,seenAlong)<.04f) return;
            try
            {
                if(first)
                {
                    Prepare();
                    viewer=transform.TransformPoint(disc.center+Vector3.right*1.4f);
                }
                if(!Frame(lens,transform,disc,viewer)) { Restore(); return; }
                // Plants outside lie behind the hull.
                lens.cullingMask=game.eyes.cullingMask & ~(1<<FloraField.Scenery);
                // The request is synchronous. Hide the target from itself and
                // expose the real animated helmet only to this camera.
                glass.forceRenderingOff=true;
                var shared=VolumeManager.instance.stack;
                try
                {
                    VolumeManager.instance.stack=plain;
                    game.Feet.ShowHelmet(true);
                    RenderPipeline.SubmitRenderRequest(lens,request);
                }
                finally
                {
                    VolumeManager.instance.stack=shared;
                    glass.forceRenderingOff=false;
                    game.Feet.ShowHelmet(game.Exterior);
                }
                if(first) return;
                if(glass.sharedMaterial!=silver) glass.sharedMaterial=silver;
                (seenFrom,seenAlong,nextFrame)=(viewer,eyes.rotation,now+1/30.0);
            }
            catch(Exception error)
            {
                Debug.LogWarning($"Vanity reflection disabled. {error.Message}",this);
                enabled=false;
            }
        }

        void Restore()
        {
            if(silver && glass && glass.sharedMaterial==silver) glass.sharedMaterial=original;
        }

        void OnDisable()
        {
            Restore();
            if(lens) Destroy(lens.gameObject);
            if(silver) Destroy(silver);
            if(plain!=null) VolumeManager.instance.DestroyStack(plain);
            lens=null;
            silver=null;
            plain=null;
            nextFrame=0;
            if(request!=null)
            {
                request.destination.Release();
                Destroy(request.destination);
                request=null;
            }
        }
    }
}
