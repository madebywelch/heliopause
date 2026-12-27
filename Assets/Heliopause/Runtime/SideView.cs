using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // A second, small picture of the scene for a mirror. Contact shading and
    // screen space reflections would each draw or copy the scene again, and no
    // small picture shows them. Every mirror uses this camera, so none of them
    // pays for what the player's own view needs.
    static class SideView
    {
        internal static Camera Make(string name)
        {
            var lens=new GameObject(name){hideFlags=HideFlags.HideAndDontSave}.AddComponent<Camera>();
            lens.enabled=false;
            lens.depth=-20;
            lens.clearFlags=CameraClearFlags.SolidColor;
            lens.backgroundColor=Color.black;
            lens.useOcclusionCulling=false;
            var data=lens.GetUniversalAdditionalCameraData();
            data.renderShadows=data.renderPostProcessing=data.requiresColorTexture=data.requiresDepthTexture=false;
            data.volumeLayerMask=0;
            lens.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.ViaScripting);
            return lens;
        }

        // Aim the lens and give it a target texture first. The picture is drawn
        // with the frame that shows it, which costs less than a request of its
        // own. Turn the lens off again on the next frame.
        internal static void Show(Camera lens)
        {
            Strip(lens);
            lens.enabled=true;
        }

        // The face of a cube needs a request, and so do plants that are drawn for
        // one camera alone. A request ignores the camera's own volumes and takes
        // those of whichever camera came last. RenderScale is meant for the window.
        internal static void Show(Camera lens,UniversalRenderPipeline.SingleCameraRequest request)
        {
            var volumes=VolumeManager.instance;
            var pipeline=UniversalRenderPipeline.asset;
            var (shared,scale)=(volumes.stack,pipeline.renderScale);
            volumes.stack=Strip(lens);
            pipeline.renderScale=1;
            try { RenderPipeline.SubmitRenderRequest(lens,request); }
            finally { (volumes.stack,pipeline.renderScale)=(shared,scale); }
        }

        // The renderer's features read the volumes. A new pipeline, after the
        // first frame or a change of quality, drops the ones a camera holds.
        static VolumeStack Strip(Camera lens)
        {
            var data=lens.GetUniversalAdditionalCameraData();
            if(data.volumeStack is not { isValid: true })
            {
                data.volumeStack=null;
                lens.UpdateVolumeStack(data);
            }
            data.volumeStack.GetComponent<ScreenSpaceAmbientOcclusionVolumeOverride>().intensity=0;
            data.volumeStack.GetComponent<ScreenSpaceReflectionVolumeSettings>().mode.value=
                ScreenSpaceReflectionVolumeSettings.ReflectionMode.Disabled;
            return data.volumeStack;
        }
    }
}
