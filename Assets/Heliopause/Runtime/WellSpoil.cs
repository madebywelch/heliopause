using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // What one sees of the hole from outside: mud pressed up round the seal, the rock
    // that falls from the chute, the heap it makes, and dust. It belongs to the ground
    // and not to the ship, so everything is kept in metres east, up and north of the hole.
    internal sealed class WellSpoil : System.IDisposable
    {
        // Keep the loose heap below the mouth until the chute folds away.
        const float Tallest=.42f, Reach=130;
        const float Cell=.5f, Grass=.015f;
        const int Side=15, Around=48, HeapRings=18, PanRings=26, Most=48, Falling=36, Stones=70;

        struct Puff { internal Vector3 p,v; internal float age,life,size,load,seed; }

        readonly Puff[] puffs=new Puff[Most];
        readonly ParticleSystem.Particle[] drawn=new ParticleSystem.Particle[Most];
        readonly float[] bed=new float[Side*Side];
        readonly RaycastHit[] hits=new RaycastHit[16];
        readonly Matrix4x4[] fall=new Matrix4x4[Falling], stones=new Matrix4x4[Stones];
        readonly Vector3[] rest=new Vector3[Stones];
        Place hole;
        Vector3 chute;
        bool here,surveyed,recovered;
        float shownHeap,shownPan,retry,owed,clock,crest;
        int count;
        Color cover;
        Mesh heap,pan;
        Material rock,mud,powder,chips;
        ParticleSystem cloud;

        // Metres drilled that the heap already holds.
        internal float Depth { get; private set; }

        internal bool At(in Place spot) => here && !recovered && spot.World==hole.World &&
            System.Math.Abs(spot.East-hole.East)<1 && System.Math.Abs(spot.North-hole.North)<1;

        internal void Begin(in Place at,Vector3 mouth,Color ground)
        {
            if(At(at)) return;
            pans.Remove(this);
            (hole,chute,cover,here,surveyed)=(at,mouth,ground,true,false);
            recovered=false;
            Depth=shownHeap=shownPan=retry=0;
            count=0;
            if(!heap)
            {
                var shader=Resources.Load<Shader>("BoreGround");
                (rock,mud,powder)=(new Material(shader),new Material(shader),new Material(Resources.Load<Shader>("JetDust")));
                chips=new Material(Resources.Load<Shader>("PackedSoil")) { enableInstancing=true };
                (heap,pan)=(Disc("Broken rock",HeapRings),Disc("Pressed mud",PanRings));
            }
            mud.SetVector("_Tint",CrashPlume.Lit(ground));
        }

        // New rock slides down over the old, so the heap soon has the colour of what comes up.
        internal void Add(float depth,Color tint)
        {
            cover=Color.Lerp(cover,tint,1-Mathf.Exp(-(depth-Depth)/(.4f+.12f*depth)));
            Depth=depth;
        }

        static Mesh Disc(string name,int rings)
        {
            var mesh=new Mesh { name=name };
            mesh.MarkDynamic();
            var faces=new int[(rings*2-1)*Around*3];
            int f=0;
            for(int i=0;i<Around;i++)
            {
                int j=(i+1)%Around;
                (faces[f++],faces[f++],faces[f++])=(0,1+j,1+i);
                for(int r=0;r<rings-1;r++)
                {
                    int a=1+r*Around;
                    (faces[f++],faces[f++],faces[f++])=(a+i,a+j,a+Around+i);
                    (faces[f++],faces[f++],faces[f++])=(a+j,a+Around+j,a+Around+i);
                }
            }
            mesh.vertices=new Vector3[1+rings*Around];
            mesh.triangles=faces;
            return mesh;
        }

        // The ground under her does not change while she stands, so ask once.
        bool Survey(Vector3 origin,Quaternion turn)
        {
            var up=turn*Vector3.up;
            for(int i=0;i<bed.Length;i++)
            {
                var from=origin+turn*new Vector3((i%Side-Side/2)*Cell,1,(i/Side-Side/2)*Cell);
                int n=Physics.RaycastNonAlloc(from+up*3,-up,hits,8,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                float best=float.PositiveInfinity;
                for(int k=0;k<n;k++) if(hits[k].distance<best && GroundBed.Terrain(hits[k].collider)) best=hits[k].distance;
                if(best==float.PositiveInfinity) return false;
                bed[i]=4-best;
            }
            return true;
        }

        float Ground(float x,float z)
        {
            x=Mathf.Clamp(x/Cell+Side/2,0,Side-1.001f);
            z=Mathf.Clamp(z/Cell+Side/2,0,Side-1.001f);
            int i=(int)x+(int)z*Side;
            return Mathf.Lerp(Mathf.Lerp(bed[i],bed[i+1],x%1),Mathf.Lerp(bed[i+Side],bed[i+Side+1],x%1),z%1);
        }

        static float Noise(float x,float z,float seed) => 2*Mathf.PerlinNoise(x+seed+97,z+61)-1;

        // The terrain takes over the heap. The seal still left its mark.
        internal void Recover() => recovered=true;

        void Heap()
        {
            float volume=Drilling.HeapVolume(Depth), slope=Mathf.Tan(GroundField.Heap);
            float tall=Mathf.Min(Tallest,Mathf.Pow(3*slope*slope*volume/Mathf.PI,1/3f));
            float radius=Mathf.Sqrt(3*volume/(Mathf.PI*tall));
            float High(float x,float z)
            {
                float r=Mathf.Sqrt(x*x+z*z)*(1+.18f*Noise(x*1.7f,z*1.7f,5))/radius;
                return tall*(1-r)+.03f*Noise(x*9,z*9,3)*Mathf.Clamp01(3*(1-r));
            }
            Shape(heap,HeapRings,chute,1.25f*radius,High,(x,z)=>new Vector2(High(x,z)*2,0));
            crest=Ground(chute.x,chute.z)+tall;
            for(int i=0;i<Stones;i++)
            {
                float r=1.12f*radius*Mathf.Sqrt((i+.5f)/Stones), a=i*2.39996f, x=r*Mathf.Cos(a), z=r*Mathf.Sin(a);
                rest[i]=new Vector3(chute.x+x,Ground(chute.x+x,chute.z+z)+Mathf.Max(0,High(x,z)),chute.z+z);
            }
            shownHeap=Depth;
        }

        // A pan outlasts recovery, but only until this rig drills elsewhere or goes away.
        static readonly System.Collections.Generic.List<WellSpoil> pans=new();
        internal static bool HasMud => pans.Count>0;
        float mudWidth;

        static float MudRadius(float x,float z) => Mathf.Sqrt(x*x+z*z)*(1+.16f*Noise(x*.9f,z*.9f,7));

        internal static bool Muddy(int world,double east,double north,float half=0)
        {
            foreach(var pan in pans)
            {
                if(pan.hole.World!=world) continue;
                float reach=half+pan.mudWidth*1.2f;
                float x=(float)(east-pan.hole.East);
                if(Mathf.Abs(x)>reach) continue;
                float z=(float)System.Math.IEEERemainder(north-pan.hole.North,2*System.Math.PI*OceanWorld.RadiusOf(world));
                if(Mathf.Abs(z)>reach) continue;
                // A patch only needs a bounds test. Check each root against the actual lip.
                if(half>0 || MudRadius(x,z)<=pan.mudWidth) return true;
            }
            return false;
        }

        // The seal is pushed into the ground with 45 kN, and water from the hole comes up beside it.
        void Pan()
        {
            float grown=1-Mathf.Exp(-Depth/2.5f), wide=1.1f+1.1f*grown;
            float High(float x,float z)
            {
                float r=MudRadius(x,z);
                float ridge=Mathf.Max(0,1-Mathf.Abs(r-.95f)/.30f);
                return Grass+grown*(.11f*ridge*(1+.9f*Noise(x*4,z*4,1))+.02f*Noise(x*7,z*7,2))-.05f*Mathf.Clamp01((r-wide+.3f)/.3f);
            }
            Shape(pan,PanRings,default,wide*1.2f,High,(x,z)=>
            {
                float r=MudRadius(x,z);
                return new Vector2(wide-r,Mathf.Clamp01(3*(wide-r))*grown);
            });
            if(shownPan==0) pans.Add(this);
            mudWidth=wide;
            shownPan=Depth;
        }

        void Shape(Mesh mesh,int rings,Vector3 middle,float radius,System.Func<float,float,float> high,System.Func<float,float,Vector2> state)
        {
            var points=new Vector3[1+rings*Around];
            var states=new Vector2[points.Length];
            for(int i=0;i<points.Length;i++)
            {
                float r=i==0 ? 0 : radius*(1+(i-1)/Around)/rings, a=(i-1)%Around*2*Mathf.PI/Around;
                float x=r*Mathf.Cos(a), z=r*Mathf.Sin(a);
                points[i]=new Vector3(middle.x+x,Ground(middle.x+x,middle.z+z)+high(x,z),middle.z+z);
                states[i]=state(x,z);
            }
            mesh.vertices=points;
            mesh.uv=states;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        internal void Show(Expedition game,Mesh clod,bool cutting,float hard,float dt)
        {
            if(!here || !SystemInfo.supportsInstancing) return;
            if(game.InOrbit || !CrewCoordinates.Relative(game.WellFrame,hole,out var origin,out var turn) ||
                (origin-game.eyes.transform.position).sqrMagnitude>Reach*Reach)
            {
                count=0;
                Dust(default,Quaternion.identity);
                return;
            }
            if(!surveyed)
            {
                retry-=dt;
                if(retry>0) return;
                retry=.5f;
                surveyed=Survey(origin,turn);
                if(!surveyed) return;
            }
            if(Depth<=0) return;
            if(shownPan==0 || Depth-shownPan>.1f && shownPan<12) Pan();
            var place=Matrix4x4.TRS(origin,turn,Vector3.one);
            Graphics.RenderMesh(new RenderParams(mud) { receiveShadows=true },pan,0,place);
            if(!recovered) ShowHeap(game,clod,place,cutting,dt);
            Drift(game,cutting,hard,dt);
            Dust(origin,turn);
        }

        void ShowHeap(Expedition game,Mesh clod,Matrix4x4 place,bool cutting,float dt)
        {
            if(shownHeap==0 || Depth-shownHeap>.04f) Heap();
            var lit=CrashPlume.Lit(cover);
            rock.SetVector("_Tint",lit);
            chips.SetVector("_Tint",lit);
            Graphics.RenderMesh(new RenderParams(rock) { receiveShadows=true },heap,0,place);
            var loose=new RenderParams(chips) { shadowCastingMode=ShadowCastingMode.Off };
            for(int i=0;i<Stones;i++)
                stones[i]=place*Matrix4x4.TRS(rest[i],Quaternion.Euler(i*47,i*83,i*31),Vector3.one*(.025f+.011f*(i%6)));
            Graphics.RenderMeshInstanced(loose,clod,0,stones);
            if(cutting)
            {
                clock+=dt;
                float drop=Mathf.Max(.05f,chute.y-crest), time=Mathf.Sqrt(2*drop/Orbit.GravityAt(game.Altitude));
                for(int i=0;i<Falling;i++)
                {
                    float t=Mathf.Repeat(clock/time*(.8f+.05f*(i%5))+i*.618f,1), a=i*2.4f, r=.055f*Mathf.Sqrt((i%9+1)/9f)*(1+1.1f*t);
                    var p=chute+new Vector3(r*Mathf.Cos(a),-drop*t*t,r*Mathf.Sin(a));
                    fall[i]=place*Matrix4x4.TRS(p,Quaternion.Euler(i*31,t*400,i*73),Vector3.one*(.018f+.007f*(i%5)));
                }
                Graphics.RenderMeshInstanced(loose,clod,0,fall);
            }
        }

        void Drift(Expedition game,bool cutting,float hard,float dt)
        {
            if(!(dt>0)) return;
            var air=game.weather.LocalAir;
            // Rock makes powder. Soil comes up damp, and rain lays all of it.
            owed=cutting ? owed+dt*(4+6*hard)*(1-Mathf.Clamp01(air.Rain*8)) : 0;
            for(;owed>=1;owed--)
            {
                if(count==Most) continue;
                bool atSeal=Random.value<.35f;
                float a=Random.value*2*Mathf.PI, r=atSeal ? .75f : .15f;
                var way=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var at=(atSeal ? new Vector3(0,Ground(0,0)+.15f,0) : new Vector3(chute.x,crest+.08f,chute.z))+way*r;
                puffs[count++]=new Puff { p=at,v=way*Random.Range(.3f,1.3f)+Vector3.up*Random.Range(.05f,.4f),life=Random.Range(2.6f,4.6f),
                    size=Random.Range(.6f,1.2f),seed=Random.value,load=(.05f+.08f*hard)*Random.Range(.7f,1.2f) };
            }
            // Under the belly she stands in the way of the wind.
            var wind=air.Wind*.18f;
            for(int i=count-1;i>=0;i--)
            {
                ref var puff=ref puffs[i];
                puff.age+=dt;
                if(puff.age>=puff.life) { puff=puffs[--count]; continue; }
                puff.v+=(wind+Vector3.up*.05f-puff.v)*(1-Mathf.Exp(-1.6f*dt));
                puff.p+=puff.v*dt;
            }
            var pale=Color.Lerp(cover,Color.white,.12f)*1.7f;
            powder.SetVector("_Powder",new Vector4(pale.r,pale.g,pale.b,.8f));
            // Her lamps stand right over the hole.
            bool night=game.weather.daylight.intensity<2.5f && game.systems.IsOn("Porch");
            powder.SetVector("_Lamp",night ? new Vector4(.16f,.13f,.09f,0) : default);
        }

        void Dust(Vector3 origin,Quaternion turn)
        {
            if(count==0)
            {
                if(cloud && cloud.isPlaying) cloud.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            if(!cloud)
            {
                var go=new GameObject("Dust at the well") { layer=LayerMask.NameToLayer("TransparentFX") };
                cloud=go.AddComponent<ParticleSystem>();
                cloud.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var emission=cloud.emission;
                emission.enabled=false;
                var main=cloud.main;
                main.maxParticles=Most;
                main.playOnAwake=false;
                main.simulationSpace=ParticleSystemSimulationSpace.World;
                main.simulationSpeed=0;
                var draw=go.GetComponent<ParticleSystemRenderer>();
                draw.sharedMaterial=powder;
                draw.shadowCastingMode=ShadowCastingMode.Off;
                draw.sortMode=ParticleSystemSortMode.Distance;
                draw.maxParticleSize=.6f;
            }
            for(int i=0;i<count;i++)
            {
                ref var puff=ref puffs[i];
                float t=puff.age/puff.life;
                drawn[i]=new ParticleSystem.Particle
                {
                    position=origin+turn*puff.p,rotation=puff.seed*360+puff.age*(puff.seed-.5f)*30,
                    startSize=puff.size*(.5f+1.9f*(1-Mathf.Exp(-puff.age))),
                    startLifetime=puff.life,remainingLifetime=puff.life-puff.age,
                    startColor=new Color(puff.seed,t,0,puff.load*Mathf.Clamp01(t*10)*Mathf.Pow(1-t,1.2f))
                };
            }
            if(!cloud.isPlaying) cloud.Play(false);
            cloud.SetParticles(drawn,count);
        }

        public void Dispose()
        {
            pans.Remove(this);
            if(cloud) Object.Destroy(cloud.gameObject);
            foreach(var thing in new Object[]{heap,pan,rock,mud,powder,chips}) if(thing) Object.Destroy(thing);
        }
    }
}
