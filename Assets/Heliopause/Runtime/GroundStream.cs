using System;
using Unity.Mathematics;
using Unity.Burst;
using Unity.Jobs;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using Random=UnityEngine.Random;

namespace Heliopause
{
    // What flies between the ground and the nozzle, what the hose sounds like, and
    // the short way that the surface still has to go to where the record has it.
    // All of it is a picture. Nothing here decides or remembers anything.
    // CrewHose lends one to each of the nearest pilots who dig. It borrows the
    // recordings of the own one, sounds from its nozzle, and leaves the banks and
    // the step of the surface alone, which there is only one of.
    sealed class GroundStream : IDisposable
    {
        const int Most=1000, Puffs=90, Flashes=90;
        const float Earshot=40;
        // Seconds between two chips on ledge, so that each is heard as a hit of its own.
        // That is 120 ms at the ear: the mixer starts a clip up to 21 ms late, and the
        // takes reach their attack up to 9 ms apart.
        const float Apart=.15f;
        // The order of GroundTool.Stuff. Sand pours in a thin fast stream, clay comes
        // off in clumps, rock in flat chips.
        const int Loam=0, Sand=1, Clay=2, Rock=3, Kinds=4, Jasper=4, Hematite=5, Weathered=6, Basalt=7, Dense=8, Batches=9;
        static readonly float4 Rates=new(1650,3600,130,620);     // Grains in a second
        static readonly float4 Dusts=new(18,24,2,12);

        struct Grain
        {
            internal Vector3 ground, bend, position;
            internal float age, life, size, seed, swirl;
            internal int stuff;
            internal bool back, pulled, falling;
            internal float shed;
            internal bool runs;         // Down a bank, from ground to bend
        }

        struct Puff { internal Vector3 p, v; internal float age, life, size, seed, load; }

        // What one hose is doing, whoever holds it. In the scene.
        internal struct Source
        {
            internal GroundTool.Work Doing;
            internal bool IronFace, Spill;
            internal Vector3 Contact, Outward, Mouth, Way;
            internal float Brush, Level;
            internal float4 Stuff;
            // What is in the canister, if its owner has said so. Otherwise what was seen to go in.
            internal float4? Load;
        }

        internal static bool Iron(RaycastHit hit) => GroundBed.Stone(hit.collider) &&
            (Matter)Mathf.RoundToInt(GroundBed.OreTag(hit).y)==Matter.Iron;

        readonly Expedition game;
        readonly GroundStream own;      // Null for the own one
        readonly Grain[] grains=new Grain[Most];
        readonly Puff[] puffs=new Puff[Puffs];
        Matrix4x4[] poses;
        readonly int[] starts=new int[Batches];
        readonly int[] posed=new int[Batches];
        readonly Material[] stuffs=new Material[Batches];
        readonly ParticleSystem.Particle[] drawn=new ParticleSystem.Particle[Puffs];
        int count, clouds;
        float dusty, fly, click, work, gulp, handful, chipped=float.NegativeInfinity;
        float4 due, mix=new(1,0,0,0);
        // What the canister holds, so that it pours what it took.
        float4 load=new(1,0,0,0);
        bool plop;
        Material powder, ember;
        Mesh clod;
        ParticleSystem haze, sparks;
        Light glow;
        OreAudio oreAudio;
        AudioSource hum, rush, pour, vent;
        float diggingSeconds;
        AudioLowPassFilter muffle;
        GroundHiss hiss;
        readonly AudioSource[] stones=new AudioSource[3];
        AudioClip[] knocks;
        Takes slaps, chips;
        float cutoff;

        // The step that the surface is on.
        (Vector3 from,Vector3 to,GroundChange stroke,bool set) next, now;
        double3 nextFrom, nextTo, nowFrom, nowTo;
        int swaps;
        float began, advance, pace=.1f;

        internal int Count => count;
        // Nothing of the last work is left in the air.
        internal bool Idle => count==0 && clouds==0 && work<=0;
        internal Color Earth { get; private set; }=new(.146f,.112f,.078f);

        internal float4 Load => load;

        internal GroundStream(Expedition game,GroundStream own=null) => (this.game,this.own)=(game,own);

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
            if(clod) return;
            own?.Ready();
            var shader=Resources.Load<Shader>("PackedSoil");
            for(int k=0;k<Batches;k++)
            {
                stuffs[k]=new Material(shader) { enableInstancing=true };
            }
            // The red and grey bands in Lodes.hlsl, lit on both sides as the chips turn.
            stuffs[Jasper].SetVector("_Tint",new Vector4(.222f,.056f,.034f,1)*1.8f);
            stuffs[Hematite].SetVector("_Tint",new Vector4(.24f,.235f,.25f,1)*1.4f);
            // Separate batches keep the colour of a chip all the way to the nozzle.
            stuffs[Weathered].SetVector("_Tint",new Vector4(.35f,.23f,.14f,1));
            stuffs[Basalt].SetVector("_Tint",new Vector4(.13f,.16f,.19f,1));
            stuffs[Dense].SetVector("_Tint",new Vector4(.045f,.056f,.078f,1));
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
            var collision=sparks.collision;
            collision.type=ParticleSystemCollisionType.World;
            collision.lifetimeLoss=1;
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
            if(own==null) hiss=new GroundHiss(game);
        }

        void Voices()
        {
            if(own!=null)
            {
                (knocks,slaps,chips)=(own.knocks,own.slaps,own.chips);
                return;
            }
            var go=new GameObject("Soil hose");
            go.transform.SetParent(game.weather.transform,false);
            AudioSource Voice(AudioClip clip)
            {
                var source=go.AddComponent<AudioSource>();
                source.clip=clip;
                source.loop=clip;
                source.playOnAwake=false;
                source.priority=40;
                source.volume=0;
                // The distance is in the level, as in GroundHiss.
                source.dopplerLevel=0;
                source.rolloffMode=AudioRolloffMode.Linear;
                (source.minDistance,source.maxDistance)=(1000,1001);
                return source;
            }
            for(int i=0;i<stones.Length;i++) stones[i]=Voice(null);
            pour=Voice(Resources.Load<AudioClip>("Outdoors/RunningSand"));
            vent=Voice(Resources.Load<AudioClip>("Flight/OxygenRelease"));
            vent.loop=false;
            vent.pitch=.78f;
            vent.outputAudioMixerGroup=VesselAudio.Workshop;
            oreAudio=new OreAudio(game,go.transform);
            // Keep the motor under the recorded tumble of soil.
            hum=Voice(CrashPlume.Synthesize("Soil hose motor",2,(_,t) =>
                .30f*Mathf.Sin(2*Mathf.PI*92*t)+.16f*Mathf.Sin(2*Mathf.PI*184*t+.6f*Mathf.Sin(2*Mathf.PI*3*t))+.07f*Mathf.Sin(2*Mathf.PI*276.5f*t)));
            rush=Voice(Resources.Load<AudioClip>("Outdoors/ClawEarth"));
            hum.outputAudioMixerGroup=rush.outputAudioMixerGroup=VesselAudio.Workshop;
            muffle=go.AddComponent<AudioLowPassFilter>();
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
            slaps=new Takes("Outdoors/Clump",5);
            chips=new Takes("Outdoors/Chip",5);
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

        internal void Tick(Source hose,GroundTool tool,bool blocked,float dt)
        {
            if(blocked)
            {
                count=0;
                hose.Doing=GroundTool.Work.None;
            }
            // An accepted piece can arrive even when the soil stream is idle.
            if(oreAudio!=null) tool.SoundOre(oreAudio);
            bool busy=hose.Doing!=GroundTool.Work.None;
            bool runs=own==null && GroundLedger.Current is { sliding: { Count: >0 } };
            if(!busy && !runs && count==0 && clouds==0 && work<=0 && !next.set && !now.set) { Still(); return; }
            Ready();
            work=Mathf.MoveTowards(work,busy?1:0,dt*(busy?4:3));
            var layer=own==null && hose.Doing==GroundTool.Work.Take && !hose.IronFace &&
                tool.Layers!=GroundTool.Profile.Today ? tool.FaceLayer : GroundTool.Layer.Soil;
            if(busy) Feed(hose,layer,dt);
            else { due=0; dusty=fly=gulp=handful=0; plop=false; }
            if(runs) Run(tool,dt);
            Fly(hose.Mouth,hose.Way,dt);
            Drift(dt);
            Sound(hose,layer,dt);
            Draw(own==null?game.eyes.transform.position:hose.Mouth);
        }

        internal void Listen(GroundTool tool,float dt) => hiss?.Tick(tool,dt);

        // Another pair of hands takes it over.
        internal void Clear()
        {
            count=clouds=0;
            diggingSeconds=work=dusty=fly=gulp=handful=0;
            due=0;
            plop=false;
            if(haze) haze.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            if(sparks) sparks.Clear();
            Still();
        }

        void Still()
        {
            if(hum && hum.isPlaying) hum.Stop();
            if(rush && rush.isPlaying) rush.Stop();
            if(pour && pour.isPlaying) pour.Stop();
            if(glow && glow.enabled) glow.enabled=false;
            if(own==null) Shader.SetGlobalVector(StepId,Vector4.zero);
        }

        void Dye(Vector3 at)
        {
            var place=game.Rotation*at;
            double x=game.Latitude*OceanWorld.Radius+place.x, z=game.SurfaceAngle*OceanWorld.Radius+place.z;
            Earth=CrashPlume.Tint(OceanWorld.World,x,z,0);
            void Tint(int stuff,Color tint) => stuffs[stuff].SetVector("_Tint",CrashPlume.Lit(tint));
            bool red=OceanWorld.Biome(OceanWorld.World)==1;
            Tint(Loam,Earth);
            // Grains get half the sun of the ground behind them, and a dune is the brightest ground.
            Tint(Sand,red?new Color(.98f,.50f,.15f):Earth*1.7f);
            // The clay of the cut wall in Strata.hlsl, still damp from inside the bank.
            Tint(Clay,(red?new Color(.315f,.150f,.070f):new Color(.176f,.138f,.089f))*.62f);
            Tint(Rock,CrashPlume.Tint(OceanWorld.World,x,z,.8f));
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
                if(!op.sand || op.side<=0 || age>=1) continue;
                if((tool.Seen(new double3(op.x,op.y,op.z))-game.eyes.transform.position).sqrMagnitude>900) continue;
                if(!dyed) { Dye(tool.Seen(new double3(op.x,op.y,op.z))); dyed=true; }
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
                        grains[count++]=new Grain { position=from, ground=from+aside, bend=to+aside*1.5f, seed=seed, stuff=Sand, runs=true, life=Random.Range(.45f,.9f),
                            size=.016f+.034f*seed*seed*seed, swirl=Random.Range(-1f,1f) };
                    }
                    if(Random.value<.12f && clouds<Puffs && OceanWorld.HasAir(world))
                        puffs[clouds++]=new Puff { p=from, v=(to-from)*.8f, life=Random.Range(.5f,1.1f), size=Random.Range(.3f,.8f),
                            seed=Random.value, load=Random.Range(.15f,.35f) };
                }
            }
        }

        // One patch tears loose together. The smaller pieces start on its
        // edges and some lose the pull as they clear the lip.
        void Scoop(Vector3 at,Vector3 normal,Vector3 side,Vector3 over,float wide,float range,float dt)
        {
            float soft=math.csum(mix.xyz);
            if(soft<.05f) { handful=0; return; }
            handful-=dt*soft;
            while(handful<=0)
            {
                float pick=Random.value*soft;
                int kind=pick<mix.x?Loam:pick<mix.x+mix.y?Sand:Clay;
                bool wet=kind==Clay;
                float scale=.8f+.3f*wide;
                float delay=Random.Range(.038f,.095f)*(wet?1.65f:1)/scale;
                var patch=Random.insideUnitCircle;
                var start=at+(side*patch.x+over*patch.y)*(.44f*wide);
                float size=Random.Range(.065f,.135f)*scale*(wet?1.32f:kind==Sand?.52f:1);
                float swing=Random.Range(-1f,1f);
                float reach=Mathf.Min(.6f,range*.32f);
                var bend=start+(normal*Random.Range(.55f,1.1f)+side*swing+over*Random.Range(-.45f,.45f))*reach;
                float life=(.21f+.06f*range)*Random.Range(.86f,1.14f)*(wet?1.27f:1);
                int pieces=wet?5:kind==Sand?24:14;
                for(int n=0;n<pieces && count<Most;n++)
                {
                    float seed=Random.value;
                    var offset=n==0?Vector3.zero:Any()*size*(wet?.46f:.85f);
                    var from=start+offset;
                    bool shed=n>2 && Random.value<(wet?.12f:.38f);
                    grains[count++]=new Grain {
                        position=from, ground=from, bend=bend+offset*1.6f, pulled=true,
                        age=-handful/soft-dt, life=life*(1+.09f*seed), seed=seed, stuff=kind,
                        size=size*(n==0?1:n<=2?.55f:.1f+.22f*seed),
                        swirl=swing, shed=shed?Random.Range(.12f,.32f):0
                    };
                }
                handful+=delay;
            }
        }

        void Feed(in Source hose,GroundTool.Layer layer,float dt)
        {
            var (doing,mouth)=(hose.Doing,hose.Mouth);
            bool give=doing==GroundTool.Work.Give;
            if(hose.Load is float4 told) load=told;
            bool iron=hose.IronFace && doing==GroundTool.Work.Take;
            mix=give?load:iron?new float4(0,0,0,1):hose.Stuff;
            if(iron) due.z=0;
            // Some two cubic metres in a second go into what is there already.
            if(!give && !hose.Spill) load=math.lerp(load,mix,2*dt/(2*dt+Mathf.Max(.5f,hose.Level*GroundTool.Full)));
            float hard=give?0:mix.w;
            Dye(hose.Contact);
            float wide=doing==GroundTool.Work.Bore?1:hose.Brush;
            var at=hose.Contact;
            var out_=(mouth-at).normalized;
            var normal=doing is GroundTool.Work.Take or GroundTool.Work.Give ? hose.Outward : out_;
            if(iron) normal=out_;
            var side=Vector3.Cross(normal,Mathf.Abs(normal.y)<.9f?Vector3.up:Vector3.right).normalized;
            var over=Vector3.Cross(side,normal);
            float range=(mouth-at).magnitude;
            float lift=Mathf.Min(range*.28f,.26f+.18f*wide);
            // A steep face can be bare even where the soil lattice has cover.
            // Change only the spray. The canister keeps its original mixture.
            var (chipBatch,flux)=layer switch
            {
                GroundTool.Layer.Broken => (Weathered,1f),
                GroundTool.Layer.Firm => (Basalt,.62f),
                GroundTool.Layer.Dense => (Dense,.24f),
                _ => (Rock,1f)
            };
            var spray=chipBatch==Rock?mix:new float4(0,0,0,flux);
            var rates=Rates*spray*(.62f+.45f*wide);
            // At six metres keep the interval below a chip length even in
            // the fast middle of the curve, within the thousand grain budget.
            if(iron) rates.w=1200;
            bool take=doing==GroundTool.Work.Take && !iron;
            if(take && !hose.Spill)
            {
                if(chipBatch==Rock) Scoop(at,normal,side,over,wide,range,dt);
                else handful=0;
                rates.xyz=due.xyz=float3.zero;
            }
            else handful=0;
            // One narrow fall at the cut, even with a wide brush.
            if(hose.Spill) rates=spray*new float4(175,260,105,145);
            due+=dt*rates;
            // Clay sticks together, and tears off a handful at a time.
            gulp-=dt;
            bool torn=gulp<=0;
            if(torn) { gulp=Random.Range(.10f,.24f); plop=mix.z>.25f; }
            for(int stuff=0;stuff<Kinds;stuff++)
            for(;due[stuff]>=1 && (stuff!=Clay || torn || hose.Spill);due[stuff]--)
            {
                if(count==Most) { due[stuff]=0; break; }
                if(hose.Spill)
                {
                    // Clear the lip towards the open hole, then let gravity stretch the stream.
                    float grain=Random.value;
                    grains[count++]=new Grain {
                        position=at+normal*.08f+out_*.18f+Any()*.085f,
                        bend=normal*.18f+Vector3.down*Random.Range(.35f,.75f)+Any()*.14f,
                        falling=true, seed=grain, stuff=stuff==Rock?chipBatch:stuff,
                        size=Mathf.Lerp(.018f,.055f,grain*grain)*(stuff==Sand?.6f:1),
                        swirl=Random.Range(-1f,1f), life=Random.Range(.48f,.65f),
                        age=-Random.value*dt
                    };
                    continue;
                }
                // Sample the face of the brush. A dense core feeds the hose.
                float turn=Random.value*2*Mathf.PI, r=wide*Random.value;
                var offset=(side*Mathf.Cos(turn)+over*Mathf.Sin(turn))*r;
                float seed=Random.value, cube=seed*seed*seed;
                // How wide it flies, how long it takes, and how large it is.
                var (loose,slow,size)=stuff switch
                {
                    Sand=>(.40f,.62f,.007f+.007f*seed),
                    Clay=>(1.1f,1.45f,.045f+.065f*seed),
                    Rock when iron=>(.38f,.95f,.023f+.034f*cube),
                    Rock when chipBatch==Dense=>(.48f,1.48f,.018f+.032f*cube),
                    Rock when chipBatch==Basalt=>(.92f,1.17f,.024f+.048f*cube),
                    Rock=>(1.7f,.95f,.022f+.055f*cube),
                    _=>(1f,1f,.015f+.043f*cube+.013f*Random.value)
                };
                // Pull crumbs together just above the cut. The spray travels
                // farther before it spreads and falls onto the growing mound.
                var ground=at+offset*(give?.63f*Mathf.Min(1,loose):.50f);
                var bend=at+normal*lift+(offset*(give?.44f:.10f)+Any()*.035f)*loose;
                // Equal flight times preserve the spacing at emission. Keep most
                // fragments close to the centreline right into the mouth.
                if(iron) ground=at+offset*(.24f*seed);
                int batch=iron?(Random.value<.42f?Jasper:Hematite):stuff==Rock?chipBatch:stuff;
                // A few stones lie in any earth.
                grains[count++]=new Grain { position=give?mouth:at, ground=ground, bend=bend, seed=seed, stuff=stuff==Loam && Random.value<.10f?Rock:batch, back=give,
                    age=(stuff==Clay?.05f*Random.value:(due[stuff]-1)/rates[stuff])-dt, life=(.14f+.062f*range)*slow*(iron?1:Random.Range(.85f,1.15f)),
                    size=size*(.83f+.19f*wide), swirl=Random.Range(-1f,1f)*Mathf.Min(1.6f,loose) };
            }
            // Keep powder on the surface. A spray throws it outward.
            if(OceanWorld.HasAir(OceanWorld.World)) dusty+=dt*math.dot(spray,Dusts);
            for(;dusty>=1;dusty--)
            {
                if(clouds==Puffs) { dusty=0; break; }
                var drift=Vector3.ProjectOnPlane(Any(),normal);
                puffs[clouds++]=new Puff { p=at+drift*(wide*.32f)+normal*.05f,
                    v=give || hose.Spill?drift*1.3f+normal*.32f:out_*1.2f-drift*.32f, life=Random.Range(.22f,.52f),
                    size=Random.Range(.25f,.57f)*(.6f+.4f*wide), seed=Random.value, load=Random.Range(.25f,.58f) };
            }
            if(chipBatch!=Rock) hard=1;
            if(hard<.3f) return;
            var collision=sparks.collision;
            collision.enabled=!OceanWorld.HasAir(OceanWorld.World);
            fly+=dt*46*hard;
            for(;fly>=1;fly--)
                sparks.Emit(new ParticleSystem.EmitParams { position=at+Any()*(wide*.5f)+out_*.05f, velocity=out_*Random.Range(.5f,2.4f)+Any()*2.2f,
                    startLifetime=Random.Range(.14f,.5f), startSize=Random.Range(.004f,.011f), startColor=new Color(1,Random.Range(.45f,.7f),.24f) },1);
        }

        // One 64 kB buffer per hose, allocated on the first visible grain.
        void Pose(int stuff,Matrix4x4 pose) => (poses??=new Matrix4x4[Most])[starts[stuff]+posed[stuff]++]=pose;

        struct Path
        {
            internal float3 from,to;
            internal bool stopped;
        }

        [BurstCompile]
        struct Clip : IJob
        {
            internal GrainBarriers.Field field;
            internal NativeArray<Path> paths;
            internal int count;
            public void Execute()
            {
                for(int i=0;i<count;i++)
                {
                    var path=paths[i];
                    path.stopped=field.Stops(path.from,path.to,path.from);
                    paths[i]=path;
                }
            }
        }
        NativeArray<Path> paths;

        void Fly(Vector3 mouth,Vector3 way,float dt)
        {
            for(int i=count-1;i>=0;i--)
            {
                ref var g=ref grains[i];
                g.age+=dt;
                if(g.age>=g.life) grains[i]=grains[--count];
            }
            Array.Clear(posed,0,Batches);
            var side=Vector3.Cross(way,Vector3.up).normalized;
            bool clip=count>0 && !OceanWorld.HasAir(OceanWorld.World);
            if(clip && !paths.IsCreated) paths=new(Most,Allocator.Persistent);
            Vector3 Control(in Grain g) => g.pulled
                ? Vector3.Lerp(mouth,g.ground,.32f)+side*(g.swirl*.18f)
                : mouth+way*.46f+side*(g.swirl*.065f);
            static float Progress(in Grain g)
            {
                float t=g.age/g.life;
                if(g.pulled) return t*(.55f+.45f*t*t);
                return g.runs?t*(.4f+.6f*t):g.back?1-t*(1.22f-.22f*t):t*(.52f+.48f*t);
            }
            float gravity=(float)BinarySystem.GravityAt(OceanWorld.World,game.Local.Position.y);
            for(int i=0;i<count;i++)
            {
                ref var g=ref grains[i];
                posed[g.stuff]++;
                if(g.falling)
                {
                    // Once free, bend holds velocity. Keep the same obstruction
                    // checks as the parent clod on airless ground.
                    // New crumbs break free throughout the frame.
                    float step=Mathf.Min(dt,g.age);
                    var end=g.position+g.bend*step+Vector3.down*(.5f*gravity*step*step);
                    g.bend.y-=gravity*step;
                    if(clip) paths[i]=new Path { from=g.position,to=end };
                    g.position=end;
                    continue;
                }
                float t=Progress(g), u=1-t;
                var p=g.runs?Vector3.Lerp(g.ground,g.bend,t):
                    g.ground*(u*u*u)+g.bend*(3*u*u*t)+Control(g)*(3*u*t*t)+mouth*(t*t*t);
                if(clip) paths[i]=new Path { from=g.position,to=p };
                g.position=p;
                if(g.shed>0 && g.age>=g.life*g.shed)
                {
                    g.falling=true;
                    g.bend=(p-g.ground)*.8f+Any()*.52f;
                    g.age=0;
                    g.life=Mathf.Min(1.6f,Mathf.Sqrt(1.5f/Mathf.Max(.1f,gravity)));
                }
            }
            // Reserve a range per material before clipping. Stopped grains leave
            // unused space at the end of each range. Draw only the poses written.
            int first=0;
            for(int k=0;k<Batches;k++)
            {
                starts[k]=first;
                first+=posed[k];
                posed[k]=0;
            }
            if(clip)
                new Clip { field=game.weather.exhaust.Regolith.Obstacles(game),paths=paths,count=count }.Run();
            for(int i=0;i<count;i++)
            {
                ref var g=ref grains[i];
                if(clip && paths[i].stopped) { g.life=0; continue; }
                var p=g.position;
                if(g.pulled || g.falling)
                {
                    float phase=g.age/g.life;
                    float tumble=g.age*(g.stuff==Clay?310:750)*(.65f+g.seed);
                    var turn=Quaternion.Euler(g.seed*900+tumble,g.seed*521+tumble*.4f,tumble*g.swirl);
                    var shapePulled=new Vector3(1.35f-.5f*g.seed,.7f+.45f*g.seed,1);
                    float fade=Mathf.SmoothStep(0,1,(1-phase)/(g.falling?.35f:.18f));
                    Pose(g.stuff,Matrix4x4.TRS(p,turn,shapePulled*(g.size*fade)));
                    continue;
                }
                if(g.runs)
                {
                    Pose(g.stuff,Matrix4x4.TRS(p,Quaternion.Euler(g.seed*900+g.age*900,g.seed*521,g.age*700*g.swirl),Vector3.one*(g.size*Mathf.Min(1,4*(1-g.age/g.life)))));
                    continue;
                }
                float t=Progress(g), u=1-t;
                var c=Control(g);
                if(g.stuff is Sand or Clay)
                {
                    // Sand is a streak and clay a rope, both along the way they fly.
                    var ahead=(g.bend-g.ground)*(u*u)+(c-g.bend)*(2*u*t)+(mouth-c)*(t*t);
                    if(ahead.sqrMagnitude<1e-8f) ahead=way;
                    Pose(g.stuff,Matrix4x4.TRS(p,Quaternion.LookRotation(ahead)*Quaternion.Euler(0,0,g.seed*900+g.age*150*g.swirl),
                        (g.stuff==Sand?new Vector3(.8f,.8f,3.4f):new Vector3(.62f,.5f+.25f*g.seed,2.1f-.7f*g.seed))*(g.size*Mathf.Lerp(1,.55f,t*t))));
                    continue;
                }
                float size=g.size*Mathf.Lerp(1,.55f,t*t);
                // Chips are flat and tumble fast.
                float spin=g.stuff switch { Dense=>.85f, Basalt=>1.45f, >=Rock=>2.2f, _=>1 };
                var shape=g.stuff>=Rock?new Vector3(1.35f,.34f,.75f+.5f*g.seed):new Vector3(1.2f-.4f*g.seed,.8f+.4f*g.seed,1);
                Pose(g.stuff,Matrix4x4.TRS(p,Quaternion.Euler(g.seed*900+g.age*700*spin,g.seed*521,g.age*430*g.swirl*spin),shape*size));
            }
        }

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

        void Draw(Vector3 middle)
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
            var bounds=new Bounds(middle,Vector3.one*40);
            for(int k=0;k<Batches;k++)
                if(posed[k]>0) Graphics.RenderMeshInstanced(new RenderParams(stuffs[k]) { shadowCastingMode=ShadowCastingMode.Off, receiveShadows=true, worldBounds=bounds },clod,0,poses,posed[k],starts[k]);
        }

        // What is left of another pilot's hose at this one's ears. The own one is in his hands.
        float Reach(Vector3 mouth)
        {
            if(own==null) return Hearing.Glove(game,muffle);
            var sky=game.weather.Surroundings;
            float metres=(mouth-game.eyes.transform.position).magnitude;
            if(sky==null || game.weather.StormSound==null || metres>=Earshot) return 0;
            float open=game.weather.StormSound.Exposure;
            cutoff=Mathf.Min(game.Passage.Cutoff,Hearing.Aperture(sky.Cutoff(metres),open));
            return 4/(4+metres)*(1-metres/Earshot)*game.Passage.Gain*Mathf.Lerp(.05f,1,open)*
                Hearing.Level(game.weather.LocalAir.Density)*(1-sky.Here.Submerged);
        }

        internal void Vent()
        {
            vent.volume=.45f*game.Settings.cues*(game.sounds?game.sounds.Others:1);
            vent.Play();
        }

        void Sound(in Source hose,GroundTool.Layer layer,float dt)
        {
            var doing=hose.Doing;
            // The tool runs on and on, so it steps back for a piece like every steady voice.
            float contact=game.Settings.cues*work*(game.sounds ? game.sounds.Others : 1)*Reach(hose.Mouth);
            // Keep the same balance through spin-down. Only a fresh cut starts loud again.
            if(doing==GroundTool.Work.Take) diggingSeconds+=dt;
            else if(doing!=GroundTool.Work.None || work<=0) diggingSeconds=0;
            float lift=own==null && diggingSeconds>0 && game.sounds ? game.sounds.WorkshopLift : 0;
            // Give back 6 dB of the Workshop boost immediately and another 6 over four seconds.
            float loud=contact;
            if(lift>0) loud*=Mathf.Pow(Mathf.Lerp(.5f,.25f,diggingSeconds/4),lift);
            float hard=doing is GroundTool.Work.Take or GroundTool.Work.Bore?mix.w:0;
            // Only the local beam knows the layer at its cutting face. Loose gravel
            // chatters. In solid rock fewer, longer fractures carry over a lower
            // beam tone. Keep the same quiet chip gains and the 150 ms spacing.
            var (tone,tumble,chip,rate)=layer switch
            {
                GroundTool.Layer.Broken => (1f,1.08f,1.12f,14f),
                GroundTool.Layer.Firm => (.91f,.82f,.82f,5f),
                GroundTool.Layer.Dense => (.81f,.63f,.59f,2.5f),
                _ => (1f,1f,1f,11f)
            };
            if(work>0)
            {
                float earth=(own==null?.4f:.13f)*loud*math.dot(mix,new float4(1,.15f,.45f,.6f));
                float sand=.50f*contact*mix.y;
                float pouring=(doing==GroundTool.Work.Give?.76f:.87f)+.06f*Mathf.PerlinNoise1D(Time.time*1.7f);
                float digging=(doing==GroundTool.Work.Give?.86f:1)*(.94f+.1f*Mathf.PerlinNoise1D(Time.time*1.3f));
                if(own==null)
                {
                    if(!hum.isPlaying) { hum.Play(); rush.Play(); pour.Play(); }
                    hum.volume=.09f*loud;
                    hum.pitch=game.Cutter.CutTone*Mathf.Lerp(.62f,1+.22f*hose.Level,Mathf.SmoothStep(0,1,work))*(1-.10f*hard)*tone;
                    (rush.volume,pour.volume)=(earth,sand);
                    (rush.pitch,pour.pitch)=(digging*tumble,pouring);
                }
                else if(game.sounds)
                {
                    // Only the louder material travels. The motor stays in the grip.
                    game.sounds.Nearby.Offer(game,CrewVoices.Kind.Hose,this,hose.Mouth,
                        sand>earth?own.pour.clip:own.rush.clip,Mathf.Max(sand,earth),sand>earth?pouring:digging,cutoff);
                }
            }
            else if(hum && hum.isPlaying) { hum.Stop(); rush.Stop(); pour.Stop(); }
            bool lit=hard>.3f && doing!=GroundTool.Work.None;
            if(glow.enabled!=lit) glow.enabled=lit;
            if(lit)
            {
                glow.transform.position=hose.Contact+((own==null?game.eyes.transform.position:hose.Mouth)-hose.Contact).normalized*.6f;
                glow.intensity=hard*(.16f+.12f*Mathf.PerlinNoise1D(Time.time*13));
            }
            if(doing==GroundTool.Work.None) return;
            var mouth=hose.Mouth;
            void Hit(AudioClip clip,float pitch,float level)
            {
                if(!clip || level*contact<=0) return;
                if(own!=null)
                {
                    if(game.sounds) game.sounds.Nearby.Offer(game,CrewVoices.Kind.Stone,this,mouth,clip,level*contact,pitch,cutoff);
                    return;
                }
                foreach(var source in stones)
                {
                    if(source.isPlaying) continue;
                    source.pitch=pitch;
                    source.volume=level*contact;
                    source.clip=clip;
                    source.Play();
                    break;
                }
            }
            if(plop) Hit(slaps.Next(),Random.Range(.62f,.85f),Random.Range(.15f,.25f)*mix.z);
            plop=false;
            // There are no stones in a dune, and few in clay.
            float loam=5*mix.x+mix.z, ledge=rate*mix.w;
            if(loam+ledge<.05f) return;
            click-=dt*(loam+ledge);
            if(click>0) return;
            click=Random.Range(.4f,1.9f);
            if(Random.value*(loam+ledge)<ledge)
            {
                // One that comes too early is left out. Kept for later it would beat in time.
                if(Time.time-chipped<Apart) return;
                // Chips bypass Workshop. Share 10 dB of its lift without boosting the other stones.
                contact*=Mathf.Lerp(1,3.2f,lift);
                chipped=Time.time;
                Hit(chips.Next(),Random.Range(.8f,1.15f)*chip,Random.Range(.12f,.24f));
            }
            else Hit(knocks[Random.Range(0,knocks.Length)],Random.Range(.7f,1.25f),Random.Range(.03f,.09f));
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
            foreach(var o in new Object[] { powder,ember,clod }) if(o) Object.Destroy(o);
            foreach(var o in stuffs) if(o) Object.Destroy(o);
            if(haze) Object.Destroy(haze.gameObject);
            if(sparks) Object.Destroy(sparks.gameObject);
            if(glow) Object.Destroy(glow.gameObject);
            if(paths.IsCreated) paths.Dispose();
            hiss?.Dispose();
            if(hum)
            {
                Object.Destroy(hum.clip);
                foreach(var knock in knocks) Object.Destroy(knock);
                Object.Destroy(hum.gameObject);
            }
            if(own==null) Shader.SetGlobalVector(StepId,Vector4.zero);
        }
    }
}
