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
        AudioSource entry, compressor, valve, vent;
        AudioClip entryMusic, compressorLoop, valveSeat;
        bool showering, warping, scorePaused, entryLocked, needsAir;
        float flow, field, compression;
        int nextTrack;
        float silence=5;
        static readonly Vector3 ShowerHead=new(-1.165f,1.9585f,-3.076f);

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
            entry=Voice();
            compressor=Voice(true);
            valve=Voice();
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

        public void Ignition(bool on)
        {
            if(on) Cue(starter,ignition);
            else
            {
                starter.Stop();
                takeoff.Stop();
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
            if(!entryMusic || entry.isPlaying || game.Settings.music<=0 || AudioListener.volume<=0) return;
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
                valve.volume=.65f*game.Settings.cues;
                Cue(valve,valveSeat ? valveSeat : relayOn);
            }
        }

        float CompressorGain()
        {
            if(game.Exterior || game.Outside) return 0;
            float air=Mathf.Sqrt(Mathf.Clamp01(game.damage.Pressure/101.3f));
            return .48f*game.Settings.ambience*Mathf.Lerp(.28f,1,air);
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
            if(vent) vent.volume=game.damage.LeakGain*settings.ambience*(outside?air:1);
            if(valve.clip) valve.volume=outside?0:.65f*settings.cues;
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
                var offset=ShowerHead-eye.position;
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
            if(gain<=0 || AudioListener.volume<=0)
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
            foreach(var source in new[]{fabric,relay,door,starter,takeoff,crossing,transit,water,music,entry,compressor,valve})
            {
                source.Stop();
                source.clip=null;
            }
            showering=warping=scorePaused=entryLocked=needsAir=false;
            flow=field=compression=0;
        }
    }
}
