using UnityEngine;

namespace Heliopause
{
    // Reversing a hatch or valve replaces the previous motion. Each switch
    // click is its own transient and can ring out over the next one.
    [DisallowMultipleComponent, RequireComponent(typeof(Expedition))]
    public sealed class VesselAudio : MonoBehaviour
    {
        public AudioClip chair, bunk, panelOn, panelOff, relayOn, ignition, lift;
        public AudioClip hatchOpen, hatchClose, shower, warpStart, warpEnd, warpLoop;
        public AudioClip[] score;

        Expedition game;
        AudioSource fabric, relay, door, starter, takeoff, crossing, transit, water, music;
        AudioSource entry, compressor, valve, vent, carriage, collision, thermal, mounts;
        AudioClip gearDown, gearUp, crash, scrape, shutdown, thermalVent, rattle;
        EngineSmoke smoke;
        LandingGear gear;
        FaunaVoices fauna;
        float lastExtension, hitAfter, lastHit, hitGain;
        int gearMotion;
        Vector3 hitPoint;
        AudioClip entryMusic, compressorLoop, valveSeat;
        bool showering, warping, scorePaused, entryLocked, needsAir;
        float flow, field, compression, fizz, rumble;
        int nextTrack;
        float silence=5;

        AudioSource Voice(bool loop=false)
        {
            var source=gameObject.AddComponent<AudioSource>();
            source.playOnAwake=false;
            source.volume=0;
            source.loop=loop;
            return source;
        }

        void Awake()
        {
            game=GetComponent<Expedition>();
            fabric=Voice();
            relay=Voice();
            door=Voice();
            starter=Voice();
            takeoff=Voice();
            crossing=Voice();
            transit=Voice(true);
            water=Voice(true);
            music=Voice();
            carriage=Voice();
            collision=Voice();
            gearDown=Resources.Load<AudioClip>("Flight/GearDown");
            gearUp=Resources.Load<AudioClip>("Flight/GearUp");
            crash=Resources.Load<AudioClip>("Flight/Crash");
            scrape=Resources.Load<AudioClip>("Flight/Scrape");
            entry=Voice();
            compressor=Voice(true);
            valve=Voice();
            thermal=Voice(true);
            mounts=Voice(true);
            rattle=Resources.Load<AudioClip>("Flight/BayRattle");
            ignition=Resources.Load<AudioClip>("Flight/SpoolUp") ?? ignition;
            shutdown=Resources.Load<AudioClip>("Flight/SpoolDown");
            thermalVent=Resources.Load<AudioClip>("Flight/ThermalVent");
            entryMusic=Resources.Load<AudioClip>("Flight/Entry");
            compressorLoop=Resources.Load<AudioClip>("Flight/Compressor");
            valveSeat=Resources.Load<AudioClip>("Flight/Sealed");

            // HullDamage places this mono source at the strongest active opening.
            // Switching openings must not produce a Doppler pitch sweep.
            vent=game.damage ? game.damage.vent : null;
            if(vent)
            {
                vent.volume=0;
                vent.spatialBlend=1;
                vent.dopplerLevel=0;
                vent.rolloffMode=AudioRolloffMode.Logarithmic;
                vent.minDistance=1.2f;
                vent.maxDistance=14;
            }
        }

        bool Listening => isActiveAndEnabled && !game.Paused && !AudioListener.pause && !game.Lost;

        void Cue(AudioSource voice,AudioClip clip,float pitch=1)
        {
            if(!Listening || !clip) return;
            voice.clip=clip;
            voice.pitch=pitch;
            voice.Play();
        }

        public void Chair(bool sitting) => Cue(fabric,chair,sitting?1:1.08f);
        public void Bunk(bool resting) => Cue(fabric,bunk,resting?1:.93f);
        public void Panel(bool engaged,bool physical=false)
        {
            var clip=physical && relayOn?relayOn:panelOn;
            if(!engaged) clip=panelOff;
            if(Listening && clip) relay.PlayOneShot(clip);
        }
        public void Hatch(bool opening) => Cue(door,opening?hatchOpen:hatchClose);
        public void Lift() => Cue(takeoff,lift);

        // Several legs and the keel can strike within one physics step. Let
        // a more severe hit take over, without stacking the same transient.
        public void Collision(AudioSource fallback,Vector3 point,float speed,bool gear)
        {
            if(!Listening || !float.IsFinite(speed) || speed<=2) return;
            float severity=Mathf.InverseLerp(2,24,speed);
            if(Time.time<hitAfter && severity<=lastHit+.24f) return;
            var clip=gear || speed>5 ? crash : scrape;
            if(!clip) clip=crash ? crash : fallback ? fallback.clip : null;
            if(!clip) return;
            hitAfter=Time.time+Mathf.Clamp(clip.length*.45f,.36f,1.4f);
            hitPoint=point;
            lastHit=severity;
            hitGain=Mathf.Lerp(gear?.54f:.29f,.95f,Mathf.Sqrt(severity));
            Cue(collision,clip,(gear?1.12f:1.01f)-.18f*severity);
        }

        void Undercarriage(float gain)
        {
            if(!gear)
            {
                gear=game.damage.skin.GetComponent<LandingGear>();
                if(!gear) return;
                lastExtension=gear.Extension;
            }
            float now=gear.Extension;
            int direction=now>lastExtension?1:now<lastExtension?-1:0;
            lastExtension=now;
            if(direction!=0 && direction!=gearMotion && game.damage.LegsIntact>0)
                Cue(carriage,direction>0?gearDown:gearUp);
            if(direction!=0 || now==0 || now==1) gearMotion=direction;
            if(!carriage.clip) return;
            var centre=Vector3.zero;
            for(int i=0;i<LandingGear.Feet.Length;i++)
                if(game.damage.LegIntact(i)) centre+=LandingGear.Feet[i];
            centre/=Mathf.Max(1,game.damage.LegsIntact);
            carriage.volume=(carriage.clip==gearDown?.86f:.48f)*gain;
            Pan(carriage,centre);
        }

        void Pan(AudioSource voice,Vector3 point)
        {
            var eye=game.eyes.transform;
            var delta=point-eye.position;
            voice.panStereo=.66f*Vector3.Dot(eye.right,delta.normalized);
            voice.volume*=1/Mathf.Max(1,delta.magnitude*.11f);
        }

        public void Ignition(bool on)
        {
            if(on) Cue(starter,ignition);
            else
            {
                starter.Stop();
                takeoff.Stop();
                if(game.Power.Live) Cue(starter,shutdown);
            }
        }

        public void Shower(bool running) => showering=running && shower && Listening;

        public void Warp(bool departing)
        {
            warping=departing && warpLoop && Listening;
            Cue(crossing,departing?warpStart:warpEnd);
        }

        // Called on the orbit-to-local handoff, never on ascent or ordinary
        // startup. A shallow bounce at the boundary belongs to the same pass.
        public void AtmosphereEntry()
        {
            if(entryLocked || !Listening) return;
            entryLocked=true;
            if(!entryMusic || entry.isPlaying || game.Settings.music<=0 || game.Settings.volume<=0) return;
            entry.volume=0;
            Cue(entry,entryMusic);
        }

        // Cabin pressure can equalize long before the air is breathable.
        // A stopped fan, lost power or another breach interrupts the cycle
        // without confirming a seal. Reopening the hatch cancels the valve.
        public void CabinCycle(bool pumping,bool breathable)
        {
            if(!Listening) return;
            bool restored=needsAir && breathable && pumping;
            needsAir=!breathable;
            if((!pumping || needsAir) && valve.clip)
            {
                valve.Stop();
                valve.clip=null;
            }
            // Ease the loop out under the valve's 50 ms mechanical take-up.
            bool charging=pumping && needsAir;
            if(compressorLoop && (charging || compression>0))
                Loop(compressor,compressorLoop,charging,ref compression,20,CompressorGain());
            if(restored && !game.Outside && !game.Exterior)
            {
                valve.volume=.29f*game.Settings.cues;
                Cue(valve,valveSeat ? valveSeat : relayOn);
            }
        }

        float CompressorGain()
        {
            if(game.Exterior || game.Outside) return 0;
            return EngineFeedback.Compressor(game.damage.Pressure/101.3f)*game.Settings.ambience;
        }

        static void Loop(AudioSource source,AudioClip clip,bool active,ref float amount,float rate,float gain)
        {
            if(!active && amount==0) return;
            if(active && !source.clip)
            {
                source.clip=clip;
                source.Play();
            }
            amount=Mathf.MoveTowards(amount,active?1:0,rate*Time.deltaTime);
            source.volume=gain*amount;
            if(amount==0)
            {
                source.Stop();
                source.clip=null;
            }
        }

        void LateUpdate()
        {
            if(game.Paused || AudioListener.pause) return;
            if(game.Lost)
            {
                enabled=false;
                return;
            }
            var settings=game.Settings;
            bool outside=game.Exterior || game.Outside;
            float air=outside?Mathf.Sqrt(Mathf.Clamp01(Squall.DensityAt(game.Altitude))):0;
            float cabin=outside?0:Mathf.Sqrt(Mathf.Clamp01(game.damage.Pressure/101.3f));
            // Airborne sound disappears in vacuum. Inside, vibration from the
            // drive still travels through its mounts even after a pressure loss.
            float drive=settings.engine*(outside?air:Mathf.Lerp(.38f,1,cabin));
            float structure=settings.cues*(outside?air:Mathf.Lerp(.35f,1,cabin));
            Undercarriage(structure);
            var core=game.Power.Reactor;
            if(core!=null && game.Interior!=null)
            {
                float metres=Vector3.Distance(game.eyes.transform.position,EngineSmoke.Bay);
                float load=DriveVibration.Strength(game.PilotSpeed,core.Heat,game.EngineSpool);
                float shake=load*DriveVibration.Attenuation(metres,!outside);
                game.Interior.Vibrate(shake,Time.time);
                if(rattle && (shake>0 || rumble>0))
                {
                    mounts.pitch=.79f+.43f*load;
                    Loop(mounts,rattle,shake>0,ref rumble,4,drive*.44f*shake);
                    Pan(mounts,EngineSmoke.Bay);
                }
            }
            float heat=core!=null ? EngineFeedback.Smoke(core.Cooling,core.Heat) : 0;
            if(heat>0) smoke??=new EngineSmoke(game.Interior.Root);
            smoke?.Tick(heat);
            if(thermalVent && (heat>0 || fizz>0))
            {
                float metres=Vector3.Distance(game.eyes.transform.position,EngineSmoke.Bay);
                float gain=EngineFeedback.Fizzle(heat,metres,!outside,game.damage.Pressure/101.3f);
                Loop(thermal,thermalVent,gain>0,ref fizz,5,settings.engine*gain);
                Pan(thermal,EngineSmoke.Bay);
            }
            if(!game.AtTitle)
            {
                fauna??=new FaunaVoices(game);
                fauna.Tick(Time.deltaTime);
            }
            if(collision.clip)
            {
                collision.volume=hitGain*structure;
                Pan(collision,hitPoint);
            }
            if(vent) vent.volume=game.damage.LeakGain*settings.ambience*(outside?air:1);
            if(valve.clip) valve.volume=outside?0:.29f*settings.cues;
            fabric.volume=.64f*settings.cues*cabin;
            relay.volume=.74f*settings.cues*cabin;
            door.volume=.74f*settings.cues*(outside?air:cabin);
            starter.volume=.64f*drive;
            takeoff.volume=.55f*drive;
            crossing.volume=.76f*drive;
            Loop(transit,warpLoop,warping,ref field,1.3f,.25f*drive);

            if(!game.Power.Live && (showering || starter.isPlaying || takeoff.isPlaying))
            {
                showering=false;
                Ignition(false);
            }
            if(showering || flow>0)
            {
                var eye=game.eyes.transform;
                var offset=game.systems.ShowerHead-eye.position;
                float distance=1/(1+.29f*offset.sqrMagnitude);
                water.panStereo=.68f*Vector3.Dot(eye.right,offset.normalized);
                Loop(water,shower,showering,ref flow,5,.62f*settings.ambience*cabin*distance);
            }
            PlayScore(settings.music);
        }

        void PlayScore(float gain)
        {
            if(entryLocked && game.InOrbit && game.Altitude>Squall.AtmosphereTop+1000)
                entryLocked=false;
            // The atmospheric phrase follows the descent even while muted.
            // Crossfade back to the main score without restarting either clip.
            float swell=0;
            if(entry.isPlaying)
            {
                float edge=Mathf.Min(entry.time/.8f,(entry.clip.length-entry.time)/2.5f);
                swell=Mathf.SmoothStep(0,1,edge);
                entry.volume=.56f*gain*swell;
            }
            // Keep the listener's place when the music or master slider is muted.
            if(gain<=0 || game.Settings.volume<=0)
            {
                if(music.isPlaying)
                {
                    music.volume=0;
                    music.Pause();
                    scorePaused=true;
                }
                return;
            }
            if(scorePaused)
            {
                scorePaused=false;
                music.UnPause();
                return;
            }
            if(music.isPlaying)
            {
                float t=music.time;
                float edge=Mathf.Min(t/1.5f,(music.clip.length-t)/3);
                float envelope=Mathf.SmoothStep(0,1,edge);
                music.volume=.48f*gain*envelope*(1-.32f*field)*(1-.96f*swell);
                return;
            }
            // Leave room for weather and machinery between pieces. Use cabin
            // time so accelerated orbital flight never skips the quiet stretch.
            if(music.clip)
            {
                music.clip=null;
                silence=35;
            }
            if(entry.isPlaying || score==null || score.Length==0) return;
            silence-=Time.deltaTime;
            if(silence>0 || warping) return;
            if(nextTrack>=score.Length) nextTrack=0;
            var clip=score[nextTrack++];
            if(!clip || System.Array.IndexOf(score,clip)<nextTrack-1) return;
            music.volume=0;
            music.clip=clip;
            music.Play();
        }

        void OnDisable()
        {
            if(!music) return;
            if(vent) vent.volume=0;
            fauna?.Stop();
            smoke?.Dispose();
            smoke=null;
            foreach(var source in new[]{fabric,relay,door,starter,takeoff,crossing,transit,water,music,entry,compressor,valve,carriage,collision,thermal})
            {
                source.Stop();
                source.clip=null;
            }
            showering=warping=scorePaused=entryLocked=needsAir=false;
            flow=field=compression=fizz=0;
        }
    }
}
