using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Store the cloud in planetary tangent metres. Banking rotates the hull
    // underneath suspended sediment, while accelerating leaves it behind.
    sealed class JetDust
    {
        const int WashCapacity=128, PerFoot=28;
        const int Capacity=WashCapacity+4*PerFoot;
        struct Parcel
        {
            public Vector3 p,velocity,normal;
            public float age,life,energy,seed,size,snow;
        }
        readonly Parcel[] cloud=new Parcel[Capacity];
        readonly ParticleSystem.Particle[] particles=new ParticleSystem.Particle[Capacity];
        readonly System.Random random=new(78139);
        readonly SeaState tide=new();
        ParticleSystem motes;
        Material sediment;
        int world=-1;
        double latitude,longitude;
        float altitude;
        bool sampled;
        public int Count { get; private set; }
        public int Emitted { get; private set; }

        public void Initialize(Transform owner)
        {
            var shader=Resources.Load<Shader>("JetDust");
            if(!shader || !shader.isSupported)
            {
                if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
                    Debug.LogError("JetDust shader missing or unsupported. Dry exhaust wash unavailable.",owner);
                return;
            }
            sediment=new Material(shader);
            var go=new GameObject("Entrained ground dust");
            go.transform.SetParent(owner,false);
            motes=go.AddComponent<ParticleSystem>();
            motes.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var emission=motes.emission;
            emission.enabled=false;
            var main=motes.main;
            main.maxParticles=Capacity;
            main.playOnAwake=false;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.simulationSpeed=0;
            var draw=go.GetComponent<ParticleSystemRenderer>();
            draw.sharedMaterial=sediment;
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.sortMode=ParticleSystemSortMode.Distance;
            draw.maxParticleSize=1;
            go.layer=LayerMask.NameToLayer("TransparentFX");
        }

        public void Advance(Expedition game,float dt)
        {
            sampled=false;
            var air=game.weather.Airflow;
            var travel=new Vector3((float)((game.Latitude-latitude)*OceanWorld.Radius),
                game.Local.Position.y-altitude,
                (float)(System.Math.IEEERemainder(game.SurfaceAngle-longitude,System.Math.PI*2)*
                    OceanWorld.Radius*System.Math.Cos(game.Latitude)));
            if(world!=OceanWorld.World || game.InOrbit || travel.sqrMagnitude>1600) Count=0;
            world=OceanWorld.World;
            latitude=game.Latitude;
            longitude=game.SurfaceAngle;
            altitude=game.Local.Position.y;
            // The gusts that lift dust are the same everywhere, its weight is not.
            float settle=Orbit.GravityAt(altitude)/1.8f;
            for(int i=Count-1;i>=0;i--)
            {
                ref var puff=ref cloud[i];
                puff.age+=dt*(1+air.Rain*3);
                if(puff.age>=puff.life || puff.p.sqrMagnitude>60*60)
                {
                    puff=cloud[--Count];
                    continue;
                }
                if(puff.normal!=Vector3.zero)
                {
                    // Ground friction slows the sheet. Only the wind along the slope carries it.
                    var drift=Vector3.ProjectOnPlane(air.Wind,puff.normal)*.12f;
                    puff.velocity=Vector3.Lerp(puff.velocity,drift,1-Mathf.Exp(-3.2f*dt));
                    puff.p+=puff.velocity*dt-travel;
                    continue;
                }
                float drag=1-Mathf.Exp(-dt*(.75f+puff.seed));
                puff.velocity+=drag*(air.Wind*.65f-puff.velocity);
                float old=puff.age/puff.life;
                puff.velocity.y+=dt*1.2f*(1-old-old*settle);
                puff.p+=puff.velocity*dt-travel;
            }
        }

        // The caller already traced the actual exhaust cone. Keep the existing
        // wet spray wherever a breaker or rainfall has wetted the contact.
        public bool Raise(Expedition game,RaycastHit hit,Vector3 tangent,float power)
        {
            var air=game.weather.Airflow;
            if(!motes || air.Rain>=.10f || game.InOrbit || hit.collider.name is not
                ("Tide pools" or "Lava benches" or "Fractured basalt" or "Ocean island")) return false;
            if(!sampled)
            {
                tide.Sample(latitude*OceanWorld.Radius,longitude*OceanWorld.Radius,air,air.SeaTime);
                sampled=true;
            }
            var p=game.Rotation*hit.point;
            float dry=p.y+altitude+OpenOcean.Draft-tide.Surface(p);
            if(dry<.09f) return false;
            float strength=power*Mathf.InverseLerp(.09f,.55f,dry)*(1-air.Rain*10)/
                (1+.012f*hit.distance*hit.distance);
            if(strength<.018f || Count>=WashCapacity) return true;
            float seed=(float)random.NextDouble();
            float energy=Mathf.Sqrt(strength);
            var normal=game.Rotation*hit.normal;
            var flow=game.Rotation*tangent;
            cloud[Count++]=new Parcel{
                p=p+normal*.07f,
                velocity=flow*((6+7*seed)*energy)+normal*((.6f+4*seed*seed)*energy),
                life=1.25f+seed*1.6f+energy*.65f, seed=seed, energy=energy, size=1
            };
            Emitted++;
            return true;
        }

        internal void Sheet(Expedition game,Vector3 foot,Vector3 normal,float strength,float loose)
        {
            if(!motes || loose<=0) return;
            var up=game.Rotation*normal;
            var right=Vector3.Cross(up,Vector3.forward).normalized;
            var along=Vector3.Cross(right,up);
            var centre=game.Rotation*foot;
            float Sample() => (float)random.NextDouble();
            // Leave some grains close to the rim as the leading edge spreads.
            for(int i=0;i<PerFoot && Count<Capacity;i++)
            {
                float angle=(i+Sample())*(2*Mathf.PI/PerFoot);
                var way=right*Mathf.Cos(angle)+along*Mathf.Sin(angle);
                float speed=i%3==0 ? .8f : (6+11*Sample())*Mathf.Lerp(.65f,1,strength);
                cloud[Count++]=new Parcel {
                    p=centre+way*.28f+up*(.09f+.11f*Sample()), normal=up, velocity=way*speed,
                    life=.85f+.55f*Sample(), seed=Sample(), energy=loose*(.8f+.6f*strength)
                };
            }
        }

        // One slow breath of dry grains or snow, pressed out from under a heavy edge.
        // Point and way are in the ship frame.
        internal void Breathe(Expedition game,Vector3 point,Vector3 way,float energy,float size,bool snow)
        {
            if(!motes || Count>=WashCapacity) return;
            float seed=(float)random.NextDouble();
            cloud[Count++]=new Parcel{ p=game.Rotation*point, velocity=game.Rotation*way,
                life=1.1f+seed*1.3f, seed=seed, energy=energy, size=size, snow=snow?1:0 };
        }

        public void Submit(Quaternion attitude)
        {
            if(!motes) return;
            if(Count==0)
            {
                if(motes.isPlaying) motes.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            if(!motes.isPlaying) motes.Play(false);
            var inverse=Quaternion.Inverse(attitude);
            for(int i=0;i<Count;i++)
            {
                ref var puff=ref cloud[i];
                float t=puff.age/puff.life;
                float fade=Mathf.SmoothStep(0,1,t*12)*Mathf.SmoothStep(1,0,t);
                particles[i]=new ParticleSystem.Particle{
                    position=inverse*puff.p, rotation=puff.seed*360+puff.age*(puff.seed-.5f)*43,
                    startSize=puff.size*(.48f+(1-Mathf.Exp(-puff.age*1.42f))*(1.75f+2.25f*puff.seed)),
                    startLifetime=puff.life, remainingLifetime=puff.life-puff.age,
                    startColor=new Color(puff.seed,t,puff.snow,.44f*puff.energy*fade)
                };
                if(puff.normal!=Vector3.zero)
                {
                    float spread=1-Mathf.Exp(-puff.age*7);
                    particles[i].rotation=(puff.seed-.5f)*8;
                    particles[i].startSize3D=new Vector3(.55f+spread*(2+1.5f*puff.seed),
                        .25f+spread*(.36f+.28f*puff.seed),1);
                }
            }
            motes.SetParticles(particles,Count);
        }

        public void Clear()
        {
            Count=0;
            if(motes) motes.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public void Dispose()
        {
            if(motes) Object.Destroy(motes.gameObject);
            if(sediment) Object.Destroy(sediment);
        }
    }
}
