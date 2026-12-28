using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // What the work of one robot throws into the air and leaves on the plate:
    // the arc and its light, sparks, beads that glow until they are cold, and
    // dust from belts and plates.
    internal sealed class RobotFire
    {
        const int Beads=4, Most=48;
        const float Cold=9;
        struct Seam { internal Transform Root; internal Renderer Strip; internal float Since,Length,Front,Pace; internal bool On,Panel; }
        struct Puff { internal Vector3 p,v; internal float age,life,size,load,seed,snow; }

        readonly Expedition game;
        readonly Transform parent;
        readonly Seam[] seams=new Seam[Beads];
        readonly Puff[] puffs=new Puff[Most];
        readonly ParticleSystem.Particle[] drawn=new ParticleSystem.Particle[Most];
        int seam=-1,count;
        bool struck;
        Material spark,arc,heat,powder;
        Mesh disc,strip;
        Transform flash;
        Light glow;
        ParticleSystem sparks,cloud;
        Transform floor;
        float owed,felt,loose,snow;
        static readonly int Heat=Shader.PropertyToID("_Heat"), Arc=Shader.PropertyToID("_Arc");
        MaterialPropertyBlock block;

        internal bool Burning { get; private set; }

        internal RobotFire(Transform parent,Expedition game) => (this.parent,this.game)=(parent,game);

        static Mesh Quad(string name,bool flat)
        {
            var m=new Mesh{name=name};
            m.vertices=flat?new Vector3[]{new(-.045f,.0012f,0),new(.045f,.0012f,0),new(-.045f,.0012f,1),new(.045f,.0012f,1)}:
                new Vector3[]{new(-.1f,-.1f,0),new(.1f,-.1f,0),new(-.1f,.1f,0),new(.1f,.1f,0)};
            m.uv=new Vector2[]{new(0,0),new(1,0),new(0,1),new(1,1)};
            m.triangles=new[]{0,2,1,1,2,3};
            m.bounds=new Bounds(Vector3.zero,Vector3.one*2);
            return m;
        }

        ParticleSystem Make(string name,Material material,int most)
        {
            var go=new GameObject(name) { layer=LayerMask.NameToLayer("TransparentFX") };
            go.transform.SetParent(game?game.weather.transform:parent,false);
            var made=go.AddComponent<ParticleSystem>();
            made.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var emission=made.emission;
            emission.enabled=false;
            var main=made.main;
            main.playOnAwake=false;
            main.maxParticles=most;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            var draw=go.GetComponent<ParticleSystemRenderer>();
            draw.sharedMaterial=material;
            draw.shadowCastingMode=ShadowCastingMode.Off;
            return made;
        }

        void Ready()
        {
            if(arc) return;
            block=new MaterialPropertyBlock();
            var shader=Resources.Load<Shader>("RobotGlow");
            arc=new Material(shader);
            heat=new Material(shader);
            heat.SetFloat("_Flat",1);
            disc=Quad("Arc",false);
            strip=Quad("Heat of a bead",true);
            Transform Item(string name,Mesh mesh,Material material)
            {
                var t=new GameObject(name){layer=LayerMask.NameToLayer("TransparentFX")}.transform;
                t.SetParent(parent,false);
                t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                var draw=t.gameObject.AddComponent<MeshRenderer>();
                draw.sharedMaterial=material;
                draw.shadowCastingMode=ShadowCastingMode.Off;
                t.gameObject.SetActive(false);
                return t;
            }
            flash=Item("Arc",disc,arc);
            for(int i=0;i<Beads;i++)
            {
                var bead=Item("Fresh bead",RobotKit.Bead,RobotKit.Coat(9));
                var over=Item("Heat",strip,heat);
                over.SetParent(bead,false);
                over.gameObject.SetActive(true);
                seams[i]=new Seam{Root=bead,Strip=over.GetComponent<Renderer>()};
            }
            glow=new GameObject("Light of the arc").AddComponent<Light>();
            glow.transform.SetParent(parent,false);
            glow.type=LightType.Point;
            glow.range=9;
            glow.color=new Color(.72f,.84f,1);
            glow.enabled=false;
            spark=new Material(Resources.Load<Shader>("Spark"));
            sparks=Make("Sparks of the torch",spark,420);
            var hot=sparks.main;
            hot.gravityModifier=.75f;
            var streak=sparks.GetComponent<ParticleSystemRenderer>();
            streak.renderMode=ParticleSystemRenderMode.Stretch;
            streak.velocityScale=.022f;
            streak.lengthScale=1.4f;
            floor=new GameObject("Where sparks land").transform;
            floor.SetParent(parent,false);
            var land=sparks.collision;
            land.enabled=true;
            land.type=ParticleSystemCollisionType.Planes;
            land.AddPlane(floor);
            land.bounce=.42f;
            land.dampen=.35f;
            land.lifetimeLoss=.12f;
            land.radiusScale=.2f;
        }

        // Points in the frame of the parent. Front is how much of the bead is drawn, pace how much more a second.
        internal void Weld(bool lit,bool panel,Vector3 from,Vector3 to,float front,float pace,float dt)
        {
            Burning=lit;
            if(lit)
            {
                Ready();
                var way=to-from;
                float length=Max(.02f,way.magnitude);
                if(!struck)
                {
                    // One that starts where the last began is the same bead, seen again after a while.
                    seam=(seam+1)%Beads;
                    seams[seam].On=true;
                    seams[seam].Panel=panel;
                    seams[seam].Root.gameObject.SetActive(true);
                }
                ref var s=ref seams[seam];
                (s.Since,s.Length,s.Front,s.Pace)=(0,length,Max(.01f,front),pace);
                s.Root.localPosition=from;
                s.Root.localRotation=Quaternion.LookRotation(way,Vector3.up);
                s.Root.localScale=new(1,1,length*s.Front);
                var at=from+way*front;
                flash.localPosition=at+new Vector3(0,.006f,0);
                floor.localPosition=at+new Vector3(0,.004f,0);
                float t=Time.time, flicker=.70f+.30f*PerlinNoise1D(t*41)-(PerlinNoise1D(t*13+7)>.74f?.28f:0);
                block.Clear();
                block.SetVector(Arc,new(.20f+.08f*flicker,flicker,0,0));
                flash.GetComponent<Renderer>().SetPropertyBlock(block);
                glow.transform.localPosition=at+new Vector3(0,.10f,0);
                glow.intensity=2.1f*flicker;
                Throw(at,way.normalized,dt*flicker);
            }
            if(arc && struck!=lit)
            {
                flash.gameObject.SetActive(lit);
                glow.enabled=lit;
            }
            struck=lit;
            for(int i=0;i<Beads && arc;i++)
            {
                ref var s=ref seams[i];
                if(!s.On) continue;
                if(i!=seam || !lit) s.Since+=dt;
                if(s.Since>Cold || s.Panel && !lit)
                {
                    s.On=false;
                    s.Root.gameObject.SetActive(false);
                    continue;
                }
                block.Clear();
                block.SetVector(Heat,new(s.Front,s.Pace,s.Since,s.Length*s.Front));
                s.Strip.SetPropertyBlock(block);
            }
        }

        void Throw(Vector3 at,Vector3 along,float dt)
        {
            var world=parent.TransformPoint(at);
            for(owed+=dt*340;owed>=1;owed--)
            {
                // Most fly low and away from the bead, some spray up.
                float a=Random.value*2*PI, climb=Random.value;
                climb*=climb;
                var way=new Vector3(Cos(a),.12f+1.5f*climb,Sin(a))-along*.35f;
                float speed=Random.Range(.5f,1)*Random.Range(1,3.4f), life=Random.Range(.22f,.95f);
                sparks.Emit(new ParticleSystem.EmitParams
                {
                    position=world,velocity=parent.TransformDirection(way.normalized)*speed,startLifetime=life,startSize=Random.Range(.005f,.012f),
                    startColor=Color.Lerp(new Color(1,.42f,.10f),new Color(1,.80f,.46f),Random.value)
                },1);
            }
            if(!sparks.isPlaying) sparks.Play(false);
        }

        // A low ridge of loose earth rolls ahead of the cutting edge.
        // One small mesh per active blade, scaled by the measured load.
        Mesh ridge;
        Material earth;
        Transform load;
        internal (Transform at,Bounds box) Spoil => load && load.gameObject.activeInHierarchy?(load,ridge.bounds):default;
        internal void Push(Transform hull,float litres)
        {
            if(litres<=0)
            {
                if(load && load.gameObject.activeSelf) load.gameObject.SetActive(false);
                return;
            }
            if(!load)
            {
                earth=new Material(Resources.Load<Shader>("PackedSoil"));
                ridge=new Mesh { name="Earth against the blade" };
                System.Collections.Generic.List<Vector3> points=new(), normals=new();
                var triangles=new System.Collections.Generic.List<int>();
                for(int i=-4;i<=4;i++)
                {
                    float taper=1-.023f*i*i;
                    var center=new Vector3(.088f*i,.044f*taper,.095f+.018f*Sin(4*i));
                    Rubble.Lump(points,normals,triangles,center,Quaternion.Euler(0,29*i,0),
                        new Vector3(.105f,.11f,.128f)*taper,OceanWorld.World,71+i);
                    Rubble.Lump(points,normals,triangles,center+new Vector3(-.026f,-.017f,.092f),Quaternion.identity,
                        new Vector3(.056f,.044f,.055f)*taper,OceanWorld.World,120+i);
                }
                ridge.SetVertices(points);
                ridge.SetNormals(normals);
                ridge.SetTriangles(triangles,0);
                load=new GameObject("Earth against the blade").transform;
                load.SetParent(hull,false);
                load.localPosition=Vector3.forward*BladePush.Reach;
                load.gameObject.AddComponent<MeshFilter>().sharedMesh=ridge;
                load.gameObject.AddComponent<MeshRenderer>().sharedMaterial=earth;
                var offset=game.Rotation*hull.position;
                earth.SetVector("_Tint",CrashPlume.Lit(CrashPlume.Tint(OceanWorld.World,
                    game.Latitude*OceanWorld.Radius+offset.x,game.SurfaceAngle*OceanWorld.Radius+offset.z,0)));
            }
            if(!load.gameObject.activeSelf) load.gameObject.SetActive(true);
            load.localScale=Vector3.one*Pow(litres/20f,1/3f);
        }

        // A breath of dust from one spot, world metres.
        internal void Raise(Vector3 at,Vector3 way,float size,float load)
        {
            if(!game || count==Most || loose<=.05f || !OceanWorld.HasAir(OceanWorld.World)) return;
            puffs[count++]=new Puff{p=at,v=way,life=Random.Range(1.1f,2.3f),size=size*Random.Range(.7f,1.2f),seed=Random.value,snow=snow,load=Clamp01(load*loose)};
        }

        // What lies under it, asked now and then.
        internal bool Feel(in RaycastHit hit,float dt)
        {
            felt-=dt;
            if(!game || felt>0) return false;
            felt=.4f;
            loose=snow=0;
            if(!GroundBed.Terrain(hit.collider)) return true;
            var bed=GroundBed.Read(game,hit);
            if(bed.Surface is not (GroundBed.Kind.None or GroundBed.Kind.Shallow or GroundBed.Kind.Rock or GroundBed.Kind.Mud))
                loose=Clamp01(1.4f*bed.Give*bed.Give*InverseLerp(.80f,.30f,bed.Dark));
            snow=bed.Surface==GroundBed.Kind.Snow?1:0;
            loose*=1-Clamp01(game.weather.LocalAir.Rain*8);
            var point=game.Rotation*hit.point;
            var tint=CrashPlume.Tint(OceanWorld.World,game.Latitude*OceanWorld.Radius+point.x,game.SurfaceAngle*OceanWorld.Radius+point.z,0);
            RobotKit.Dust(snow>0?new Color(.62f,.68f,.74f):tint);
            tint=Color.Lerp(tint,Color.white,.20f)*2.2f;
            if(!powder)
            {
                powder=new Material(Resources.Load<Shader>("JetDust"));
                cloud=Make("Dust of a robot",powder,Most);
                var main=cloud.main;
                main.simulationSpeed=0;
                var draw=cloud.GetComponent<ParticleSystemRenderer>();
                draw.sortMode=ParticleSystemSortMode.Distance;
                draw.maxParticleSize=.4f;
            }
            powder.SetVector("_Powder",new Vector4(tint.r,tint.g,tint.b,.8f*(1-snow)));
            return true;
        }

        internal void Drift(float dt)
        {
            if(!cloud || count==0 && !cloud.isPlaying) return;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var wind=Quaternion.Inverse(game.Rotation)*game.weather.LocalAir.Wind*.35f;
            for(int i=count-1;i>=0;i--)
            {
                ref var puff=ref puffs[i];
                puff.age+=dt;
                if(puff.age>=puff.life) { puff=puffs[--count]; continue; }
                puff.v+=(wind+up*.05f-puff.v)*(1-Exp(-2.4f*dt));
                puff.p+=puff.v*dt;
            }
            for(int i=0;i<count;i++)
            {
                ref var puff=ref puffs[i];
                float t=puff.age/puff.life;
                drawn[i]=new ParticleSystem.Particle
                {
                    position=puff.p,rotation=puff.seed*360+puff.age*(puff.seed-.5f)*30,startSize=puff.size*(.45f+1.6f*(1-Exp(-puff.age*1.5f))),
                    startLifetime=puff.life,remainingLifetime=puff.life-puff.age,
                    startColor=new Color(puff.seed,t,puff.snow,puff.load*Clamp01(t*14)*Pow(1-t,1.3f))
                };
            }
            if(count>0 && !cloud.isPlaying) cloud.Play(false);
            cloud.SetParticles(drawn,count);
            if(count==0 && cloud.isPlaying) cloud.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        // Nobody sees or hears it for now.
        internal void Quiet()
        {
            if(arc)
            {
                flash.gameObject.SetActive(false);
                glow.enabled=false;
                for(int i=0;i<Beads;i++)
                {
                    seams[i].On=false;
                    seams[i].Root.gameObject.SetActive(false);
                }
                sparks.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            struck=Burning=false;
            count=0;
            if(cloud) cloud.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        internal void Dispose()
        {
            if(cloud) Object.Destroy(cloud.gameObject);
            if(sparks) Object.Destroy(sparks.gameObject);
            if(flash) Object.Destroy(flash.gameObject);
            if(glow) Object.Destroy(glow.gameObject);
            if(floor) Object.Destroy(floor.gameObject);
            foreach(var s in seams) if(s.Root) Object.Destroy(s.Root.gameObject);
            foreach(var item in new Object[]{spark,arc,heat,powder,disc,strip,earth,ridge}) if(item) Object.Destroy(item);
        }
    }
}
