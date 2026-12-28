using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // What driven wheels raise from dry, loose ground where there is air to carry
    // it. Sand and powder snow smoke, turf and wet earth do not. On a world
    // without air RegolithSpray throws the grains instead.
    internal sealed class WheelDust
    {
        const int Most=160;
        struct Puff { internal Vector3 p,v; internal float age,life,size,load,seed,snow; }

        readonly Puff[] puffs=new Puff[Most];
        readonly ParticleSystem.Particle[] drawn=new ParticleSystem.Particle[Most];
        readonly Expedition game;
        readonly Vehicle ride;
        ParticleSystem cloud;
        Material powder;
        int count,wheel;
        float owed,look,loose,snow;

        internal WheelDust(Expedition game,Vehicle ride) => (this.game,this.ride)=(game,ride);

        void Ready()
        {
            if(cloud) return;
            var go=new GameObject(ride.Spec.Callsign+" dust") { layer=LayerMask.NameToLayer("TransparentFX") };
            go.transform.SetParent(game.weather.transform,false);
            cloud=go.AddComponent<ParticleSystem>();
            cloud.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var emission=cloud.emission;
            emission.enabled=false;
            var main=cloud.main;
            main.maxParticles=Most;
            main.playOnAwake=false;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.simulationSpeed=0;
            powder=new Material(Resources.Load<Shader>("JetDust"));
            var draw=go.GetComponent<ParticleSystemRenderer>();
            draw.sharedMaterial=powder;
            draw.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            draw.sortMode=ParticleSystemSortMode.Distance;
            draw.maxParticleSize=.6f;
        }

        // How much the ground under a wheel has to give, asked a few times a second.
        void Feel(Vector3 at,Vector3 up)
        {
            loose=snow=0;
            if(ride.Inside || !Physics.Raycast(at+up*.5f,-up,out var hit,1.2f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !GroundBed.Terrain(hit.collider)) return;
            var bed=GroundBed.Read(game,hit);
            // Dry sand is all loose. Roots, stones and damp earth, which packs dark, hold the most of it.
            if(bed.Surface is not (GroundBed.Kind.None or GroundBed.Kind.Shallow or GroundBed.Kind.Rock or GroundBed.Kind.Mud))
                loose=Mathf.Clamp01(1.4f*bed.Give*bed.Give*Mathf.InverseLerp(.80f,.30f,bed.Dark));
            snow=bed.Surface==GroundBed.Kind.Snow?1:0;
            loose*=1-Mathf.Clamp01(game.weather.LocalAir.Rain*8);
            var point=game.Rotation*hit.point;
            var tint=CrashPlume.Tint(OceanWorld.World,game.Latitude*OceanWorld.Radius+point.x,game.SurfaceAngle*OceanWorld.Radius+point.z,0);
            // Fine dust is paler than the bed it comes from.
            tint=Color.Lerp(tint,Color.white,.20f)*2.2f;
            powder.SetVector("_Powder",new Vector4(tint.r,tint.g,tint.b,.8f*(1-snow)));
        }

        internal void Tick(float slip,float dt)
        {
            if(!(dt>0)) return;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var root=ride.Root;
            float pace=Mathf.Abs(ride.Speed);
            if(OceanWorld.HasAir(OceanWorld.World) && ride.Riding && !ride.Loose && !ride.InAir && ride.Depth<=0 && pace+slip>1.2f)
            {
                Ready();
                look-=dt;
                if(look<=0) { look=.15f; Feel(root.TransformPoint(0,0,-ride.Spec.HalfBase),up); }
                owed=Mathf.Min(4,owed+dt*loose*(3.2f*Mathf.Min(9,pace)+7*slip));
                for(;owed>=1;owed--)
                {
                    wheel=(wheel+1)%ride.Spec.Wheels.Length;
                    var w=ride.Spec.Wheels[wheel];
                    if(w.Drive<=0 || count==Most) continue;
                    var at=root.TransformPoint(w.X+Random.Range(-.08f,.08f),.10f,w.Z-w.Radius*.7f);
                    // Dragged along a little, then left hanging behind.
                    var v=root.forward*(ride.Speed*.16f)+up*Random.Range(.25f,.8f)+root.right*(Mathf.Sign(w.X)*Random.Range(0,.4f));
                    puffs[count++]=new Puff { p=at,v=v,life=Random.Range(1.3f,2.6f),size=Random.Range(.45f,.85f),seed=Random.value,snow=snow,
                        load=Mathf.Clamp01(.10f+.07f*Mathf.Min(9,pace)*loose) };
                }
            }
            if(!cloud) return;
            var wind=Quaternion.Inverse(game.Rotation)*game.weather.LocalAir.Wind*.35f;
            for(int i=count-1;i>=0;i--)
            {
                ref var puff=ref puffs[i];
                puff.age+=dt;
                if(puff.age>=puff.life) { puff=puffs[--count]; continue; }
                puff.v+=(wind+up*.06f-puff.v)*(1-Mathf.Exp(-1.9f*dt));
                puff.p+=puff.v*dt;
            }
            for(int i=0;i<count;i++)
            {
                ref var puff=ref puffs[i];
                float t=puff.age/puff.life;
                drawn[i]=new ParticleSystem.Particle
                {
                    position=puff.p,rotation=puff.seed*360+puff.age*(puff.seed-.5f)*30,startSize=puff.size*(.5f+1.9f*(1-Mathf.Exp(-puff.age*1.3f))),
                    startLifetime=puff.life,remainingLifetime=puff.life-puff.age,
                    startColor=new Color(puff.seed,t,puff.snow,puff.load*Mathf.Clamp01(t*18)*Mathf.Pow(1-t,1.3f))
                };
            }
            if(count>0 && !cloud.isPlaying) cloud.Play(false);
            cloud.SetParticles(drawn,count);
            if(count==0 && cloud.isPlaying) cloud.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        internal void Dispose()
        {
            if(cloud) Object.Destroy(cloud.gameObject);
            if(powder) Object.Destroy(powder);
        }
    }
}
