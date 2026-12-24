using UnityEngine;

namespace Heliopause
{
    // The player and cabin stay in ship coordinates. Each independent sound
    // has one voice, so reversing a hatch or valve never stacks copies.
    [DisallowMultipleComponent, RequireComponent(typeof(Expedition))]
    public sealed class VesselAudio : MonoBehaviour
    {
        public AudioClip chair, bunk, panelOn, panelOff, ignition, lift;
        public AudioClip hatchOpen, hatchClose, shower, warpStart, warpEnd, warpLoop;
        public AudioClip[] score;

        Expedition game;
        AudioSource fabric, relay, door, starter, takeoff, crossing, transit, water, music;
        bool showering, warping;
        float flow, field;
        int nextTrack;
        float silence=12;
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
        public void Panel(bool engaged) => Cue(relay,engaged?panelOn:panelOff);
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
            fabric.volume=.54f*settings.cues*cabin;
            relay.volume=.66f*settings.cues*cabin;
            door.volume=.67f*settings.cues*(outside?air:cabin);
            starter.volume=.57f*drive;
            takeoff.volume=.46f*drive;
            crossing.volume=.60f*drive;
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
            // Let each recording play once, leaving quiet stretches for the
            // storm and machinery. Accelerated orbital time does not skip them.
            if(music.isPlaying)
            {
                float t=music.time;
                float edge=Mathf.Min(t,music.clip.length-t);
                float envelope=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,Mathf.Min(5,music.clip.length*.2f),edge));
                music.volume=.32f*gain*envelope*(1-.48f*field);
                return;
            }
            if(music.clip)
            {
                music.clip=null;
                silence=100;
            }
            if(score==null || nextTrack>=score.Length || gain<=0 || AudioListener.volume<=0) return;
            silence-=Time.deltaTime;
            if(silence>0 || warping) return;
            var clip=score[nextTrack++];
            if(!clip || System.Array.IndexOf(score,clip)<nextTrack-1) return;
            music.volume=0;
            music.clip=clip;
            music.Play();
        }

        void OnDisable()
        {
            if(!music) return;
            foreach(var source in new[]{fabric,relay,door,starter,takeoff,crossing,transit,water,music})
            {
                source.Stop();
                source.clip=null;
            }
            showering=warping=false;
            flow=field=0;
        }
    }
}
