using UnityEngine;

namespace Heliopause
{
    // Follow both a local drivetrain and a replicated one. Motor speed
    // controls pitch, while electrical load has a separate, faster attack.
    internal sealed class TrikeAudio
    {
        readonly Expedition game;
        readonly AudioSource motor,load,switching,connector,inverter,knock,growth;
        readonly AudioClip start,stop,attach,release;
        readonly AudioLowPassFilter[] walls=new AudioLowPassFilter[2];
        readonly bool local;
        readonly Vehicle driven;
        readonly float level;
        bool observed, powered, connected;
        float rotation,torque,spin;

        // One tyre voice per side of a surface change. The tread carries on
        // over the old ground until the new sound has taken its place.
        enum Ground { Deck, Rock, Soil }
        readonly AudioSource[] tyres=new AudioSource[2];
        readonly float[] rolling=new float[2];
        readonly AudioClip[] treads=new AudioClip[3];
        readonly Takes knocks=new("Flight/TrikeKnock",4), leaves=new("Footsteps/ScuffGrass",3), snaps=new("Flight/StemSnap",4);
        readonly FloraField flora;
        float hush,habit;
        readonly RaycastHit[] hits=new RaycastHit[6];
        readonly Transform root;
        Ground surface;
        Vector3 resting;
        float feel,heave,jolt;
        int tyre;

        internal float Whine => inverter.isPlaying?inverter.volume:0;
        internal float Tread => tyres[tyre].isPlaying?tyres[tyre].volume:0;
        internal string Surface => surface.ToString();
        internal int Knocks {get;private set;}

        internal TrikeAudio(Expedition game,VehicleModel model)
        {
            this.game=game;
            foreach(var own in game.Vehicles) if(own.Frame==model) driven=own;
            local=driven!=null;
            var sound=model.Spec.Sound;
            level=sound.Level;
            // The first pose is where it stands, not a fall from the origin.
            resting=model.Root.localPosition;
            var axle=new GameObject("Rear axle audio").transform;
            axle.SetParent(model.Root,false);
            axle.localPosition=new Vector3(0,model.Spec.Radius,-model.Spec.HalfBase);
            motor=Voice(axle,sound.Motor+"Motor");
            load=Voice(axle,sound.Motor+"Load");
            switching=Voice(axle);
            inverter=Voice(axle,sound.Motor+"Whine");
            root=model.Root;
            var hub=new GameObject("Tyre audio").transform;
            hub.SetParent(model.Root,false);
            hub.localPosition=new Vector3(0,.06f,0);
            for(int i=0;i<tyres.Length;i++) tyres[i]=Voice(hub);
            tyres[0].loop=tyres[1].loop=true;
            knock=Voice(hub);
            growth=Voice(hub);
            walls[0]=axle.gameObject.AddComponent<AudioLowPassFilter>();
            walls[1]=hub.gameObject.AddComponent<AudioLowPassFilter>();
            walls[0].enabled=walls[1].enabled=false;
            if(local) flora=game.weather.GetComponent<FloraField>();
            foreach(Ground ground in System.Enum.GetValues(typeof(Ground)))
                treads[(int)ground]=Resources.Load<AudioClip>("Flight/"+sound.Tyres+ground);
            connector=Voice(model.AirPort??axle);
            // The rider hears the second half of the dry-break fitting
            // through their suit, even at the far end of the hose.
            if(local) connector.spatialBlend=.22f;
            start=Resources.Load<AudioClip>("Flight/"+sound.Motor+"Start");
            stop=Resources.Load<AudioClip>("Flight/"+sound.Motor+"Stop");
            attach=Resources.Load<AudioClip>("Flight/OxygenLock");
            release=Resources.Load<AudioClip>("Flight/OxygenRelease");
        }

        AudioSource Voice(Transform at,string loop=null)
        {
            var source=game.sounds.Own(at.gameObject.AddComponent<AudioSource>());
            source.playOnAwake=false;
            source.spatialBlend=1;
            source.dopplerLevel=0;
            source.minDistance=2;
            source.maxDistance=40;
            source.volume=0;
            source.loop=loop!=null;
            if(loop!=null) source.clip=Resources.Load<AudioClip>("Flight/"+loop);
            return source;
        }

        static void Cue(AudioSource source,AudioClip clip)
        {
            if(!clip || source.volume==0) return;
            source.clip=clip;
            source.Play();
        }

        static void Loop(AudioSource source,float gain,float pitch)
        {
            if(!source.clip) return;
            source.pitch=pitch;
            source.volume=gain;
            if(gain>0)
            {
                if(!source.isPlaying) source.Play();
            }
            else if(source.isPlaying) source.Stop();
        }

        internal void Tick(bool on,float speed,float throttle,bool attached,bool riding,float dt,bool loaded=false)
        {
            if(game.Paused || AudioListener.pause || !(dt>0) || !float.IsFinite(dt)) return;
            if(game.Lost || !motor || !motor.isActiveAndEnabled || !float.IsFinite(speed) || !float.IsFinite(throttle))
            {
                Stop();
                return;
            }
            if(!powered && !on && !connected && !attached && spin==0 && speed==0 && rolling[tyre]==0 &&
                !switching.isPlaying && !connector.isPlaying)
            {
                observed=true;
                return;
            }

            var settings=game.Settings;
            var axle=motor.transform.position;
            float distance=(axle-game.eyes.transform.position).magnitude;
            // In a pressurised hold it is heard through cabin air, even in orbit.
            bool stowed=!game.Outside && !game.Exterior && !KestrelWalk.Outside(axle,true);
            float air=Mathf.Sqrt(Mathf.Clamp01(stowed?game.damage.Pressure/101.3f:Squall.DensityAt(game.Altitude)));
            float path=riding ? Mathf.Lerp(.34f,1,air) : air;
            if(!riding && !game.Outside && !game.Exterior)
                path*=stowed ? VesselAudio.ThroughDoors(game,ShipAir.Room.Cargo)
                    : Mathf.Lerp(.14f,1,StormAudio.Aperture(game));
            path*=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(25,40,distance));
            path*=level;
            // A rider brings the machine along. Everyone else may have a wall between.
            var home=riding ? Hearing.Passage.Open : game.Home.Reach(axle);
            path*=home.Gain;
            foreach(var wall in walls)
            {
                wall.enabled=home.Gain<.999f;
                wall.cutoffFrequency=home.Cutoff;
            }
            float drive=path*settings.engine;
            switching.volume=.54f*drive;
            connector.volume=.61f*settings.cues*(local?home.Gain:path/level);

            // A proxy appearing at range must not replay old switches.
            if(observed)
            {
                if(powered!=on) Cue(switching,on?start:stop);
                if(connected!=attached) Cue(connector,attached?attach:release);
            }
            observed=true;
            powered=on;
            connected=attached;

            float rpm=EngineFeedback.TrikeRev(speed,throttle);
            rotation=Mathf.Lerp(rotation,on?rpm:0,1-Mathf.Exp(-7*dt));
            float demand=Mathf.Clamp01(Mathf.Abs(throttle))*(loaded?1:.8f);
            torque=Mathf.Lerp(torque,on?demand:0,1-Mathf.Exp(-13*dt));
            spin=Mathf.MoveTowards(spin,on?1:0,dt*(on?2.8f:1.9f));
            Loop(motor,drive*spin*(.19f+.23f*rotation),.72f+.88f*rotation);
            Loop(load,drive*spin*(.26f*torque+.11f*rotation),.67f+1.1f*rotation);
            // Switching noise follows current more than speed. It is thin
            // when coasting and bites as soon as the throttle opens.
            Loop(inverter,drive*spin*(.030f+.05f*rotation+.13f*torque),.62f+.80f*rotation+.05f*torque);
            Roll(speed,path*settings.engine,riding,dt);
            Ride(path*settings.cues,riding,dt);
            Growth(path*settings.cues,dt);
        }

        // Single brushes and cracks with room between them. The longer a drive
        // stays in the growth the less of it is told, so it never turns into a
        // steady noise.
        void Growth(float gain,float dt)
        {
            if(!flora) return;
            hush-=dt;
            habit=Mathf.MoveTowards(habit,0,dt/9);
            float crack=flora.Crackle, brush=Mathf.Clamp01(flora.Rustle*.35f);
            flora.Hush();
            if(hush>0 && !(crack>0 && hush<.25f) || brush<.12f && crack<=0 || !(gain>0)) return;
            hush=Random.Range(.35f,.9f)*(1+1.6f*habit);
            float loud=crack>0?.10f+.08f*crack:.05f+.07f*brush;
            habit=Mathf.Min(1,habit+.16f);
            growth.volume=gain*loud*(1-.65f*habit);
            growth.pitch=Random.Range(.86f,1.14f);
            Cue(growth,crack>0?snaps.Next():leaves.Next());
        }

        void Roll(float speed,float gain,bool riding,float dt)
        {
            feel-=dt;
            float pace=EngineFeedback.TyreRoll(speed);
            if(pace>0 && feel<=0)
            {
                feel=.14f;
                var ground=Feel();
                if(ground!=surface || !tyres[tyre].clip)
                {
                    surface=ground;
                    tyre^=1;
                    tyres[tyre].clip=treads[(int)ground];
                    rolling[tyre]=0;
                }
            }
            for(int i=0;i<tyres.Length;i++)
            {
                float goal=i==tyre && pace>0?pace:0;
                rolling[i]=Mathf.MoveTowards(rolling[i],goal,dt*(goal>0?3.2f:4.5f));
                // Equal power through the change of surface.
                Loop(tyres[i],gain*(riding?.42f:.5f)*Mathf.Sqrt(rolling[i])*Mathf.Sqrt(Mathf.Max(pace,rolling[i])),
                    .74f+.38f*pace);
            }
        }

        // Same bed as the rut behind the tyre. Anything belonging to a ship
        // is deck plate, and stones drum like rock.
        Ground Feel()
        {
            var up=root.up;
            int count=Physics.RaycastNonAlloc(root.position+up*.45f,-up,hits,1.5f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            var found=surface;
            float nearest=float.PositiveInfinity;
            for(int i=0;i<count;i++)
            {
                var hit=hits[i];
                if(hit.distance>=nearest || hit.transform.IsChildOf(root)) continue;
                nearest=hit.distance;
                if(GroundBed.Terrain(hit.collider))
                    found=GroundBed.Read(game,hit).Surface is GroundBed.Kind.Rock or GroundBed.Kind.Scree or GroundBed.Kind.Gravel
                        ? Ground.Rock : Ground.Soil;
                else found=Ground.Deck;
            }
            return found;
        }

        // The forks top out when the wheels change height faster than the
        // dampers move. Read it from the chassis, so replicas knock as well.
        void Ride(float gain,bool riding,float dt)
        {
            jolt-=dt;
            var here=root.localPosition;
            float rise=Vector3.Dot(here-resting,root.localRotation*Vector3.up)/dt;
            bool jumped=(here-resting).sqrMagnitude>1;
            resting=here;
            float change=Mathf.Abs(rise-heave);
            heave=Mathf.Lerp(heave,jumped?0:rise,1-Mathf.Exp(-14*dt));
            float strike=local ? driven.Impact : 0;
            float hard=jumped ? 0 : Mathf.Max(Mathf.InverseLerp(.45f,2.4f,change),Mathf.InverseLerp(.3f,5,strike));
            if(hard<=0 || jolt>0 || !(gain>0)) return;
            jolt=.19f;
            knock.volume=gain*(riding?.5f:.62f)*Mathf.Lerp(.3f,1,hard);
            knock.pitch=1.08f-.2f*hard;
            Cue(knock,knocks.Next());
            Knocks++;
        }

        internal void Stop()
        {
            if(!observed) return;
            observed=powered=connected=false;
            rotation=torque=spin=0;
            if(motor) motor.Stop();
            if(load) load.Stop();
            if(switching) switching.Stop();
            if(connector) connector.Stop();
            if(inverter) inverter.Stop();
            if(knock) knock.Stop();
            if(growth) growth.Stop();
            foreach(var voice in tyres) if(voice) voice.Stop();
            rolling[0]=rolling[1]=0;
        }
    }
}
