using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // A cube of the live sky and the ground below it, for every surface the
    // cabin probe does not reach. The hull turns under a fixed sky in ship
    // space, so attitude changes refresh it just as sunset and weather do.
    sealed class SkyRadiance : IDisposable
    {
        const int Size=128;
        static readonly int Capture=Shader.PropertyToID("_SkyCapture"), Cube=Shader.PropertyToID("_SkyCube");
        readonly ReflectionProbe probe;
        RenderTexture cube;
        Quaternion attitude;
        Vector3 sun;
        float altitude, storm, light, elapsed;
        int pending=-1;

        public bool Ready {get;private set;}
        // The cube shows the sky of this moment and no other is on its way.
        internal bool Fresh {get;private set;}

        public static SkyRadiance Create() => !QualitySettings.realtimeReflectionProbes ||
            SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null ? null : new SkyRadiance();

        SkyRadiance()
        {
            var go=new GameObject("Sky radiance");
            go.SetActive(false);
            go.transform.position=Vector3.up*5;
            probe=go.AddComponent<ReflectionProbe>();
            probe.mode=ReflectionProbeMode.Realtime;
            probe.refreshMode=ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.resolution=Size;
            probe.hdr=true;
            probe.clearFlags=ReflectionProbeClearFlags.Skybox;
            probe.cullingMask=0;
            // The scene default is the only consumer. Keep the probe itself
            // from ever claiming a renderer.
            probe.size=Vector3.one*.01f;
            probe.importance=0;
            go.SetActive(true);
            RenderPipelineManager.beginCameraRendering+=Begin;
        }

        static void Begin(ScriptableRenderContext context,Camera camera) =>
            Shader.SetGlobalFloat(Capture,camera.cameraType==CameraType.Reflection ? 1 : 0);

        public void Update(Quaternion ship,Light daylight,float height,Squall air,float dt)
        {
            elapsed+=dt;
            if(pending>=0)
            {
                if(!probe.IsFinishedRendering(pending)) return;
                pending=-1;
                // Faces arrive over several frames. Publish them together so
                // no seam runs across the hull while the next set is drawn.
                if(!cube) cube=new RenderTexture(((RenderTexture)probe.texture).descriptor)
                {
                    name="Sky radiance", filterMode=FilterMode.Trilinear, hideFlags=HideFlags.HideAndDontSave
                };
                Graphics.CopyTexture(probe.texture,cube);
                if(!Ready)
                {
                    RenderSettings.defaultReflectionMode=DefaultReflectionMode.Custom;
                    RenderSettings.customReflectionTexture=cube;
                    Ready=true;
                    Shader.SetGlobalFloat(Cube,1);
                }
            }
            var direction=daylight.transform.forward;
            if(Ready && (air.Flash>.01f || elapsed<4 && Quaternion.Angle(attitude,ship)<1.5f &&
                Vector3.Dot(sun,direction)>.9995f && Mathf.Abs(daylight.intensity-light)<.12f &&
                Mathf.Abs(height-altitude)<4+.03f*altitude && Mathf.Abs(air.Storm-storm)<.05f)) { Fresh=true; return; }
            Fresh=false;
            attitude=ship;
            sun=direction;
            light=daylight.intensity;
            altitude=height;
            storm=air.Storm;
            elapsed=0;
            pending=probe.RenderProbe();
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering-=Begin;
            Shader.SetGlobalFloat(Capture,0);
            // Another ship may already have published its own sky.
            if(Ready && RenderSettings.customReflectionTexture==cube)
            {
                RenderSettings.defaultReflectionMode=DefaultReflectionMode.Skybox;
                RenderSettings.customReflectionTexture=null;
                Shader.SetGlobalFloat(Cube,0);
            }
            if(probe) UnityEngine.Object.Destroy(probe.gameObject);
            if(!cube) return;
            cube.Release();
            UnityEngine.Object.Destroy(cube);
        }
    }
}
