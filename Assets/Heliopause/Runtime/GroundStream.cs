using System;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using Random=UnityEngine.Random;

namespace Heliopause
{
    // What flies between the ground and the nozzle, what the hose sounds like, and
    // the short way that the surface still has to go to where the record has it.
    // All of it is a picture. Nothing here decides or remembers anything.
    sealed class GroundStream : IDisposable
    {
        const int Most=1000, Puffs=90, Flashes=90;

        struct Grain
        {
            internal Vector3 ground, bend;
            internal float age, life, size, seed, swirl;
            internal bool rock, back;
            internal bool runs;         // Down a bank, from ground to bend
        }

        struct Puff { internal Vector3 p, v; internal float age, life, size, seed, load; }

        readonly Expedition game;
        readonly Grain[] grains=new Grain[Most];
        readonly Puff[] puffs=new Puff[Puffs];
        readonly Matrix4x4[] soils=new Matrix4x4[Most], rocks=new Matrix4x4[Most];
        readonly ParticleSystem.Particle[] drawn=new ParticleSystem.Particle[Puffs];
        int count, clouds;
        float due, dusty, fly, click, work;
        Material soil, rock, powder, ember;
        Mesh clod;
        ParticleSystem haze, sparks;
        Light glow;
        AudioSource hum, rush;
        GroundHiss hiss;
        readonly AudioSource[] stones=new AudioSource[3];
        AudioClip[] knocks;
        int stone;

        // The step that the surface is on.
        (Vector3 from,Vector3 to,GroundChange stroke,bool set) next, now;
        double3 nextFrom, nextTo, nowFrom, nowTo;
        int swaps;
        float began, advance, pace=.1f;

        internal int Count => count;
        internal Color Earth { get; private set; }=new(.146f,.112f,.078f);

        internal GroundStream(Expedition game) => this.game=game;

        internal static Mesh Clod()
        {
            var clod=new Mesh { name="Loose earth" };
            System.Collections.Generic.List<Vector3> points=new(), normals=new();
            var indices=new System.Collections.Generic.List<int>();
            Rubble.Lump(points,normals,indices,Vector3.zero,Quaternion.identity,new Vector3(.5f,.38f,.45f),0,11);
            clod.SetVertices(points);
            clod.SetNormals(normals);
            clod.SetTriangles(indices,0);
            return clod;
        }

        // Made with the flight and not with the first press, which would hold up its frame.
        internal void Ready()
        {
            if(soil) return;
            soil=new Material(Resources.Load<Shader>("PackedSoil")) { enableInstancing=true };
            rock=new Material(soil) { enableInstancing=true };
            powder=new Material(Resources.Load<Shader>("JetDust"));
            ember=new Material(Resources.Load<Shader>("Spark"));
            clod=Clod();
            ParticleSystem Make(string name,Material material)
            {
                var go=new GameObject(name) { layer=LayerMask.NameToLayer("TransparentFX") };
                go.transform.SetParent(game.weather.transform,false);
                var made=go.AddComponent<ParticleSystem>();
                made.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var emission=made.emission;
                emission.enabled=false;
                var main=made.main;
                main.playOnAwake=false;
                main.simulationSpace=ParticleSystemSimulationSpace.World;
                var draw=go.GetComponent<ParticleSystemRenderer>();
                draw.sharedMaterial=material;
                draw.shadowCastingMode=ShadowCastingMode.Off;
                return made;
            }
            haze=Make("Dust at the nozzle",powder);
            var cloud=haze.main;
            cloud.maxParticles=Puffs;
            cloud.simulationSpeed=0;
            haze.GetComponent<ParticleSystemRenderer>().sortMode=ParticleSystemSortMode.Distance;
            sparks=Make("Sparks at the rock",ember);
            var hot=sparks.main;
            hot.maxParticles=Flashes;
            hot.gravityModifier=.7f;
            var streak=sparks.GetComponent<ParticleSystemRenderer>();
            streak.renderMode=ParticleSystemRenderMode.Stretch;
            streak.velocityScale=.03f;
            streak.lengthScale=1;
            glow=new GameObject("Glow of the rock").AddComponent<Light>();
            glow.type=LightType.Point;
            glow.range=3.2f;
            glow.color=new Color(1,.52f,.2f);
            glow.enabled=false;
            Voices();
            hiss=new GroundHiss(game);
        }

        void Voices()
        {
            var go=new GameObject("Earth mover");
            go.transform.SetParent(game.weather.transform,false);
            AudioSource Voice(AudioClip clip)
            {
                var source=go.AddComponent<AudioSource>();
                source.clip=clip;
                source.loop=clip;
                source.playOnAwake=false;
                source.spatialBlend=0;
                source.volume=0;
                return source;
            }
            // A motor two octaves under the voice, and air with grit in it.
            hum=Voice(CrashPlume.Synthesize("Soil hose motor",2,(_,t) =>
                .30f*Mathf.Sin(2*Mathf.PI*92*t)+.16f*Mathf.Sin(2*Mathf.PI*184*t+.6f*Mathf.Sin(2*Mathf.PI*3*t))+.07f*Mathf.Sin(2*Mathf.PI*276.5f*t)));
            float slow=0, body=0, grit=0;
            rush=Voice(CrashPlume.Synthesize("Earth in the hose",4,(white,t) =>
            {
                slow+=.16f*(white-slow);
                body+=.05f*(slow-body);
                grit=Mathf.Abs(white)>.985f?white:grit*.72f;
                return (1.5f*(slow-body)+.16f*grit)*(.8f+.2f*Mathf.Sin(t*9.4f)*Mathf.Sin(t*3.1f));
            }));
            knocks=new AudioClip[4];
            for(int i=0;i<knocks.Length;i++)
            {
                float tone=900+430*i;
                const int rate=24000;
                var data=new float[rate/14];
                for(int n=0;n<data.Length;n++)
                {
                    float t=n/(float)rate;
                    data[n]=.5f*Mathf.Exp(-t*150)*(Mathf.Sin(2*Mathf.PI*tone*t)+.6f*Mathf.Sin(2*Mathf.PI*tone*1.73f*t))*Mathf.Min(1,n/12f);
                }
                knocks[i]=AudioClip.Create("Stone in the canister "+i,data.Length,1,rate,false);
                knocks[i].SetData(data,0);
            }
            for(int i=0;i<stones.Length;i++) stones[i]=Voice(null);
        }

        static Vector3 Any() => Random.insideUnitSphere;

        // The surface has been told to go on. It will be there with the next mesh.
        internal void Moved(double3 from,double3 to,in GroundChange stroke)
        {
            if(math.distance(from,to)<=1e-4) return;
            if(!next.set || next.stroke.Kind!=stroke.Kind || math.distance(nextTo,from)>.01) nextFrom=from;
            nextTo=to;
            next.stroke=stroke;
            next.set=true;
        }

        internal void Tick(GroundTool tool,GroundTool.Work doing,bool blocked,float dt)
        {
            var nozzle=game.Tools.Nozzle;
            if(blocked)
            {
                count=0;
                doing=GroundTool.Work.None;
            }
            bool busy=doing!=GroundTool.Work.None;
            bool runs=GroundLedger.Current is { sliding: { Count: >0 } };
            if(!busy && !runs && count==0 && clouds==0 && work<=0 && !next.set && !now.set) { Still(); return; }
            Ready();
            work=Mathf.MoveTowards(work,busy?1:0,dt*(busy?4:3));
            var eye=game.eyes.transform;
            var mouth=nozzle?nozzle.position:eye.position+eye.forward*.6f-eye.up*.25f;
            var way=nozzle?nozzle.forward:eye.forward;
            if(busy) Feed(tool,doing,mouth,dt);
            else due=dusty=fly=0;
            if(runs) Run(tool,dt);
            Fly(mouth,way,dt);
            Drift(dt);
            Sound(tool,doing,dt);
            Draw();
        }

        internal void Listen(GroundTool tool,float dt) => hiss?.Tick(tool,dt);

        void Still()
        {
            if(hum && hum.isPlaying) hum.Stop();
            if(rush && rush.isPlaying) rush.Stop();
            if(glow && glow.enabled) glow.enabled=false;
            Shader.SetGlobalVector(StepId,Vector4.zero);
        }

        void Dye()
        {
            double x=game.Latitude*OceanWorld.Radius, z=game.SurfaceAngle*OceanWorld.Radius;
            Earth=CrashPlume.Tint(OceanWorld.World,x,z,0);
            soil.SetVector("_Tint",CrashPlume.Lit(Earth));
            rock.SetVector("_Tint",CrashPlume.Lit(CrashPlume.Tint(OceanWorld.World,x,z,.8f)));
            var pale=Color.Lerp(Earth,Color.white,.10f)*2.1f;
            powder.SetVector("_Powder",new Vector4(pale.r,pale.g,pale.b,.8f));
        }

        // Grains that run down a bank of sand while it slides, whoever has dug there.
        // Each place asks the ground for its height, so a frame has only a few.
        void Run(GroundTool tool,float dt)
        {
            const int places=8, handful=5;
            var ground=GroundLedger.Current;
            int world=OceanWorld.World;
            float tan=math.tan(GroundField.Heap);
            bool dyed=false;
            int left=places;
            for(int n=ground.sliding.Count-1;n>=0 && left>0;n--)
            {
                int id=ground.sliding[n].id;
                var op=ground.ops[id];
                float age=(Time.time-ground.born[id])/GroundLedger.Slide;
                if(!op.fine || op.side<=0 || age>=1) continue;
                if((tool.Seen(new double3(op.x,op.y,op.z))-game.eyes.transform.position).sqrMagnitude>900) continue;
                if(!dyed) { Dye(); dyed=true; }
                float share=places*60*dt*(1-age*age);
                for(int k=(int)share+(Random.value<share%1?1:0);k>0 && left>0;k--,left--)
                {
                    float turn=Random.value*2*math.PI, along=Random.value, edge=op.radius+(op.side-op.radius)*Random.value;
                    math.sincos(turn,out float sine,out float cosine);
                    double x=op.x+op.run.x*along+cosine*edge, z=op.z+op.run.z*along+sine*edge;
                    float land=GroundLedger.Land(world,x,z), y=GroundLedger.Top(world,x,z,land);
                    if(y>land-.1f) continue;
                    float far=math.min(edge-.5f*op.radius,Random.Range(.5f,1.4f));
                    var from=tool.Seen(new double3(x,y+.03,z));
                    var to=tool.Seen(new double3(x-cosine*far,y+.03-far*tan,z-sine*far));
                    for(int g=0;g<handful && count<Most;g++)
                    {
                        float seed=Random.value;
                        var aside=Vector3.ProjectOnPlane(Any(),Vector3.up)*.22f;
                        grains[count++]=new Grain { ground=from+aside, bend=to+aside*1.5f, seed=seed, runs=true, life=Random.Range(.45f,.9f),
                            size=.016f+.034f*seed*seed*seed, swirl=Random.Range(-1f,1f) };
                    }
                    if(Random.value<.12f && clouds<Puffs && OceanWorld.HasAir(world))
                        puffs[clouds++]=new Puff { p=from, v=(to-from)*.8f, life=Random.Range(.5f,1.1f), size=Random.Range(.3f,.8f),
                            seed=Random.value, load=Random.Range(.15f,.35f) };
                }
            }
        }

        void Feed(GroundTool tool,GroundTool.Work doing,Vector3 mouth,float dt)
        {
            bool give=doing==GroundTool.Work.Give;
            float hard=give?0:tool.Hard;
            Dye();
            float wide=doing==GroundTool.Work.Bore?1:tool.Brush;
            var at=tool.Contact;
            var out_=(mouth-at).normalized;
            var normal=doing is GroundTool.Work.Take or GroundTool.Work.Give ? tool.Outward : out_;
            var side=Vector3.Cross(normal,Mathf.Abs(normal.y)<.9f?Vector3.up:Vector3.right).normalized;
            var over=Vector3.Cross(side,normal);
            float range=(mouth-at).magnitude;
            float lift=Mathf.Min(range*.28f,.26f+.18f*wide);
            float rate=Mathf.Lerp(1650,1050,hard)*(.62f+.45f*wide);
            due+=dt*rate;
            for(;due>=1;due--)
            {
                if(count==Most) { due=0; break; }
                // Sample the face of the brush. A dense core feeds the hose.
                float turn=Random.value*2*Mathf.PI, r=wide*Random.value;
                var offset=(side*Mathf.Cos(turn)+over*Mathf.Sin(turn))*r;
                float seed=Random.value;
                bool stoneLike=Random.value<Mathf.Lerp(.10f,.85f,hard);
                // Pull crumbs together just above the cut. The spray travels
                // farther before it spreads and falls onto the growing mound.
                var ground=at+offset*(give?.63f:.50f);
                var bend=at+normal*lift+offset*(give?.44f:.10f)+Any()*.035f;
                grains[count++]=new Grain { ground=ground, bend=bend, seed=seed, rock=stoneLike, back=give,
                    age=(due-1)/rate-dt, life=(.14f+.062f*range)*Random.Range(.85f,1.15f),
                    size=(.015f+.043f*seed*seed*seed+.013f*Random.value)*(.83f+.19f*wide), swirl=Random.Range(-1f,1f) };
            }
            // Keep powder on the surface. A spray throws it outward.
            if(OceanWorld.HasAir(OceanWorld.World)) dusty+=dt*Mathf.Lerp(18,12,hard);
            for(;dusty>=1;dusty--)
            {
                if(clouds==Puffs) { dusty=0; break; }
                var drift=Vector3.ProjectOnPlane(Any(),normal);
                puffs[clouds++]=new Puff { p=at+drift*(wide*.32f)+normal*.05f,
                    v=give?drift*1.3f+normal*.32f:out_*1.2f-drift*.32f, life=Random.Range(.22f,.52f),
                    size=Random.Range(.25f,.57f)*(.6f+.4f*wide), seed=Random.value, load=Random.Range(.25f,.58f) };
            }
            if(hard<.3f) return;
            fly+=dt*46*hard;
            for(;fly>=1;fly--)
                sparks.Emit(new ParticleSystem.EmitParams { position=at+Any()*(wide*.5f)+out_*.05f, velocity=out_*Random.Range(.5f,2.4f)+Any()*2.2f,
                    startLifetime=Random.Range(.14f,.5f), startSize=Random.Range(.004f,.011f), startColor=new Color(1,Random.Range(.45f,.7f),.24f) },1);
        }

        void Fly(Vector3 mouth,Vector3 way,float dt)
        {
            for(int i=count-1;i>=0;i--)
            {
                ref var g=ref grains[i];
                g.age+=dt;
                if(g.age>=g.life) grains[i]=grains[--count];
            }
            int s=0, r=0;
            var side=Vector3.Cross(way,Vector3.up).normalized;
            for(int i=0;i<count;i++)
            {
                ref var g=ref grains[i];
                float t=g.age/g.life;
                if(g.runs)
                {
                    // Off slowly and faster on the way, and gone into the sand at its end.
                    var rolled=Vector3.Lerp(g.ground,g.bend,t*(.4f+.6f*t));
                    soils[s++]=Matrix4x4.TRS(rolled,Quaternion.Euler(g.seed*900+g.age*900,g.seed*521,g.age*700*g.swirl),Vector3.one*(g.size*Mathf.Min(1,4*(1-t))));
                    continue;
                }
                // Accelerate into the mouth. The outgoing jet leaves quickly
                // and reaches the surface at full size before settling into it.
                t=g.back?1-t*(1.22f-.22f*t):t*(.52f+.48f*t);
                float u=1-t;
                var c=mouth+way*.46f+side*(g.swirl*.065f);
                var p=g.ground*(u*u*u)+g.bend*(3*u*u*t)+c*(3*u*t*t)+mouth*(t*t*t);
                float size=g.size*Mathf.Lerp(1,.55f,t*t);
                var pose=Matrix4x4.TRS(p,Quaternion.Euler(g.seed*900+g.age*700,g.seed*521,g.age*430*g.swirl),new Vector3(1.2f-.4f*g.seed,.8f+.4f*g.seed,1)*size);
                if(g.rock) rocks[r++]=pose; else soils[s++]=pose;
            }
            (soilCount,rockCount)=(s,r);
        }
        int soilCount, rockCount;

        void Drift(float dt)
        {
            for(int i=clouds-1;i>=0;i--)
            {
                ref var puff=ref puffs[i];
                puff.age+=dt;
                if(puff.age>=puff.life) { puffs[i]=puffs[--clouds]; continue; }
                puff.p+=puff.v*dt;
                puff.v*=1-1.6f*dt;
            }
        }

        void Draw()
        {
            if(clouds==0) { if(haze.isPlaying) haze.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear); }
            else
            {
                if(!haze.isPlaying) haze.Play(false);
                for(int i=0;i<clouds;i++)
                {
                    ref var puff=ref puffs[i];
                    float t=puff.age/puff.life;
                    drawn[i]=new ParticleSystem.Particle { position=puff.p, rotation=puff.seed*360+puff.age*30*(puff.seed-.5f), startSize=puff.size*(.5f+.9f*t),
                        startLifetime=puff.life, remainingLifetime=puff.life-puff.age,
                        startColor=new Color(puff.seed,t,puff.load,puff.load*Mathf.SmoothStep(0,1,t*6)*(1-t)) };
                }
                haze.SetParticles(drawn,clouds);
            }
            if(!SystemInfo.supportsInstancing) return;
            var bounds=new Bounds(game.eyes.transform.position,Vector3.one*40);
            if(soilCount>0) Graphics.RenderMeshInstanced(new RenderParams(soil) { shadowCastingMode=ShadowCastingMode.Off, receiveShadows=true, worldBounds=bounds },clod,0,soils,soilCount);
            if(rockCount>0) Graphics.RenderMeshInstanced(new RenderParams(rock) { shadowCastingMode=ShadowCastingMode.Off, receiveShadows=true, worldBounds=bounds },clod,0,rocks,rockCount);
        }

        void Sound(GroundTool tool,GroundTool.Work doing,float dt)
        {
            // The tool runs on and on, so it steps back for a piece like every steady voice.
            float loud=game.Settings.cues*work*(game.sounds ? game.sounds.Others : 1);
            float hard=doing is GroundTool.Work.Take or GroundTool.Work.Bore?tool.Hard:0;
            if(work>0)
            {
                if(!hum.isPlaying) { hum.Play(); rush.Play(); }
                hum.volume=.055f*loud;
                // It rises a little while the canister fills, never into a whine.
                hum.pitch=Mathf.Lerp(.62f,1+.22f*tool.Level,Mathf.SmoothStep(0,1,work))*(1-.10f*hard);
                rush.volume=.075f*loud;
                rush.pitch=(doing==GroundTool.Work.Give?.86f:1)*(.94f+.1f*Mathf.PerlinNoise1D(Time.time*1.3f));
            }
            else if(hum.isPlaying) { hum.Stop(); rush.Stop(); }
            bool lit=hard>.3f && doing!=GroundTool.Work.None;
            if(glow.enabled!=lit) glow.enabled=lit;
            if(lit)
            {
                glow.transform.position=tool.Contact+(game.eyes.transform.position-tool.Contact).normalized*.6f;
                glow.intensity=hard*(.16f+.12f*Mathf.PerlinNoise1D(Time.time*13));
            }
            if(doing==GroundTool.Work.None) return;
            click-=dt*Mathf.Lerp(5,13,hard);
            if(click>0) return;
            click=Random.Range(.4f,1.9f);
            var source=stones[stone++%stones.Length];
            source.pitch=Random.Range(.7f,1.25f);
            source.PlayOneShot(knocks[Random.Range(0,knocks.Length)],Random.Range(.03f,.09f)*loud);
        }

        static readonly int HeadId=Shader.PropertyToID("_DigHead"), StepId=Shader.PropertyToID("_DigStep"), KindId=Shader.PropertyToID("_DigKind");

        // A new mesh comes some ten times a second. In between the shader lets the
        // surface run from where it was to where the mesh has it.
        internal void Surface(GroundTool tool)
        {
            if(!next.set && !now.set) { swaps=DugGround.Swaps; return; }
            if(DugGround.Swaps!=swaps)
            {
                swaps=DugGround.Swaps;
                float since=Time.time-began;
                began=Time.time;
                if(since<.6f) pace=Mathf.Lerp(pace,Mathf.Clamp(since,.03f,.25f),.4f);
                now=next;
                // Sample halfway through the first frame. Keep that offset fixed
                // so a shorter second frame cannot pull the surface backwards.
                advance=now.stroke.Form==GroundForm.Round?.5f*Mathf.Min(Time.deltaTime,pace):0;
                (nowFrom,nowTo)=(nextFrom,nextTo);
                next.set=false;
            }
            var c=now.stroke;
            float duration=pace*1.1f;
            float left=now.set?1-Mathf.Clamp01((Time.time-began+advance)/duration):0;
            if(left<=0) { now.set=false; Shader.SetGlobalVector(StepId,Vector4.zero); return; }
            var to=tool.Seen(nowTo);
            var step=tool.Seen(nowFrom)-to;
            // Rewinding more than one near mesh cell pulls the untouched rim with it.
            if(c.Form==GroundForm.Round)
            {
                const float cell=GroundLedger.Chunk/64f;
                if(c.Kind==GroundKind.Fill)
                {
                    // A sideways pass leaves the old slope in place. Rewind only the rising share.
                    float length=step.magnitude;
                    float rise=Mathf.Clamp01((float)(nowTo.y-nowFrom.y)/Mathf.Max(length,1e-4f));
                    // Aim for the height of one cell on the heap. Trim at most one frame
                    // from a vertical pour so the crest still moves smoothly on fast displays.
                    float limit=Mathf.Max(cell*math.tan(GroundField.Heap),Mathf.Min(cell,length)*(1-2*advance/duration));
                    step=Vector3.ClampMagnitude(step,limit)*rise;
                }
                else step=Vector3.ClampMagnitude(step,cell);
            }
            Shader.SetGlobalVector(HeadId,new Vector4(to.x,to.y,to.z,c.Kind==GroundKind.Fill && c.Form!=GroundForm.Lump?c.Crest:c.Radius));
            Shader.SetGlobalVector(StepId,new Vector4(step.x*left,step.y*left,step.z*left,1));
            Shader.SetGlobalVector(KindId,new Vector4(c.Kind==GroundKind.Fill?1:0,(int)c.Form,0,0));
        }

        public void Dispose()
        {
            foreach(var o in new Object[] { soil,rock,powder,ember,clod }) if(o) Object.Destroy(o);
            if(haze) Object.Destroy(haze.gameObject);
            if(sparks) Object.Destroy(sparks.gameObject);
            if(glow) Object.Destroy(glow.gameObject);
            hiss?.Dispose();
            if(hum)
            {
                Object.Destroy(hum.clip);
                Object.Destroy(rush.clip);
                foreach(var knock in knocks) Object.Destroy(knock);
                Object.Destroy(hum.gameObject);
            }
            Shader.SetGlobalVector(StepId,Vector4.zero);
        }
    }
}
