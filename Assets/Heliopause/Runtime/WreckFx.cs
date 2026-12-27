using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Parted wiring at a fresh failure: a thin smoke and now and then a spray of
    // sparks, outside and in. It dies down over two minutes and stops at once
    // under a brace.
    sealed class WreckFx
    {
        const float Life=120, Sight=160;
        readonly Transform root;
        readonly Material haze,spark;
        readonly ParticleSystem smoke,outside,inside;
        readonly Expedition game;
        readonly Vector3 burst,burstWay;
        float started,next;

        // The opening is in ship axes, with the way out of the hull there.
        internal WreckFx(Transform root,Expedition game,Vector3 opening,Vector3 outward,bool cabin)
        {
            this.root=root;
            this.game=game;
            burst=opening;
            burstWay=outward;
            started=Time.time;
            next=started+.15f;
            var dust=Resources.Load<Shader>("JetDust");
            var glow=Resources.Load<Shader>("Spark");
            if(!dust || !glow || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            haze=new Material(dust);
            haze.SetFloat("_ThermalSmoke",1);
            spark=new Material(glow);
            smoke=System("Wreck smoke",opening,outward,haze,60);
            var main=smoke.main;
            main.startLifetime=new ParticleSystem.MinMaxCurve(2.6f,4.4f);
            main.startSpeed=new ParticleSystem.MinMaxCurve(.25f,.6f);
            main.startSize=new ParticleSystem.MinMaxCurve(.7f,1.5f);
            main.startRotation=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);
            main.startColor=new ParticleSystem.MinMaxGradient(Color.cyan,Color.white);
            var growth=smoke.sizeOverLifetime;
            growth.enabled=true;
            growth.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.EaseInOut(0,.2f,1,1));
            var tint=smoke.colorOverLifetime;
            tint.enabled=true;
            var fade=new Gradient();
            fade.SetKeys(new[]{ new GradientColorKey(Color.red,0),new GradientColorKey(Color.yellow,1) },
                new[]{ new GradientAlphaKey(0,0),new GradientAlphaKey(.40f,.15f),new GradientAlphaKey(0,1) });
            tint.color=fade;
            outside=Sparks("Wreck sparks",opening,outward);
            if(cabin) inside=Sparks("Cabin sparks",new Vector3(opening.x*.62f,Mathf.Max(1.9f,Mathf.Min(opening.y,2.0f)),opening.z),
                new Vector3(-opening.x*.2f,-1,0).normalized);
        }

        ParticleSystem System(string name,Vector3 at,Vector3 way,Material paint,int limit)
        {
            var child=new GameObject(name);
            child.layer=LayerMask.NameToLayer("TransparentFX");
            child.transform.SetParent(root,false);
            child.transform.SetLocalPositionAndRotation(at,Quaternion.LookRotation(way));
            var system=child.AddComponent<ParticleSystem>();
            system.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=system.main;
            main.playOnAwake=false;
            main.maxParticles=limit;
            main.simulationSpace=ParticleSystemSimulationSpace.Local;
            var shape=system.shape;
            shape.shapeType=ParticleSystemShapeType.Cone;
            shape.angle=34;
            shape.radius=.16f;
            var emission=system.emission;
            emission.rateOverTime=0;
            var pull=system.forceOverLifetime;
            pull.enabled=true;
            pull.space=ParticleSystemSimulationSpace.World;
            var draw=child.GetComponent<ParticleSystemRenderer>();
            draw.sharedMaterial=paint;
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.sortMode=ParticleSystemSortMode.Distance;
            return system;
        }

        ParticleSystem Sparks(string name,Vector3 at,Vector3 way)
        {
            var system=System(name,at,way,spark,70);
            var main=system.main;
            main.startLifetime=new ParticleSystem.MinMaxCurve(.25f,.85f);
            main.startSpeed=new ParticleSystem.MinMaxCurve(1.2f,4.6f);
            main.startSize=new ParticleSystem.MinMaxCurve(.006f,.014f);
            main.startColor=new Color(1,.62f,.25f);
            var shape=system.shape;
            shape.radius=.03f;
            shape.angle=52;
            var draw=system.GetComponent<ParticleSystemRenderer>();
            draw.renderMode=ParticleSystemRenderMode.Stretch;
            draw.velocityScale=.035f;
            draw.lengthScale=1;
            return system;
        }

        internal bool Finished => Time.time-started>Life;

        internal void Tick()
        {
            if(!smoke || !game) return;
            float age=Time.time-started,left=Mathf.Clamp01(1-age/Life);
            bool seen=(game.eyes.transform.position-root.TransformPoint(burst)).sqrMagnitude<Sight*Sight;
            float air=game.InOrbit ? 0 : Squall.DensityAt(game.Altitude);
            var level=Quaternion.Inverse(game.Rotation);
            var emission=smoke.emission;
            emission.rateOverTime=seen && air>.05f ? 7*left : 0;
            if(!smoke.isPlaying) smoke.Play();
            // Smoke rises and leans with the wind. Sparks fall.
            var drift=level*(Vector3.up*.32f+Vector3.ClampMagnitude(game.weather.Airflow.Wind,9)*.12f);
            Push(smoke,drift);
            if(Time.time<next || !seen) return;
            next=Time.time+Mathf.Lerp(9,1.6f,left)*Random.Range(.5f,1.6f);
            var weight=game.InOrbit ? Vector3.zero : level*Physics.gravity*.8f;
            Push(outside,weight);
            outside.Emit(Random.Range(8,26));
            if(!inside || Random.value<.35f) return;
            Push(inside,weight);
            inside.Emit(Random.Range(5,16));
        }

        static void Push(ParticleSystem system,Vector3 force)
        {
            var pull=system.forceOverLifetime;
            pull.x=force.x;
            pull.y=force.y;
            pull.z=force.z;
        }

        internal void Dispose()
        {
            foreach(var system in new[]{ smoke,outside,inside }) if(system) Object.Destroy(system.gameObject);
            if(haze) Object.Destroy(haze);
            if(spark) Object.Destroy(spark);
        }
    }
}
