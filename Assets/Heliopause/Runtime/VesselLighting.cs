using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // The ship stays at the origin. Its interior is the only stable volume
    // to project a local reflection into as the world turns around it.
    sealed partial class VesselLighting
    {
        readonly ReflectionProbe probe,hold;
        bool aft;
        static readonly string[] Circuits={
            "Cabin","Galley","Washroom","Reading","Chart","Deck","Instruments","Porch","Forward hob","Aft hob"
        };
        Vector3 direction;
        float sunlight, elapsed;
        int pending=-1, state=-1;

        public VesselLighting(Expedition game)
        {
            var weather=game.weather;
            Bind(game);
            weather.BindLighting(this);
            weather.daylight.GetUniversalAdditionalLightData().usePipelineSettings=false;
            foreach(var lamp in weather.cabin)
            {
                if(lamp.shadows==LightShadows.None) continue;
                var data=lamp.GetUniversalAdditionalLightData();
                data.usePipelineSettings=false;
                data.additionalLightsShadowResolutionTier=UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;
            }
            // The two vestibule lights cover only 3 m. Giving them the same
            // tiles as the cabin keeps the exterior porch at full resolution
            // even with all three cargo shadows in the 2048 px atlas.
            foreach(var fixture in fixtures)
                if(fixture.circuit=="Porch" && fixture.lamp && fixture.lamp.range<=3f)
                    fixture.lamp.GetUniversalAdditionalLightData().additionalLightsShadowResolutionTier=
                        UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;

            if(!QualitySettings.realtimeReflectionProbes || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            probe=Kestrel.Active ? Probe("Cabin radiance",new(0,1.48f,3.6f),new(0,-.18f,-2.75f),new(7.6f,2.72f,20.8f),256,14)
                : Probe("Cabin radiance",new(0,1.35f,.61f),new(0,-.22f,-.61f),new(3.66f,2.32f,9.2f),128,6.8f);
            // The freight hold is a closed room behind the cabin volume. Without
            // its own image the rails and deck mirrored the outdoor sky.
            if(Sounder.Active) hold=Probe("Hold radiance",new(0,1.4f,-13.3f),new(0,-.03f,-.03f),new(4.5f,2.82f,8.02f),128,9);
            // Keep the first-person suit and glass out of the cached image.
            int fx=LayerMask.NameToLayer("TransparentFX");
            foreach(var r in weather.GetComponentsInChildren<Renderer>(true))
                if(r is ParticleSystemRenderer || (game.pilot && r.transform.IsChildOf(game.pilot))
                    || r.name is "WindowSide" or "WindowFront")
                    r.gameObject.layer=fx;
            if(game.suit)
                foreach(var r in game.suit.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer=fx;
            foreach(var room in new[]{probe,hold})
            {
                if(!room) continue;
                room.cullingMask=~(1<<fx);
                room.gameObject.SetActive(true);
            }

            ReflectionProbe Probe(string name,Vector3 eye,Vector3 center,Vector3 size,int resolution,float reach)
            {
                var go=new GameObject(name);
                go.transform.SetParent(weather.transform,false);
                go.transform.localPosition=eye;
                go.SetActive(false);
                var room=go.AddComponent<ReflectionProbe>();
                room.mode=ReflectionProbeMode.Realtime;
                room.refreshMode=ReflectionProbeRefreshMode.ViaScripting;
                room.timeSlicingMode=ReflectionProbeTimeSlicingMode.IndividualFaces;
                room.resolution=resolution;
                room.hdr=true;
                room.boxProjection=true;
                room.center=center;
                room.size=size;
                room.blendDistance=.17f;
                room.intensity=.68f;
                room.clearFlags=ReflectionProbeClearFlags.SolidColor;
                room.backgroundColor=Color.black;
                room.nearClipPlane=.045f;
                room.farClipPlane=reach;
                room.shadowDistance=7;
                return room;
            }
        }

        // Rotate the diffuse sky, horizon and ground with the planet.
        // Along t = dot(normal, up), fit H + D*t + C*t*t through the three
        // linear radiances, expressed in Unity's preconvolved SH basis.
        public static void Ambient(Vector3 up,Color sky,Color horizon,Color ground,float space)
        {
            var sh=new SphericalHarmonicsL2();
            float x=up.x,y=up.y,z=up.z;
            sky=sky.linear*(1-.91f*space);
            ground=ground.linear;
            horizon=horizon.linear*(1-.78f*space);
            for(int i=0;i<3;i++)
            {
                float d=(sky[i]-ground[i])*.5f;
                float c=(sky[i]+ground[i])*.5f-horizon[i];
                sh[i,0]=horizon[i]+c/3;
                sh[i,1]=d*y;
                sh[i,2]=d*z;
                sh[i,3]=d*x;
                sh[i,4]=2*c*x*y;
                sh[i,5]=2*c*y*z;
                sh[i,6]=c*(3*z*z-1)/6;
                sh[i,7]=2*c*x*z;
                sh[i,8]=c*(x*x-y*y)*.5f;
            }
            RenderSettings.ambientMode=AmbientMode.Custom;
            RenderSettings.ambientProbe=sh;
        }

        public void Update(Expedition game,float dt)
        {
            if(!probe) return;
            elapsed+=dt;
            if(pending>=0)
            {
                if(!(aft ? hold : probe).IsFinishedRendering(pending)) return;
                pending=-1;
                if(aft)
                {
                    aft=false;
                    return;
                }
                Shader.SetGlobalTexture("_CabinRadiance",probe.texture);
                Shader.SetGlobalVector("_CabinMin",probe.bounds.min);
                Shader.SetGlobalVector("_CabinMax",probe.bounds.max);
                var p=probe.transform.position;
                Shader.SetGlobalVector("_CabinProbe",new Vector4(p.x,p.y,p.z,1));
                if(hold)
                {
                    // One room at a time keeps the cost to a single face per frame.
                    aft=true;
                    pending=hold.RenderProbe();
                    return;
                }
            }
            int switches=game.DoorOpen ? 1 : 0;
            if(game.CargoRamp is CargoRamp ramp) switches=(switches<<2) | (ramp.Safe ? 0 : ramp.Open ? 2 : 1);
            foreach(var circuit in Circuits)
                switches=(switches<<1) | (game.systems.IsOn(circuit) ? 1 : 0);
            var sun=game.weather.daylight;
            // Ignore transient flashes. A change to a circuit has priority
            // over slower, continuous solar drift.
            if(state==switches && (elapsed<2 || game.weather.Airflow.Flash>.01f ||
                (Mathf.Abs(sun.intensity-sunlight)<.14f &&
                 (sun.intensity<.05f || Vector3.Dot(direction,sun.transform.forward)>.96f)))) return;
            state=switches;
            elapsed=0;
            direction=sun.transform.forward;
            sunlight=sun.intensity;
            pending=probe.RenderProbe();
        }

        public void Dispose()
        {
            ReleaseFixtures();
            if(probe) Object.Destroy(probe.gameObject);
            if(hold) Object.Destroy(hold.gameObject);
            RenderSettings.ambientMode=AmbientMode.Trilight;
            Shader.SetGlobalTexture("_CabinRadiance",null);
            Shader.SetGlobalVector("_CabinProbe",Vector4.zero);
        }
    }
}
