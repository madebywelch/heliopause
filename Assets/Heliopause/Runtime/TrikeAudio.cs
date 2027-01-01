using UnityEngine;

namespace Heliopause
{
    // One motor that follows the hand and one tyre that tells the ground. Follow both
    // a local drivetrain and a replicated one.
    internal sealed class TrikeAudio
    {
        readonly Expedition game;
        readonly AudioSource motor,switching,connector,knock,growth;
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
        readonly Takes knocks=new("Flight/TrikeKnock",4), snaps=new("Flight/StemSnap",4);
        readonly FloraField flora;
        float hush,habit;
        readonly RaycastHit[] hits=new RaycastHit[6];
        readonly Transform root;
        Ground surface;
        Vector3 resting;
        float feel,heave,jolt;
        // Water shoved aside, the warning and what a short sounds like.
        readonly AudioSource wake,alarm;
        static AudioClip chime,crackle;
        readonly VehicleSpec driving;
        TrikeFlood.Stage stage;
        float slosh,ring;
        int tyre, rung;

        internal TrikeAudio(Expedition game,VehicleModel model)
        {
            this.game=game;
            foreach(var own in game.Vehicles) if(own.Frame==model) driven=own;
            local=driven!=null;
            var sound=model.Spec.Sound;
            level=sound.Level;
            driving=model.Spec;
            // The first pose is where it stands, not a fall from the origin.
            resting=model.Root.localPosition;
            var axle=new GameObject("Rear axle audio").transform;
            axle.SetParent(model.Root,false);
            axle.localPosition=new Vector3(0,model.Spec.Radius,-model.Spec.HalfBase);
            motor=Voice(axle,sound.Motor+"Load");
            switching=Voice(axle);
            root=model.Root;
            var hub=new GameObject("Tyre audio").transform;
            hub.SetParent(model.Root,false);
            hub.localPosition=new Vector3(0,.06f,0);
            for(int i=0;i<tyres.Length;i++) tyres[i]=Voice(hub);
            tyres[0].loop=tyres[1].loop=true;
            knock=Voice(hub);
            growth=Voice(hub);
            if(local) flora=game.weather.GetComponent<FloraField>();
            foreach(Ground ground in System.Enum.GetValues(typeof(Ground)))
                treads[(int)ground]=Resources.Load<AudioClip>("Flight/"+sound.Tyres+ground);
            wake=Voice(hub);
            wake.loop=true;
            wake.clip=Resources.Load<AudioClip>("Outdoors/Lapping");
            alarm=Voice(model.Fork);
            connector=Voice(model.AirPort??axle);
            // The rider hears the second half of the dry-break fitting
            // through their suit, even at the far end of the hose.
            if(local) connector.spatialBlend=.22f;
            // Finish the sources before adding filters, including the connector
            // that shares the axle when this model has no air port.
            walls[0]=axle.gameObject.AddComponent<AudioLowPassFilter>();
            walls[1]=hub.gameObject.AddComponent<AudioLowPassFilter>();
            walls[0].enabled=walls[1].enabled=false;
            start=Resources.Load<AudioClip>("Flight/"+sound.Motor+"Start");
            stop=Resources.Load<AudioClip>("Flight/"+sound.Motor+"Stop");
            attach=Resources.Load<AudioClip>("Flight/OxygenLock");
            release=Resources.Load<AudioClip>("Flight/OxygenRelease");
        }

        AudioSource Voice(Transform at,string loop=null)
        {
            var source=at.gameObject.AddComponent<AudioSource>();
            if(local) game.sounds.Own(source).priority=55;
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

        AudioSource strongest;
        float rangeGain,cutoff;

        void Cue(AudioSource source,AudioClip clip)
        {
            if(!clip || source.volume==0) return;
            if(!local)
            {
                game.sounds.Nearby.Offer(game,CrewVoices.Kind.Fitting,this,source.transform.position,
                    clip,source.volume*rangeGain,source.pitch,cutoff);
                return;
            }
            source.clip=clip;
            source.Play();
        }

        void Loop(AudioSource source,float gain,float pitch)
        {
            if(!source.clip) return;
            source.pitch=pitch;
            source.volume=gain;
            if(!local)
            {
                if(gain>0 && (!strongest || source.volume>strongest.volume)) strongest=source;
                return;
            }
            if(gain>0)
            {
                if(!source.isPlaying) source.Play();
            }
            else if(source.isPlaying) source.Stop();
        }

        internal void Tick(bool on,float speed,float throttle,bool attached,bool riding,float dt,bool loaded=false,
            float water=0,TrikeFlood.Stage flood=TrikeFlood.Stage.Dry,bool flying=false)
        {
            if(game.Halted || AudioListener.pause || !(dt>0) || !float.IsFinite(dt)) return;
            if(game.Lost || !motor || !motor.isActiveAndEnabled || !float.IsFinite(speed) || !float.IsFinite(throttle))
            {
                Stop();
                return;
            }
            if(!powered && !on && !connected && !attached && spin==0 && speed==0 && rolling[tyre]==0 && slosh==0 && flood==stage &&
                !switching.isPlaying && !connector.isPlaying)
            {
                observed=true;
                return;
            }

            var settings=game.Settings;
            var axle=motor.transform.position;
            float distance=(axle-game.eyes.transform.position).magnitude;
            // In a pressurised hold it is heard through cabin air, even in orbit.
            bool stowed=!game.Outside && !game.Exterior && game.ObservedHull.Walls?.Outside(axle)==false;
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
            strongest=null;
            rangeGain=2/Mathf.Max(2,distance);
            cutoff=home.Gain<.999f?home.Cutoff:22000;
            foreach(var wall in walls)
            {
                wall.enabled=home.Gain<.999f;
                wall.cutoffFrequency=home.Cutoff;
            }
            // Water takes the motors out of the ear, whichever side of the
            // surface each of them is on.
            path*=1-.6f*Mathf.Max(Mathf.InverseLerp(.3f,1,water)*.6f,Mathf.InverseLerp(-.02f,.1f,game.Waters.Eye));
            Flood(path,speed,water,flood,riding,dt);
            float drive=path*settings.engine;
            switching.volume=.54f*drive;
            connector.volume=.61f*settings.steps*(local?home.Gain:path/level);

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
            Loop(motor,drive*spin*(.13f*torque+.07f*rotation),.67f+1.1f*rotation);
            Roll(flying?0:speed,path*settings.engine,riding,dt);
            Ride(path*settings.steps,riding,flying,dt);
            Growth(path*settings.steps,dt);
            if(strongest)
                game.sounds.Nearby.Offer(game,CrewVoices.Kind.Wheels,this,axle,strongest.clip,
                    strongest.volume*rangeGain,strongest.pitch,cutoff);
        }

        // Single stems that break, with room between them. The longer a drive stays in
        // the growth the less of it is told, so it never turns into a steady noise.
        void Growth(float gain,float dt)
        {
            if(!flora) return;
            hush-=dt;
            habit=Mathf.MoveTowards(habit,0,dt/9);
            float crack=flora.Crackle;
            flora.Hush();
            if(hush>.25f || crack<=0 || !(gain>0)) return;
            hush=Random.Range(.35f,.9f)*(1+1.6f*habit);
            float loud=.10f+.08f*crack;
            habit=Mathf.Min(1,habit+.16f);
            growth.volume=gain*loud*(1-.65f*habit);
            growth.pitch=Random.Range(.86f,1.14f);
            Cue(growth,snaps.Next());
        }

        // Two soft notes, well below the terrain alarm. Three times while the housings are
        // taking on water, and then only a reminder.
        void Flood(float path,float speed,float water,TrikeFlood.Stage flood,bool riding,float dt)
        {
            var settings=game.Settings;
            float pace=Mathf.Clamp01(Mathf.Abs(speed)/3.5f);
            slosh=Mathf.MoveTowards(slosh,water>.03f?pace*Mathf.InverseLerp(.02f,.3f,water):0,dt*2.4f);
            Loop(wake,.55f*slosh*path*settings.nature,.92f+.30f*pace-.25f*Mathf.InverseLerp(.5f,1.4f,water));
            bool tripped=flood>stage && flood==TrikeFlood.Stage.Tripped && observed;
            stage=flood;
            alarm.volume=path*settings.warnings*(riding?.20f:.12f);
            if(tripped)
            {
                Cue(alarm,crackle?crackle:crackle=Crackle());
                ring=1.6f;
            }
            ring-=dt;
            // Once the hubs are clear it only drains, and needs no reminding.
            if(flood!=TrikeFlood.Stage.Leaking) rung=0;
            if(flood!=TrikeFlood.Stage.Leaking || ring>0 || water<driving.Water.Motors.Seam) return;
            ring=++rung<3 ? 1.9f : 20;
            Cue(alarm,chime?chime:chime=Chime());
        }

        static AudioClip Render(string name,float seconds,System.Func<float,float> wave)
        {
            const int rate=44100;
            var samples=new float[(int)(rate*seconds)];
            for(int i=0;i<samples.Length;i++) samples[i]=wave((float)i/rate);
            var clip=AudioClip.Create(name,samples.Length,1,rate,false);
            clip.SetData(samples,0);
            return clip;
        }

        static AudioClip Chime() => Render("Trike water warning",.62f,t=>
        {
            static float Note(float t,float hz) => t<0 ? 0 : Mathf.Min(1,t*160)*Mathf.Exp(-9*t)*
                (Mathf.Sin(2*Mathf.PI*hz*t)+.22f*Mathf.Sin(4*Mathf.PI*hz*t));
            return .42f*(Note(t,784)+Note(t-.17f,622));
        });

        static AudioClip Crackle()
        {
            var dice=new System.Random(41);
            float low=0,snap=0;
            return Render("Trike short",.75f,t=>
            {
                float n=(float)dice.NextDouble()*2-1;
                if(dice.NextDouble()<.0016f*Mathf.Exp(-2*t)) snap=1;
                snap*=.985f;
                low+=(n-low)*.35f;
                return .6f*low*snap+.20f*Mathf.Exp(-14*t)*Mathf.Sin(2*Mathf.PI*92*t);
            });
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
        void Ride(float gain,bool riding,bool flying,float dt)
        {
            jolt-=dt;
            var here=root.localPosition;
            float rise=Vector3.Dot(here-resting,root.localRotation*Vector3.up)/dt;
            bool jumped=(here-resting).sqrMagnitude>1;
            resting=here;
            // Nothing knocks when the wheels let go. The landing is the sound.
            float change=Mathf.Abs(rise-heave);
            heave=flying?rise:Mathf.Lerp(heave,jumped?0:rise,1-Mathf.Exp(-14*dt));
            float strike=local ? driven.Impact : 0;
            float hard=jumped ? 0 : Mathf.Max(flying?0:Mathf.InverseLerp(.45f,2.4f,change),Mathf.InverseLerp(.3f,5,strike));
            if(hard<=.35f || jolt>0 || !(gain>0)) return;
            jolt=.4f;
            knock.volume=gain*(riding?.5f:.62f)*Mathf.InverseLerp(.1f,1,hard);
            knock.pitch=1.08f-.2f*hard;
            Cue(knock,knocks.Next());
        }

        internal void Stop()
        {
            if(!observed) return;
            observed=powered=connected=false;
            rotation=torque=spin=0;
            if(motor) motor.Stop();
            if(switching) switching.Stop();
            if(connector) connector.Stop();
            if(knock) knock.Stop();
            if(growth) growth.Stop();
            if(wake) wake.Stop();
            if(alarm) alarm.Stop();
            slosh=ring=0;
            stage=TrikeFlood.Stage.Dry;
            foreach(var voice in tyres) if(voice) voice.Stop();
            rolling[0]=rolling[1]=0;
        }
    }
}
