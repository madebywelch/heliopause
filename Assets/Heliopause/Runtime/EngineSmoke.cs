using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Ship coordinates stay fixed while the world moves around the player.
    sealed class EngineSmoke
    {
        public static readonly Vector3 Bay=new(0,1.47f,-9.04f);
        readonly Material material;
        readonly ParticleSystem[] plumes;
        bool emitting;

        public EngineSmoke(Transform parent,Transform stations)
        {
            var shader=Resources.Load<Shader>("JetDust");
            if(!shader || !shader.isSupported)
            {
                if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
                    Debug.LogError("JetDust shader unavailable for reactor smoke.",parent);
                return;
            }
            material=new Material(shader);
            material.SetFloat("_ThermalSmoke",1);
            plumes=new[]{
                Plume(stations,Bay,new Vector3(.17f,1,.55f),true),
                Plume(parent,KestrelDrives.Outlet(0,Sounder.Active),new Vector3(-.13f,.4f,-1),false),
                Plume(parent,KestrelDrives.Outlet(3,Sounder.Active),new Vector3(.13f,.4f,-1),false)
            };
        }

        ParticleSystem Plume(Transform parent,Vector3 origin,Vector3 direction,bool cabin)
        {
            var child=new GameObject("Reactor smoke");
            child.layer=LayerMask.NameToLayer("TransparentFX");
            child.transform.SetParent(parent,false);
            child.transform.SetLocalPositionAndRotation(origin,Quaternion.LookRotation(direction));
            var system=child.AddComponent<ParticleSystem>();
            system.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=system.main;
            main.playOnAwake=false;
            // A pilot switching to the exterior view should see an existing
            // plume, even if the vent was behind the camera during the trip.
            main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles=48;
            main.startLifetime=cabin?1.6f:2.6f;
            main.startSpeed=cabin?.31f:1.05f;
            main.startSize=cabin?.48f:1.85f;
            main.startRotation=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);
            main.startColor=new ParticleSystem.MinMaxGradient(Color.cyan,Color.white);
            var shape=system.shape;
            shape.shapeType=ParticleSystemShapeType.Cone;
            shape.angle=18;
            shape.radius=cabin?.05f:.28f;
            var growth=system.sizeOverLifetime;
            growth.enabled=true;
            growth.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.EaseInOut(0,.24f,1,1));
            var tint=system.colorOverLifetime;
            tint.enabled=true;
            var gradient=new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(Color.red,0),new GradientColorKey(Color.yellow,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.44f,.2f),new GradientAlphaKey(0,1)});
            tint.color=gradient;
            var draw=child.GetComponent<ParticleSystemRenderer>();
            draw.sharedMaterial=material;
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.sortMode=ParticleSystemSortMode.Distance;
            return system;
        }

        public void Tick(float strength)
        {
            if(plumes==null || !emitting && strength<=0) return;
            foreach(var system in plumes)
            {
                var emission=system.emission;
                emission.rateOverTime=16*strength;
                if(strength<=0) system.Stop(false,ParticleSystemStopBehavior.StopEmitting);
                else if(!emitting) system.Play();
            }
            emitting=strength>0;
        }

        public void Dispose()
        {
            if(plumes==null) return;
            foreach(var system in plumes) if(system) Object.Destroy(system.gameObject);
            Object.Destroy(material);
        }
    }
}
