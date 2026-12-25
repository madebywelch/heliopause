using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // A camera-scoped draw with no autonomous particle clock. The same drops
    // remain in place when paused, including during wind and density edits.
    internal sealed class FloraViewRain
    {
        readonly Camera camera;
        readonly Material material;
        readonly MaterialPropertyBlock settings=new();
        Vector3 phase,drift;
        public float Ground { get; set; }
        public bool Ship { get; set; }

        public FloraViewRain(Camera camera,Material drops)
        {
            this.camera=camera;
            material=drops ? drops : throw new ArgumentNullException(nameof(drops));
        }

        public void Tick(float dt,Vector3 center,float span,Vector3 wind,float rain,bool animate)
        {
            span=Mathf.Max(.16f,span);
            // A 25 m/s crosswind can traverse a fungus in one frame.
            // Keep the wrapping volume wider than a full frame's travel.
            float domain=Mathf.Max(.7f,span);
            float side=domain*1.92f;
            Vector3 velocity=wind+Vector3.down*15;
            if(animate && dt>0)
            {
                drift+=wind*dt;
                phase+=velocity*(dt/side);
                // Vertical fall speeds are multiples of 1/32 in the shader.
                // All droplet sizes therefore wrap together every 32 boxes.
                phase.x=Mathf.Repeat(phase.x,1);
                phase.y=Mathf.Repeat(phase.y,32);
                phase.z=Mathf.Repeat(phase.z,1);
            }
            Shader.SetGlobalVector("_WindDrift",drift);
            rain=Mathf.Clamp01(rain);
            if(rain<=0) return;

            float focus=Mathf.Max(.05f,Vector3.Distance(camera.transform.position,center));
            float speed=Mathf.Max(.01f,velocity.magnitude);
            // Shorten exposure for close botanical views without changing
            // the physical fall velocity or the angle of the rain.
            float length=Mathf.Min(speed*.016f,span*.046f);
            float width=Mathf.Min(.008f,span*.0022f);
            settings.SetVector("_RainBox",new Vector4(center.x,center.y,center.z,side));
            settings.SetVector("_RainPhase",new Vector4(phase.x,phase.y,phase.z,Mathf.Sqrt(rain)));
            var axis=velocity/speed;
            settings.SetVector("_RainAxis",new Vector4(axis.x,axis.y,axis.z,length));
            settings.SetVector("_RainView",new Vector4(focus,width,Ground,Ship?1:0));
            var draw=new RenderParams(material)
            {
                camera=camera, matProps=settings, receiveShadows=false,
                shadowCastingMode=ShadowCastingMode.Off,
                worldBounds=new Bounds(center,Vector3.one*(side+length*2))
            };
            float scale=domain/span;
            float population=(180+240*span+21*span*span)*scale*scale*scale;
            int count=Mathf.CeilToInt(Mathf.Min(18000,population)*Mathf.Sqrt(rain));
            Graphics.RenderPrimitives(draw,MeshTopology.Triangles,6*count);
        }

        public void Dispose() => Shader.SetGlobalVector("_WindDrift",Vector4.zero);
    }
}
