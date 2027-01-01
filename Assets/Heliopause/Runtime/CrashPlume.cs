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
            internal bool burst;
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
        DoorEarth doors;
        Crust crust;
        internal int SlabCount => crust?.Count ?? 0;
        // Cracks round a hull that is being pulled: how far they have run and how wide
        // they gape, in metres. Then seconds for which earth still streams off her.
        float cracked, gaping, streaming, torn, jet;
        GroundStroke split;
        bool echoed;

        // Earth on the deck of this ship and of the nearest wreck of somebody else.
        HullLoad own, other;
        float falling;
        internal float Load => own?.Volume ?? 0;

        internal int DustCount => dustCount;
        internal int ClodCount => clodCount;
        internal float Trauma => trauma;

        float Unit() => (float)random.NextDouble();

        internal static Color Tint(int world,double east,double north,float rock)
        {
            var loose=world switch
            {
                0 => new Color(.146f,.112f,.078f),
                1 => new Color(.34f,.165f,.075f),
                2 => new Color(.150f,.118f,.082f),
                4 => new Color(.40f,.385f,.36f),
                _ => new Color(.62f,.68f,.74f)
            };
            loose=Color.Lerp(loose,new Color(.47f,.225f,.072f),OceanWorld.SandAt(world,east,north).loose);
            return Color.Lerp(loose,new Color(.20f,.21f,.215f),rock);
        }

        internal static Color CutTint(int world,double east,double north,Matter matter) =>
            matter>=Matter.Quartz ? OreEye.Tint(matter).linear : Tint(world,east,north,matter==Matter.Rock?1:0);

        // Lumps and heaps are lit without the bounce of the ground around them.
        internal static Color Lit(Color tint) => Color.Lerp(tint,Color.white*tint.grayscale,.25f)*1.4f;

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
            crust=new Crust();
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

        internal static AudioClip Synthesize(string name,float seconds,Func<float,float,float> wave)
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
            if(world==planet && Math.Abs(e-east)+Math.Abs(ImpactField.Wrap(planet,n-north))<600 && dustCount+clodCount>0) return;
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
                    burst=true, life=(9+17*Unit())/Mathf.Sqrt(Mathf.Max(.4f,Orbit.GravityAt(0)/1.8f)), size=2.6f+6*Unit()+.10f*lift, seed=Unit(), load=load*(.55f+.45f*Unit()) };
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

        void Colour(int planet,float rock,float snow=0)
        {
            var tint=Tint(planet,east,north,rock);
            soil.SetVector("_Tint",Lit(tint));
            var pale=planet==3 ? new Color(.70f,.80f,.92f) : Color.Lerp(tint,Color.white,.10f)*2.3f;
            pale=Color.Lerp(pale,new Color(.70f,.80f,.92f),.85f*snow);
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
            Throw(speed,.35f+speed/400,flight.Soil.Mouth,flight.Soil.Rock);
            trauma=1;
        }

        void Throw(float speed,float share,Vector3 from,float rock)
        {
            var flight=game.Local;
            var mouth=Local(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y)+from;
            if(OceanWorld.TryGround(east+mouth.x,north+mouth.z,out float top)) mouth.y=top-(float)height;
            Burst(mouth,2.2f,speed,flight.Velocity,(int)(105*share),(int)(190*share),rock);
        }

        // The last of the soil comes down against the hull and runs off it.
        internal void Settle(Expedition owner,float volume)
        {
            trickle=Mathf.Clamp(volume/60,.4f,1);
            Throw(Mathf.Min(120,game.Local.Soil.EntrySpeed),.5f,game.Local.Soil.Mouth,game.Local.Soil.Rock);
        }

        internal void Shed(Expedition owner,float speed,float dt)
        {
            game=owner;
            Ready();
            var flight=game.Local;
            Move(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y,OceanWorld.World);
            Colour(OceanWorld.World,0);
            trickle=Mathf.Max(trickle,.4f+.4f*Mathf.Min(1,speed));
            trauma=Mathf.Max(trauma,.12f+.22f*flight.Straining+.05f*Mathf.Min(3,speed));
            // It smokes out of the seam in short jets while she strains, now here and now
            // there, and all round her once she moves.
            jet-=dt;
            if(jet<=0 && flight.Straining>.2f)
            {
                jet=.06f+.22f*Unit()*(1.3f-flight.Straining);
                if(Seam(out var from,out var away)) Spurt(from,away,.35f+.65f*flight.Straining);
            }
            carry+=dt*(4+26*Mathf.Min(1.5f,speed));
            for(;carry>=1;carry--)
            {
                if(!Seam(out var p,out var way)) continue;
                if(clodCount<Clods) clods[clodCount++]=new Parcel { p=p,v=flight.Velocity*.5f+Hop(.25f+.5f*Unit())*(Vector3.up+.7f*way+.4f*UnityEngine.Random.insideUnitSphere),
                    size=.06f+.36f*Mathf.Pow(Unit(),3),seed=Unit(),life=60 };
                if(Unit()<.3f) Puff(p,flight.Velocity*.3f+.4f*way,4+4*Unit(),1.2f+1.6f*Unit(),.42f);
            }
        }

        // Speed that throws something so many metres high in a gravity like Vesper's. The
        // same blow throws it higher on a small world.
        static float Hop(float metres) => Mathf.Sqrt(3.94f*metres*Mathf.Pow(Orbit.GravityAt(0),.65f));

        // A place where the ground meets the skin of the hull, and the way out from there.
        bool Seam(out Vector3 at,out Vector3 away)
        {
            var flight=game.Local;
            var ship=Local(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y);
            var skin=HullForm.Current.skin;
            for(int i=0;i<24;i++)
            {
                var s=skin[random.Next(skin.Length)];
                at=game.Rotation*s.point+ship;
                away=game.Rotation*s.normal;
                if(!OceanWorld.TryFloor(east+at.x,north+at.z,out float top) || Mathf.Abs((float)(at.y+height-top))>.8f) continue;
                at.y=top-(float)height;
                away.y=0;
                away=away.sqrMagnitude>.01f ? away.normalized : Vector3.right;
                at+=.35f*away;
                return true;
            }
            at=away=default;
            return false;
        }

        void Puff(Vector3 at,Vector3 speed,float life,float size,float load)
        {
            if(dustCount<Puffs) dust[dustCount++]=new Parcel { p=at,v=speed,life=life,size=size,seed=Unit(),load=load };
        }

        // Dust under pressure, with some grit in it.
        void Spurt(Vector3 at,Vector3 away,float force)
        {
            var way=(1.2f*Vector3.up+(.4f+.8f*Unit())*away+.3f*UnityEngine.Random.insideUnitSphere).normalized;
            for(int i=0;i<6;i++)
                Puff(at+.1f*i*way,way*(Hop(2.2f*force)*(.35f+.20f*i))+.25f*UnityEngine.Random.insideUnitSphere,1.6f+1.6f*Unit(),.5f+.34f*i,(1.1f-.13f*i)*(.5f+.5f*force));
            for(int i=0;i<3 && clodCount<Clods;i++)
                clods[clodCount++]=new Parcel { p=at,v=Hop(1.3f*force)*(.5f+.6f*Unit())*(way+.35f*UnityEngine.Random.insideUnitSphere),size=.03f+.10f*Unit(),seed=Unit(),life=60 };
        }

        // One heave: the crust jumps all round her, and she shakes to the frame.
        internal void Heave(Expedition owner,float hard)
        {
            for(int i=0;i<(int)(5+9*hard);i++) if(Seam(out var from,out var away)) Spurt(from,away,.5f+.6f*hard);
            for(int i=0;i<(int)(12+22*hard) && clodCount<Clods;i++)
                if(Seam(out var from,out var away)) clods[clodCount++]=new Parcel { p=from+away*(1.6f*Unit()),v=Hop(.3f+1.1f*hard*Unit())*(Vector3.up+.5f*away*Unit()),
                    size=.07f+.34f*Unit()*Unit(),seed=Unit(),life=60 };
            trauma=Mathf.Max(trauma,.38f+.22f*hard);
            throwing=Mathf.Max(throwing,.05f+.08f*hard);
            game.sounds.Heave(HullForm.Current.skin[random.Next(HullForm.Current.skin.Length)].point,.6f*hard);
        }

        // The ground lets go. The crust goes up in slabs and everything loose with it.
        internal void Burst(Expedition owner,float hard)
        {
            crust.Burst(game,hard);
            for(int i=0;i<(int)(10+16*hard);i++) if(Seam(out var from,out var away)) Spurt(from,away,.9f+.7f*hard);
            for(int i=0;i<(int)(30+70*hard) && clodCount<Clods;i++)
                if(Seam(out var from,out var away)) clods[clodCount++]=new Parcel { p=from+away*(2.4f*Unit()),v=Hop(.5f+2.6f*hard*Unit())*(Vector3.up+.7f*away*Unit()+.2f*UnityEngine.Random.insideUnitSphere),
                    size=.08f+.55f*Mathf.Pow(Unit(),3),seed=Unit(),life=60 };
            trauma=Mathf.Max(trauma,.55f+.3f*hard);
            throwing=Mathf.Max(throwing,.12f+.10f*hard);
            game.sounds.Heave(Vector3.zero,hard);
        }

        // Clear of it. What clings to her runs off for some seconds.
        internal void Loose(Expedition owner,float hard)
        {
            streaming=2.5f+2.5f*hard;
            trauma=Mathf.Max(trauma,.35f+.25f*hard);
        }

        void Stream(float dt)
        {
            if(streaming<=0) return;
            streaming-=dt;
            var flight=game.Local;
            var ship=Local(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y);
            var skin=HullForm.Current.skin;
            float amount=Mathf.Clamp01(streaming/3);
            for(torn+=dt*70*amount;torn>=1;torn--)
            {
                var s=skin[random.Next(skin.Length)];
                var at=game.Rotation*s.point;
                // From what was below the ground, off the lower edges.
                if(!split.Valid || (game.Rotation*s.normal).y>.3f || at.y>1) continue;
                if(clodCount<Clods) clods[clodCount++]=new Parcel { p=at+ship,v=flight.Velocity+.35f*UnityEngine.Random.insideUnitSphere,size=.03f+.22f*Mathf.Pow(Unit(),3),seed=Unit(),life=60 };
                if(Unit()<.22f) Puff(at+ship,flight.Velocity*.8f+Vector3.down*.4f,1.6f+1.6f*Unit(),.5f+.8f*Unit(),.34f);
            }
        }

        static readonly int Rupture=Shader.PropertyToID("_Rupture"), RuptureReach=Shader.PropertyToID("_RuptureReach");

        void Crack(in GroundStroke hole,float hard,float give,float strain,bool echo)
        {
            if(echoed!=echo || split.world!=hole.world || !hole.Replaces(split))
            {
                cracked=gaping=0;
                crust.Lay(game,hole,hard);
            }
            split=hole;
            echoed=echo;
            cracked=Mathf.Max(cracked,Mathf.Lerp(1.2f,3+1.6f*hole.Girth,Mathf.Sqrt(give))*Mathf.SmoothStep(0,1,give*9+strain));
            gaping=Crust.Runs(hole.world,hole.east,hole.north) ? 0 : Mathf.Max(gaping,Mathf.Lerp(.035f,.13f,give));
        }

        // The cracks run on with the pull. They stay in the ground that is left standing.
        void Tear(float dt)
        {
            var flight=game.Local;
            bool held=flight.Rupture(out var hole);
            if(held) Crack(hole,flight.Holds,flight.Given,flight.Straining,false);
            bool shown=split.Valid && split.world==OceanWorld.World && !game.InOrbit;
            if(!held && !flight.InGround && gaping>0) gaping=Mathf.Max(.0f,gaping-dt*.004f);
            if(!shown || gaping<=0) { Shader.SetGlobalVector(RuptureReach,Vector4.zero); return; }
            double dx=split.east-game.Latitude*OceanWorld.Radius, dz=ImpactField.Wrap(split.north-game.SurfaceAngle*OceanWorld.Radius);
            if(dx*dx+dz*dz>4e6) { Shader.SetGlobalVector(RuptureReach,Vector4.zero); return; }
            Shader.SetGlobalVector(Rupture,new Vector4((float)dx,(float)dz,Mathf.Atan2(split.axis.y,split.axis.x),split.length));
            Shader.SetGlobalVector(RuptureReach,new Vector4(split.Girth,cracked,gaping,split.seed));
        }

        // Crumbs that a crew brings down with its hands, at a point of the ship.
        internal void Crumble(Expedition owner,Vector3 point,int lumps)
        {
            game=owner;
            Ready();
            var flight=game.Local;
            Move(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y,OceanWorld.World);
            Colour(world,0);
            trickle=Mathf.Max(trickle,.35f);
            var p=Local(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y)+game.Rotation*point;
            for(int i=0;i<lumps && clodCount<Clods;i++)
                clods[clodCount++]=new Parcel { p=p+.45f*UnityEngine.Random.insideUnitSphere,v=.9f*UnityEngine.Random.insideUnitSphere+Vector3.up*.5f,
                    size=.04f+.16f*Unit()*Unit(),seed=Unit(),life=60 };
            if(dustCount<Puffs) dust[dustCount++]=new Parcel { p=p,v=Vector3.up*.3f,life=1.6f+Unit(),size=.7f,seed=Unit(),load=.35f };
        }

        // What lies on the deck rides up with it, slides and pours off. For the ship
        // of another pilot the pose is given in the axes of this one.
        void Carry(ref HullLoad load,HullForm form,Vector3 at,Quaternion turn,Vector3 velocity,bool rising,float dt)
        {
            if(form.Rough && (rising || game.Local.Embedded) && game.damage.skin && form==HullForm.Of(Fleet.Active)) form.Refine(game.damage.skin.Plating);
            if(!rising && !(load?.Volume>0)) return;
            if(load?.For(form)!=true) { load?.Dispose(); load=new HullLoad(form); }
            var flight=game.Local;
            var pose=game.Rotation*turn;
            if(rising && Time.frameCount%3==0) load.Lift(p=>flight.SoilOver(game.Rotation,at+turn*p));
            var origin=Local(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y)+game.Rotation*at;
            // The wind of the flight takes it along as well.
            var up=(Quaternion.Inverse(pose)*(Vector3.up-.04f*Vector3.ClampMagnitude(velocity,60))).normalized;
            load.Slide(up,rising || velocity.sqrMagnitude>1,dt,(point,volume)=>
            {
                falling+=volume;
                // One large lump and some crumbs for so much earth, more of it in each
                // when a lot comes down at once.
                float part=.015f+.12f*Unit()*Unit()+.25f*clodCount/Clods;
                if(falling<part) return;
                falling=Mathf.Min(falling-part,1);
                var p=origin+pose*point;
                for(int i=0;i<4 && clodCount<Clods;i++)
                    clods[clodCount++]=new Parcel { p=p+.3f*UnityEngine.Random.insideUnitSphere,v=velocity+(.4f+.5f*i)*UnityEngine.Random.insideUnitSphere,
                        size=Mathf.Pow(part,1/3f)*(i==0 ? 1 : .25f+.35f*Unit()),seed=Unit(),life=60 };
                if(dustCount<Puffs && Unit()<.5f) dust[dustCount++]=new Parcel { p=p,v=velocity+Vector3.down,
                    life=3+4*Unit(),size=1.1f+1.6f*Unit(),seed=Unit(),load=.45f };
            });
            load.Draw(Matrix4x4.TRS(at,turn,Vector3.one),Lit(Tint(OceanWorld.World,flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,0)));
        }

        // The nearest ship of another pilot that is or was in the ground. False once
        // nothing is left on it.
        internal bool Neighbour(Expedition owner,HullForm form,Vector3 at,Quaternion turn,Vector3 velocity,bool sunk,float dt)
        {
            game=owner;
            Ready();
            var middle=owner.Rotation*at;
            bool rising=sunk && ImpactField.TryPress(OceanWorld.World,owner.Latitude*OceanWorld.Radius+middle.x,
                owner.SurfaceAngle*OceanWorld.Radius+middle.z,form.reach,out var press) && press.Opening;
            if(rising) { Move(owner.Latitude*OceanWorld.Radius,owner.SurfaceAngle*OceanWorld.Radius,owner.Local.Position.y,OceanWorld.World); Colour(world,0); }
            Carry(ref other,form,at,turn,velocity,rising,dt);
            return sunk || other?.Volume>0;
        }

        // Another pilot's stroke has just arrived. Raise its cloud here as well.
        internal void Echo(Expedition owner,int planet,in GroundStroke stroke)
        {
            if(planet!=OceanWorld.World || owner.InOrbit) return;
            bool lifting=stroke.Opening || stroke.Left;
            if(!lifting && stroke.op is not (GroundStroke.Op.Press or GroundStroke.Op.Furrow)) return;
            double dx=stroke.east-owner.Latitude*OceanWorld.Radius, dz=ImpactField.Wrap(stroke.north-owner.SurfaceAngle*OceanWorld.Radius);
            if(dx*dx+dz*dz>3000d*3000) return;
            // The pilot has already seen this pull before the host sends it back.
            if(lifting && (dx*dx+dz*dz>1200d*1200 || stroke.Girth<=0 || owner.Local.Embedded ||
                !echoed && split.world==planet && stroke.Replaces(split))) return;
            game=owner;
            Ready();
            if(!OceanWorld.TryGround(stroke.east,stroke.north,out float top)) return;
            Move(stroke.east,stroke.north,top,planet);
            float rock=GroundMatter.Bedrock(planet,stroke.east,stroke.north,top,Vector3.up);
            Colour(planet,rock);
            if(lifting)
            {
                // The shared heap tells how far the hull has come up. Only the pit
                // releases the slabs. No kick, sound or riders on the observer's ship.
                float hard=Mathf.Lerp(.5f,1,Mathf.Clamp01(stroke.depth/6));
                Crack(stroke,hard,stroke.Left ? 1 : 1-stroke.enter,0,true);
                if(stroke.Left) crust.Fling(hard);
                var axis=new Vector3(stroke.axis.x,0,stroke.axis.y);
                for(int i=0;i<(stroke.Left ? 10 : 2);i++)
                {
                    var away=new Vector3(-axis.z,0,axis.x)*(i%2==0 ? 1 : -1);
                    var at=away*stroke.Girth-axis*(Unit()*stroke.length);
                    double x=stroke.east+at.x,z=stroke.north+at.z;
                    if(OceanWorld.TryFloor(x,z,out float floor)) Spurt(Local(x,z,floor),away,stroke.Left ? 1+hard : hard);
                }
                return;
            }
            random=new System.Random(unchecked((int)(stroke.seed*int.MaxValue)));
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
                    Throw(flight.Velocity.magnitude,carry/60,flight.Soil.Mouth,flight.Soil.Rock);
                    carry=0;
                }
            }
            else if(flight.Furrowing>.05f)
            {
                carry+=dt*Mathf.Min(170,3*flight.Velocity.magnitude)*flight.Furrowing;
                if(carry>=5)
                {
                    Move(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,flight.Position.y,OceanWorld.World);
                    Colour(world,flight.FurrowRock,flight.FurrowSnow);
                    Throw(flight.Velocity.magnitude,carry/180,flight.FurrowMouth,flight.FurrowRock);
                    carry=0;
                }
            }
            if(game.InOrbit) { own?.Drop(); other?.Drop(); }
            else Carry(ref own,HullForm.Current,Vector3.zero,Quaternion.identity,flight.Velocity,flight.Opening,dt);
            Sound(dt);
            Tear(dt);
            crust.Tick(game,echoed ? 1-split.enter : flight.Given,echoed ? 0 : flight.Leaping,dt);
            Stream(dt);
            var g=Vector3.down*Orbit.GravityAt(0);
            // Above Vesper's original pull, burst lifetime shrinks with the square
            // root of gravity. Speed up settling by the same factor over that fade.
            var burstPull=OceanWorld.World==0 && -g.y>1.8f ? g/Mathf.Sqrt(-g.y/1.8f) : g;
            bool open=!OceanWorld.HasAir(OceanWorld.World);
            float air=Mathf.Max(.03f,Squall.DensityAt(0));
            var wind=game.weather.Airflow.Wind*.55f;
            for(int i=dustCount-1;i>=0;i--)
            {
                ref var puff=ref dust[i];
                puff.age+=dt;
                if(puff.age>=puff.life) { puff=dust[--dustCount]; continue; }
                if(open)
                {
                    // Without air nothing holds dust up. Each grain flies its own arc, the
                    // sheet of them thins out on the way, and it is over where it lands.
                    if(puff.life>7) puff.life=4+3*puff.seed;
                    puff.v+=g*dt;
                    puff.p+=puff.v*dt;
                    if(puff.v.y<0 && OceanWorld.TryFloor(east+puff.p.x,north+puff.p.z,out float bare) && puff.p.y+height<bare+.2f) puff.age=Mathf.Max(puff.age,puff.life-.25f);
                    continue;
                }
                // Fine soil gives up its speed to the air, then only sinks.
                float slow=1-Mathf.Exp(-dt*1.5f*air);
                puff.v+=slow*(wind+(puff.burst ? burstPull : g)*(.22f/air)-puff.v);
                puff.p+=puff.v*dt;
                if(OceanWorld.TryFloor(east+puff.p.x,north+puff.p.z,out float floor) && puff.p.y+height<floor+.5f)
                {
                    puff.p.y=floor+.5f-(float)height;
                    puff.v.y=Mathf.Max(0,puff.v.y);
                }
            }
            Submit();
            Warm();
        }

        // The soil at the windows, once the ground of this frame is in place.
        internal void Press(Expedition owner)
        {
            panes??=new BuriedPanes();
            panes.Tick(owner);
            doors??=new DoorEarth();
            doors.Tick(owner,Time.deltaTime);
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
            crust.Draw(game,soil);
        }

        static void SettleStone(ref Parcel lump)
        {
            lump.v=Vector3.zero;
            lump.life=59;
            lump.age=Mathf.Max(lump.age,54);
        }

        // Ground and home colliders must both have followed the ship this frame.
        internal void FlyStones(float dt)
        {
            if(clodCount==0 || dt<=0) return;
            var inverse=Quaternion.Inverse(game.Rotation);
            var origin=Local(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,game.Local.Position.y);
            var g=Vector3.down*Orbit.GravityAt(0);
            float air=Mathf.Max(.03f,Squall.DensityAt(0));
            bool near=game.Home.Near.Count>0;
            bool synced=false;
            for(int i=clodCount-1;i>=0;i--)
            {
                ref var lump=ref clods[i];
                lump.age+=dt;
                if(lump.age>=lump.life) { lump=clods[--clodCount]; continue; }
                if(lump.life<60) { lump.p.y-=dt*.12f; continue; }
                lump.v+=g*dt-lump.v*(.06f*air*dt);
                if(near && !synced) { Physics.SyncTransforms(); synced=true; }
                var step=lump.v*dt;
                if(near && Physics.Raycast(inverse*(lump.p-origin),inverse*step,out var hit,step.magnitude,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                {
                    // Keep the usual landing on soil. No solid lets the stone reach a second face.
                    if(GroundBed.Terrain(hit.collider))
                    {
                        lump.p=origin+game.Rotation*hit.point;
                        SettleStone(ref lump);
                    }
                    else
                    {
                        game.Home.StoneStrike(hit,inverse*lump.v);
                        lump=clods[--clodCount];
                    }
                    continue;
                }
                lump.p+=step;
                if(!OceanWorld.TryFloor(east+lump.p.x,north+lump.p.z,out float floor) || lump.p.y+height>floor+.15f*lump.size) continue;
                // On a steep bank it rolls on down.
                if(lump.age<9 && OceanWorld.TryFloor(east+lump.p.x+.7,north+lump.p.z,out float across) && OceanWorld.TryFloor(east+lump.p.x,north+lump.p.z+.7,out float along))
                {
                    var fall=new Vector3(floor-across,0,floor-along)/.7f;
                    if(fall.sqrMagnitude>.36f)
                    {
                        lump.p.y=floor+.2f*lump.size-(float)height;
                        lump.v=Vector3.ClampMagnitude(new Vector3(lump.v.x,0,lump.v.z)*.7f+fall*1.6f,3.4f)+Vector3.up*(.5f*lump.seed);
                        continue;
                    }
                }
                // It lands, stays for a while and works into the loose ground.
                lump.p.y=floor+.15f*lump.size-(float)height;
                SettleStone(ref lump);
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
            float work=flight.Digging ? Mathf.Clamp01(.35f+flight.Velocity.magnitude/90) : .5f*flight.Furrowing;
            throwing=Mathf.Lerp(throwing,work,1-Mathf.Exp(-dt*(work>throwing?40:3.2f)));
            trickle=Mathf.MoveTowards(trickle,0,dt*.17f);
            // It ends with the slide, and with the last pull out of the ground.
            float level=game.Lost || AudioListener.pause ? 0 : game.sounds.Others*game.sounds.Yield*game.Settings.cabin*(flight.InGround ? 1 : .5f)*game.Passage.Gain;
            void Set(AudioSource voice,float volume,float pitch)
            {
                voice.volume=volume;
                voice.pitch=pitch;
                if(volume>.004f && !voice.isPlaying) voice.Play();
                else if(volume<=.004f && voice.isPlaying) voice.Stop();
            }
            // A pull takes many seconds. It stays under the hit that put her there, or it
            // would be the loudest thing in the game for longer than the crash.
            float roar=Mathf.Clamp01(throwing+.11f*trickle+.07f*flight.Straining);
            float grit=.55f*throwing+(flight.Opening ? .10f : .24f)*trickle;
            level*=game.sounds.MixImpact(roar+grit);
            Set(rumble,level*roar,.8f+.35f*throwing);
            Set(grind,level*grit,.62f+.5f*throwing);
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
            bool hard=flight.Digging || flight.Furrowing>.1f || stop || flight.Crashes>0 && change.sqrMagnitude>16;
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
            float t=Time.time*23, force=trauma*trauma*(game.Exterior ? .30f : seen ? 1 : .3f);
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
            doors?.Dispose();
            crust?.Dispose();
            Shader.SetGlobalVector(RuptureReach,Vector4.zero);
            own?.Dispose();
            other?.Dispose();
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
        Vector3 slipped;

        void Touched(int world,double x,double z,float radius) => dirty=true;

        // A ship with a table of her own parts has no list of panes. There the outer
        // faces of the drawn glass carry the sheet. A pane in a door goes with its leaf,
        // and DoorEarth stands behind it. One between two rooms has no earth before it.
        readonly System.Collections.Generic.List<(Vector3 at,Vector3 out_)> glass=new();
        readonly System.Collections.Generic.List<int> faces=new();
        void Against(Expedition game)
        {
            if(glass.Count==0)
            {
                var seat=game.Hull.Deck.Helm+Vector3.up;
                var known=new System.Collections.Generic.Dictionary<Vector3,int>();
                var doors=ShipPlan.Load(Fleet.Active.Plan).openings;
                foreach(var part in game.Model.Parts)
                {
                    if(part.Material!="K / silica laminate" || Array.Exists(doors,d=>d.body==part.Parent)) continue;
                    Vector3[] p=part.Mesh.vertices, n=part.Mesh.normals;
                    var corner=part.Mesh.triangles;
                    for(int i=0;i<corner.Length;i+=3)
                    {
                        var middle=(p[corner[i]]+p[corner[i+1]]+p[corner[i+2]])/3;
                        var face=(n[corner[i]]+n[corner[i+1]]+n[corner[i+2]]).normalized;
                        if(Vector3.Dot(face,(middle-seat).normalized)<.2f || HullForm.Current.Room(middle+.35f*face)) continue;
                        for(int k=0;k<3;k++)
                        {
                            var at=p[corner[i+k]];
                            if(!known.TryGetValue(at,out int index))
                            {
                                known[at]=index=glass.Count;
                                glass.Add((at+.012f*face,face));
                            }
                            faces.Add(index);
                        }
                    }
                }
            }
            bool buried=false;
            foreach(var (at,out_) in glass)
            {
                float over=game.Local.SoilSeen(game.Rotation,at);
                buried|=over>-.3f;
                points.Add(at);
                normals.Add(-out_);
                depths.Add(new Vector2(over,0));
            }
            if(buried) { indices.AddRange(faces); return; }
            points.Clear();
            normals.Clear();
            depths.Clear();
        }

        internal void Tick(Expedition game)
        {
            var flight=game.Local;
            bool wanted=Kestrel.Active && (flight.Embedded || flight.InGround && !flight.Digging);
            Shader.SetGlobalFloat("_HullBuried",flight.InGround ? 1 : 0);
            Shader.SetGlobalFloat("_EyeAboard",game.Outside || game.Exterior ? 0 : 1);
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
            if(!dirty && !flight.Opening && Time.frameCount%30!=0) return;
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
            // The earth stays where it is while she works her way through it.
            if(!flight.Opening) slipped=flight.Position;
            var way=flight.Position-slipped;
            soil.SetVector("_Slip",Quaternion.Inverse(game.Rotation)*Vector3.ClampMagnitude(way,60));
            soil.SetVector("_Tint",CrashPlume.Tint(OceanWorld.World,flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,0));
            points.Clear();
            normals.Clear();
            depths.Clear();
            indices.Clear();
            var pose=game.Rotation;
            bool drawn=Fleet.Active.Plan!=null;
            if(drawn) Against(game);
            int panes=drawn ? 0 : KestrelHull.Glass.Length;
            for(int k=0;k<panes;k++)
            {
                var pane=KestrelHull.Glass[k];
                var out_=pane.rotation*Vector3.forward;
                float half=.5f*pane.size.z+.09f;
                int first=points.Count;
                bool buried=false;
                for(int j=0;j<=Up;j++)
                for(int i=0;i<=Across;i++)
                {
                    var p=pane.center+pane.rotation*new Vector3((i/(float)Across-.5f)*pane.size.x,(j/(float)Up-.5f)*pane.size.y,half);
                    float over=flight.SoilSeen(pose,p);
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
