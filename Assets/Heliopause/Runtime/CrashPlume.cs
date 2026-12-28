using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // What a crash throws up, how it sounds through the hull and how it shakes
    // the crew. Dust and clods live in planet metres around the point of impact.
    // The clods fly under this world's gravity and the dust sinks through its
    // air, so on a small world both hang for a long time. Other pilots get the
    // same cloud from the stroke itself: nothing here is ever sent.
    public sealed class CrashPlume
    {
        const int Puffs=190, Clods=360;
        struct Parcel
        {
            internal Vector3 p, v;
            internal float age, life, size, seed, load;
        }

        readonly Parcel[] dust=new Parcel[Puffs], clods=new Parcel[Clods];
        readonly ParticleSystem.Particle[] particles=new ParticleSystem.Particle[Puffs];
        readonly Matrix4x4[] stones=new Matrix4x4[Clods];
        int dustCount, clodCount;
        System.Random random=new(1);
        double east, north, height;
        int world=-1;
        ParticleSystem cloud;
        Material powder, soil;
        Mesh clod;
        AudioSource rumble, grind;
        float throwing, trickle, trauma, carry;
        Vector3 sway, swayRate, lastVelocity;
        Expedition game;
        Vector3 heldPosition;
        Quaternion heldRotation;
        bool shaken;
        int warmed;
        BuriedPanes panes;

        internal int DustCount => dustCount;
        internal int ClodCount => clodCount;
        internal float Trauma => trauma;

        float Unit() => (float)random.NextDouble();

        internal static Color Tint(int world,double east,double north,float rock)
        {
            var loose=world switch
            {
                0 => new Color(.125f,.086f,.055f),
                1 => new Color(.34f,.165f,.075f),
                2 => new Color(.150f,.118f,.082f),
                _ => new Color(.62f,.68f,.74f)
            };
            loose=Color.Lerp(loose,new Color(.47f,.225f,.072f),OceanWorld.SandAt(world,east,north).loose);
            return Color.Lerp(loose,new Color(.20f,.21f,.215f),rock);
        }

        void Ready()
        {
            if(cloud) return;
            var go=new GameObject("Crash dust");
            go.transform.SetParent(game.weather.transform,false);
            cloud=go.AddComponent<ParticleSystem>();
            cloud.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var emission=cloud.emission;
            emission.enabled=false;
            var main=cloud.main;
            main.maxParticles=Puffs;
            main.playOnAwake=false;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.simulationSpeed=0;
            powder=new Material(Resources.Load<Shader>("JetDust"));
            var draw=go.GetComponent<ParticleSystemRenderer>();
            draw.sharedMaterial=powder;
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.sortMode=ParticleSystemSortMode.Distance;
            draw.maxParticleSize=1.4f;
            go.layer=LayerMask.NameToLayer("TransparentFX");
            soil=new Material(Resources.Load<Shader>("PackedSoil")) { enableInstancing=true };
            clod=new Mesh { name="Clod" };
            System.Collections.Generic.List<Vector3> points=new(), normals=new();
            var indices=new System.Collections.Generic.List<int>();
            Rubble.Lump(points,normals,indices,Vector3.zero,Quaternion.identity,new Vector3(.5f,.36f,.44f),0,7);
            clod.SetVertices(points);
            clod.SetNormals(normals);
            clod.SetTriangles(indices,0);
            AudioSource Voice(string name,float seconds,Func<float,float,float> wave)
            {
                var source=go.AddComponent<AudioSource>();
                source.clip=Synthesize(name,seconds,wave);
                source.loop=true;
                source.playOnAwake=false;
                source.spatialBlend=0;
                source.volume=0;
                return source;
            }
            // The hull carries the ground as a low roar with grit running over
            // it. Two looped noises, shaped by the work done on the soil.
            float slow=0,deep=0;
            rumble=Voice("Ground through the hull",4,(white,t)=>
            {
                slow+=.012f*(white-slow);
                deep+=.03f*(slow-deep);
                return 34*deep*(1+.35f*Mathf.Sin(t*21));
            });
            float held=0;
            grind=Voice("Soil on the plating",3,(white,t)=>
            {
                held=Mathf.Abs(white)>.93f ? white : held*.90f;
                return .75f*held+.09f*white;
            });
        }

        static AudioClip Synthesize(string name,float seconds,Func<float,float,float> wave)
        {
            const int rate=24000, blend=2400;
            int n=(int)(seconds*rate);
            var noise=new System.Random(4099);
            var data=new float[n+blend];
            for(int i=0;i<data.Length;i++) data[i]=Mathf.Clamp(wave((float)(2*noise.NextDouble()-1),i/(float)rate),-1,1);
            // Fold the tail into the head so the loop has no seam.
            for(int i=0;i<blend;i++) data[i]=Mathf.Lerp(data[n+i],data[i],i/(float)blend);
            Array.Resize(ref data,n);
            var clip=AudioClip.Create(name,n,1,rate,false);
            clip.SetData(data,0);
            return clip;
        }

        void Move(double e,double n,double h,int planet)
        {
            if(world==planet && Math.Abs(e-east)+Math.Abs(ImpactField.Wrap(n-north))<600 && dustCount+clodCount>0) return;
            east=e;
            north=n;
            height=h;
            world=planet;
            dustCount=clodCount=0;
        }

        Vector3 Local(double e,double n,double h) => new((float)(e-east),(float)(h-height),(float)ImpactField.Wrap(n-north));

        // Throw soil from a ring round the hull. Speed is that of the strike.
        void Burst(Vector3 mouth,float ring,float speed,Vector3 course,int puffs,int lumps,float rock)
        {
            float lift=Mathf.Min(34,4+.17f*speed);
            float load=Mathf.Lerp(1,.45f,rock);
            for(int i=0;i<puffs && dustCount<Puffs;i++)
            {
                float a=Unit()*2*Mathf.PI,u=Unit();
                var out_=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                dust[dustCount++]=new Parcel { p=mouth+out_*(ring*(.6f+.7f*Unit()))+Vector3.up*(.4f+Unit()),
                    v=out_*(lift*(.25f+.55f*u))+Vector3.up*(lift*(.2f+1.0f*Unit()*Unit()))+course*(.12f*Unit()),
                    life=(9+17*Unit())/Mathf.Sqrt(Mathf.Max(.4f,Orbit.GravityAt(0)/1.8f)), size=2.6f+6*Unit()+.10f*lift, seed=Unit(), load=load*(.55f+.45f*Unit()) };
            }
            for(int i=0;i<lumps && clodCount<Clods;i++)
            {
                float a=Unit()*2*Mathf.PI,size=.06f+.75f*Mathf.Pow(Unit(),5);
                var out_=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                clods[clodCount++]=new Parcel { p=mouth+out_*(ring*(.8f+.4f*Unit())),
                    v=(out_*(.35f+.65f*Unit())+Vector3.up*(.4f+.9f*Unit()))*(lift*(.3f+.5f*Unit())/(1+size))+course*(.10f*Unit()),
                    size=size, seed=Unit(), life=60 };
            }
        }

        void Colour(int planet,float rock)
        {
            var tint=Tint(planet,east,north,rock);
            soil.SetVector("_Tint",tint);
            var pale=planet==3 ? new Color(.70f,.80f,.92f) : Color.Lerp(tint,Color.white,.10f)*2.3f;
            powder.SetVector("_Powder",new Vector4(pale.r,pale.g,pale.b,planet==3?1:.8f));
        }

        internal void Strike(Expedition owner,float speed)
        {
            game=owner;
            Ready();
            var flight=game.Local;
            Move(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y,OceanWorld.World);
            random=new System.Random(unchecked((int)OceanWorld.SiteSeed(world,(int)Math.Floor(east),(int)Math.Floor(north))));
            Colour(world,flight.Soil.Rock);
            Throw(speed,.35f+speed/400);
            trauma=1;
        }

        void Throw(float speed,float share)
        {
            var flight=game.Local;
            var mouth=Local(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y)+flight.Soil.Mouth;
            if(OceanWorld.TryGround(east+mouth.x,north+mouth.z,out float top)) mouth.y=top-(float)height;
            Burst(mouth,2.2f,speed,flight.Velocity,(int)(105*share),(int)(190*share),flight.Soil.Rock);
        }

        // The last of the soil comes down against the hull and runs off it.
        internal void Settle(Expedition owner,float volume)
        {
            trickle=Mathf.Clamp(volume/60,.4f,1);
            Throw(Mathf.Min(120,game.Local.Soil.EntrySpeed),.5f);
        }

        internal void Shed(Expedition owner,float speed,float dt)
        {
            game=owner;
            Ready();
            var flight=game.Local;
            Move(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y,OceanWorld.World);
            Colour(OceanWorld.World,0);
            trickle=Mathf.Max(trickle,.8f);
            trauma=Mathf.Max(trauma,.28f+.03f*speed);
            carry+=dt*26;
            for(;carry>=1;carry--)
            {
                var skin=HullForm.Current.skin;
                var p=game.Rotation*skin[random.Next(skin.Length)].point+
                    Local(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y);
                if(!OceanWorld.TryGround(east+p.x,north+p.z,out float top) || p.y+height>top+6 || p.y+height<top-1) continue;
                if(clodCount<Clods) clods[clodCount++]=new Parcel { p=p,v=flight.Velocity*.6f+UnityEngine.Random.insideUnitSphere,
                    size=.08f+.4f*Mathf.Pow(Unit(),3),seed=Unit(),life=60 };
                if(dustCount<Puffs && Unit()<.4f) dust[dustCount++]=new Parcel { p=p,v=flight.Velocity*.3f,
                    life=5+6*Unit(),size=1.6f+2*Unit(),seed=Unit(),load=.5f };
            }
        }

        // Another pilot's stroke has just arrived. Raise its cloud here as well.
        internal void Echo(Expedition owner,int planet,in GroundStroke stroke)
        {
            if(planet!=OceanWorld.World || owner.InOrbit || stroke.op is not (GroundStroke.Op.Press or GroundStroke.Op.Furrow)) return;
            double dx=stroke.east-owner.Latitude*OceanWorld.Radius, dz=ImpactField.Wrap(stroke.north-owner.SurfaceAngle*OceanWorld.Radius);
            if(dx*dx+dz*dz>3000d*3000) return;
            game=owner;
            Ready();
            if(!OceanWorld.TryGround(stroke.east,stroke.north,out float top)) return;
            Move(stroke.east,stroke.north,top,planet);
            random=new System.Random(unchecked((int)(stroke.seed*int.MaxValue)));
            float rock=GroundMatter.Bedrock(planet,stroke.east,stroke.north,top,Vector3.up);
            Colour(planet,rock);
            float force=stroke.op==GroundStroke.Op.Press ? Mathf.Clamp01(stroke.depth/12) : .3f;
            Burst(Local(stroke.east,stroke.north,top),stroke.radius,40+160*force,Vector3.zero,(int)(20+50*force),(int)(30+70*force),rock);
        }

        internal void Tick(Expedition owner,float dt)
        {
            game=owner;
            Feel(dt);
            Ready();
            var flight=game.Local;
            if(flight.Digging)
            {
                carry+=dt*Mathf.Min(170,3*flight.Velocity.magnitude);
                if(carry>=8)
                {
                    if(!flight.Ploughing)
                    {
                        // A passenger's machine never saw the strike itself.
                        Move(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y,OceanWorld.World);
                        Colour(world,0);
                    }
                    Throw(flight.Velocity.magnitude,carry/60);
                    carry=0;
                }
            }
            Sound(dt);
            var g=Vector3.down*Orbit.GravityAt(0);
            float air=Mathf.Max(.03f,Squall.DensityAt(0));
            var wind=game.weather.Airflow.Wind*.55f;
            for(int i=dustCount-1;i>=0;i--)
            {
                ref var puff=ref dust[i];
                puff.age+=dt;
                if(puff.age>=puff.life) { puff=dust[--dustCount]; continue; }
                // Fine soil gives up its speed to the air, then only sinks.
                float slow=1-Mathf.Exp(-dt*1.5f*air);
                puff.v+=slow*(wind+g*(.22f/air)-puff.v);
                puff.p+=puff.v*dt;
                if(OceanWorld.TryFloor(east+puff.p.x,north+puff.p.z,out float floor) && puff.p.y+height<floor+.5f)
                {
                    puff.p.y=floor+.5f-(float)height;
                    puff.v.y=Mathf.Max(0,puff.v.y);
                }
            }
            for(int i=clodCount-1;i>=0;i--)
            {
                ref var lump=ref clods[i];
                lump.age+=dt;
                if(lump.age>=lump.life) { lump=clods[--clodCount]; continue; }
                if(lump.life<60) { lump.p.y-=dt*.12f; continue; }
                lump.v+=g*dt-lump.v*(.06f*air*dt);
                lump.p+=lump.v*dt;
                if(!OceanWorld.TryFloor(east+lump.p.x,north+lump.p.z,out float floor) || lump.p.y+height>floor+.15f*lump.size) continue;
                // It lands, stays for a while and works into the loose ground.
                lump.p.y=floor+.15f*lump.size-(float)height;
                lump.v=Vector3.zero;
                lump.life=59;
                lump.age=Mathf.Max(lump.age,54);
            }
            Submit();
            Warm();
        }

        // The soil at the windows, once the ground of this frame is in place.
        internal void Press(Expedition owner)
        {
            panes??=new BuriedPanes();
            panes.Tick(owner);
        }

        // Draw one invisible clod, sheet and puff as the game starts, or the
        // first crash would stop the picture while its shader is prepared.
        void Warm()
        {
            if(warmed>3 || !game.eyes || !SystemInfo.supportsInstancing) return;
            warmed++;
            var eye=game.eyes.transform;
            stones[0]=Matrix4x4.TRS(eye.position+eye.forward*4,Quaternion.identity,Vector3.one*1e-4f);
            var draw=new RenderParams(soil) { shadowCastingMode=ShadowCastingMode.On,receiveShadows=true, layer=Sightlines.Landscape,
                worldBounds=new Bounds(eye.position,Vector3.one*20) };
            Graphics.RenderMeshInstanced(draw,clod,0,stones,1);
            Graphics.RenderMesh(draw,clod,0,stones[0]);
            particles[0]=new ParticleSystem.Particle { position=eye.position+eye.forward*4,startSize=1e-3f,startLifetime=9,remainingLifetime=5,startColor=new Color(0,0,0,.01f) };
            cloud.Play(false);
            cloud.SetParticles(particles,1);
        }

        void Submit()
        {
            var inverse=Quaternion.Inverse(game.Rotation);
            var origin=Local(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,game.Local.Position.y);
            if(world!=OceanWorld.World || game.InOrbit || origin.sqrMagnitude>4e6f) dustCount=clodCount=0;
            if(dustCount==0)
            {
                if(cloud.isPlaying) cloud.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            else
            {
                if(!cloud.isPlaying) cloud.Play(false);
                for(int i=0;i<dustCount;i++)
                {
                    ref var puff=ref dust[i];
                    float t=puff.age/puff.life;
                    particles[i]=new ParticleSystem.Particle
                    {
                        position=inverse*(puff.p-origin), rotation=puff.seed*360+puff.age*(puff.seed-.5f)*14,
                        startSize=puff.size*(.45f+1.5f*(1-Mathf.Exp(-puff.age*.55f))),
                        startLifetime=puff.life, remainingLifetime=puff.life-puff.age,
                        startColor=new Color(puff.seed,t,puff.load,puff.load*Mathf.SmoothStep(0,1,t*30)*Mathf.Pow(1-t,1.2f)*.9f)
                    };
                }
                cloud.SetParticles(particles,dustCount);
            }
            if(clodCount==0 || !SystemInfo.supportsInstancing) return; // A host without a screen.
            for(int i=0;i<clodCount;i++)
            {
                ref var lump=ref clods[i];
                float spin=lump.life<60 ? lump.seed*900 : lump.age*(120+400*lump.seed)+lump.seed*900;
                stones[i]=Matrix4x4.TRS(inverse*(lump.p-origin),inverse*Quaternion.Euler(spin,spin*.63f,lump.seed*360),
                    new Vector3(1.25f-.5f*lump.seed,.7f+.6f*lump.seed,1)*lump.size);
            }
            var draw=new RenderParams(soil) { shadowCastingMode=ShadowCastingMode.On, receiveShadows=true, layer=Sightlines.Landscape,
                worldBounds=new Bounds(Vector3.zero,Vector3.one*4000) };
            Graphics.RenderMeshInstanced(draw,clod,0,stones,clodCount);
        }

        void Sound(float dt)
        {
            var flight=game.Local;
            float work=flight.Digging ? Mathf.Clamp01(.35f+flight.Velocity.magnitude/90) : 0;
            throwing=Mathf.Lerp(throwing,work,1-Mathf.Exp(-dt*(work>throwing?40:3.2f)));
            trickle=Mathf.MoveTowards(trickle,0,dt*.17f);
            float level=game.Lost || AudioListener.pause ? 0 : game.Settings.cabin*(flight.InGround ? 1 : .5f)*game.Passage.Gain;
            void Set(AudioSource voice,float volume,float pitch)
            {
                voice.volume=volume;
                voice.pitch=pitch;
                if(volume>.004f && !voice.isPlaying) voice.Play();
                else if(volume<=.004f && voice.isPlaying) voice.Stop();
            }
            Set(rumble,level*Mathf.Clamp01(throwing+.28f*trickle*(flight.Breakout>0?1:.4f)),.8f+.35f*throwing);
            Set(grind,level*(.55f*throwing+.24f*trickle),.62f+.5f*throwing);
        }

        // The body goes on as the ship stops, then the belts pull it back.
        void Feel(float dt)
        {
            if(!(dt>0)) return;
            var flight=game.Local;
            var change=Quaternion.Inverse(game.Rotation)*(lastVelocity-flight.Velocity);
            lastVelocity=flight.Velocity;
            // A passenger gets a few poses a second, so the stop can be one step.
            bool stop=flight.Follows && flight.InGround && change.sqrMagnitude>64;
            if(stop) trauma=Mathf.Max(trauma,Mathf.Clamp01(change.magnitude/40));
            bool hard=flight.Digging || stop || flight.Crashes>0 && change.sqrMagnitude>16;
            if(hard) swayRate+=Vector3.ClampMagnitude(change*.10f,2.6f);
            if(flight.Digging) trauma=Mathf.Max(trauma,Mathf.Clamp01(.3f+flight.Velocity.magnitude/110));
            for(float left=Mathf.Min(dt,.1f);left>0;left-=1f/120)
            {
                float step=Mathf.Min(left,1f/120);
                swayRate+=(-sway*190-swayRate*15)*step;
                sway=Vector3.ClampMagnitude(sway+swayRate*step,.17f);
            }
            trauma=Mathf.MoveTowards(trauma,0,dt*.75f);
            bool wanted=trauma>.001f || sway.sqrMagnitude>1e-7f;
            if(wanted==shaken) return;
            shaken=wanted;
            if(wanted)
            {
                RenderPipelineManager.beginCameraRendering+=Shake;
                RenderPipelineManager.endCameraRendering+=Still;
            }
            else
            {
                RenderPipelineManager.beginCameraRendering-=Shake;
                RenderPipelineManager.endCameraRendering-=Still;
            }
        }

        // Only the picture shakes. Aim, reach and the walking body stay put.
        void Shake(ScriptableRenderContext context,Camera camera)
        {
            if(!game || camera!=game.eyes) return;
            var eye=camera.transform;
            heldPosition=eye.localPosition;
            heldRotation=eye.localRotation;
            bool seen=game.Seat!=Expedition.Station.Riding && !game.Outside;
            float t=Time.time*23, force=trauma*trauma*(game.Exterior ? .25f : seen ? 1 : .3f);
            float N(float lane) => 2*Mathf.PerlinNoise(t,lane)-1;
            if(!game.Exterior && seen) eye.position+=sway+eye.rotation*new Vector3(N(1),N(5),N(9))*(.05f*force);
            eye.localRotation*=Quaternion.Euler(2.6f*force*N(13),2.0f*force*N(17),3.2f*force*N(21));
        }

        void Still(ScriptableRenderContext context,Camera camera)
        {
            if(!game || camera!=game.eyes) return;
            camera.transform.localPosition=heldPosition;
            camera.transform.localRotation=heldRotation;
        }

        internal void Dispose()
        {
            RenderPipelineManager.beginCameraRendering-=Shake;
            RenderPipelineManager.endCameraRendering-=Still;
            panes?.Dispose();
            if(!cloud) return;
            Object.Destroy(rumble.clip);
            Object.Destroy(grind.clip);
            Object.Destroy(cloud.gameObject);
            Object.Destroy(powder);
            Object.Destroy(soil);
            Object.Destroy(clod);
        }
    }

    // Soil that stands against the windows of a buried ship. The ground outside
    // is a surface seen from above, so each pane under it gets its own sheet of
    // earth on the outer face, up to the level of the ground at that point.
    sealed class BuriedPanes
    {
        const int Across=4, Up=10;
        readonly System.Collections.Generic.List<Vector3> points=new(), normals=new();
        readonly System.Collections.Generic.List<Vector2> depths=new();
        readonly System.Collections.Generic.List<int> indices=new();
        GameObject sheet;
        Mesh mesh;
        Material soil;
        bool dirty=true, listening;

        void Touched(int world,double x,double z,float radius) => dirty=true;

        internal void Tick(Expedition game)
        {
            var flight=game.Local;
            bool wanted=Kestrel.Active && Fleet.Active.Plan==null && (flight.Embedded || flight.InGround && !flight.Digging);
            Shader.SetGlobalFloat("_HullBuried",flight.InGround ? 1 : 0);
            if(!wanted)
            {
                if(sheet && sheet.activeSelf) sheet.SetActive(false);
                dirty=true;
                return;
            }
            if(!listening)
            {
                listening=true;
                ImpactField.Changed+=Touched;
            }
            // The new ground is published over the next few frames.
            if(!dirty && flight.Breakout==0 && Time.frameCount%30!=0) return;
            dirty=false;
            if(!sheet)
            {
                mesh=new Mesh { name="Soil at the glass" };
                soil=new Material(Resources.Load<Shader>("PackedSoil"));
                soil.SetFloat("_Pressed",1);
                sheet=new GameObject("Soil at the glass");
                sheet.AddComponent<MeshFilter>().sharedMesh=mesh;
                var draw=sheet.AddComponent<MeshRenderer>();
                draw.sharedMaterial=soil;
                draw.shadowCastingMode=ShadowCastingMode.Off;
            }
            soil.SetVector("_Tint",CrashPlume.Tint(OceanWorld.World,flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,0));
            points.Clear();
            normals.Clear();
            depths.Clear();
            indices.Clear();
            var pose=game.Rotation;
            foreach(var pane in KestrelHull.Glass)
            {
                var out_=pane.rotation*Vector3.forward;
                float half=.5f*pane.size.z+.09f;
                int first=points.Count;
                bool buried=false;
                for(int j=0;j<=Up;j++)
                for(int i=0;i<=Across;i++)
                {
                    var p=pane.center+pane.rotation*new Vector3((i/(float)Across-.5f)*pane.size.x,(j/(float)Up-.5f)*pane.size.y,half);
                    float over=flight.SoilOver(pose,p);
                    buried|=over>-.3f;
                    points.Add(p);
                    normals.Add(-out_);
                    depths.Add(new Vector2(over,0));
                }
                if(!buried)
                {
                    points.RemoveRange(first,points.Count-first);
                    normals.RemoveRange(first,normals.Count-first);
                    depths.RemoveRange(first,depths.Count-first);
                    continue;
                }
                for(int j=0;j<Up;j++)
                for(int i=0;i<Across;i++)
                {
                    int a=first+j*(Across+1)+i, b=a+1, c=a+Across+1, d=c+1;
                    indices.Add(a); indices.Add(b); indices.Add(c);
                    indices.Add(b); indices.Add(d); indices.Add(c);
                }
            }
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0,depths);
            mesh.SetTriangles(indices,0);
            sheet.SetActive(indices.Count>0);
        }

        internal void Dispose()
        {
            if(listening) ImpactField.Changed-=Touched;
            Shader.SetGlobalFloat("_HullBuried",0);
            if(!sheet) return;
            Object.Destroy(sheet);
            Object.Destroy(mesh);
            Object.Destroy(soil);
        }
    }
}
