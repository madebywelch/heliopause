using UnityEngine;

namespace Heliopause
{
    // Expedition (-500) presents the whole crew before VesselAudio.LateUpdate.
    // Compare positions there, after every peer has had a chance to be heard.
    // Keep one foreground sound per family and a second source for its tail.
    internal sealed class CrewVoices
    {
        // Unity virtualizes higher numbers first. Even the local hull (170)
        // keeps its place ahead of a new crew attack.
        const int Foreground=175, Release=180;
        internal enum Kind { Hose, Wheels, Oil, Boot, Stone, Fitting }
        readonly Lane[] lanes=new Lane[(int)Kind.Fitting+1];

        struct Request
        {
            internal object owner;
            internal Vector3 at;
            internal AudioClip clip, toe;
            internal float gain, pitch, cutoff, toeGain, delay;
        }

        internal void Offer(Expedition game,Kind kind,object owner,Vector3 at,AudioClip clip,float gain,
            float pitch=1,float cutoff=22000,AudioClip toe=null,float toeGain=0,float delay=0)
        {
            if(!clip || !(gain>0) || !game.sounds.Listening) return;
            var lane=lanes[(int)kind]??=new Lane();
            float range=(at-game.eyes.transform.position).sqrMagnitude;
            if(range>=lane.nearest) return;
            lane.nearest=range;
            lane.next=new Request { owner=owner,at=at,clip=clip,gain=gain,pitch=pitch,cutoff=cutoff,
                toe=toe,toeGain=toeGain,delay=delay };
        }

        internal void Mix(Expedition game)
        {
            for(int i=0;i<lanes.Length;i++) lanes[i]?.Mix(game,(Kind)i);
        }

        internal void Stop()
        {
            foreach(var lane in lanes) lane?.Stop();
        }

        sealed class Slot
        {
            internal AudioSource voice,toe;
            AudioLowPassFilter filter;
            internal object owner;
            internal bool releasing;
            float gain,toeGain,fade;
            double silent;

            internal bool Busy => voice && (voice.isPlaying || (toe && toe.isPlaying));

            internal void Start(Expedition game,Kind kind,Request r,bool loop)
            {
                if(!voice)
                {
                    var go=new GameObject("Crew "+kind);
                    go.transform.SetParent(game.weather.transform,false);
                    AudioSource Source()
                    {
                        var s=go.AddComponent<AudioSource>();
                        s.playOnAwake=false;
                        s.spatialBlend=1;
                        s.dopplerLevel=0;
                        // Offers already include distance loss.
                        s.rolloffMode=AudioRolloffMode.Linear;
                        (s.minDistance,s.maxDistance)=(1000,1001);
                        return s;
                    }
                    voice=Source();
                    if(kind==Kind.Boot) toe=Source();
                    filter=go.AddComponent<AudioLowPassFilter>();
                }
                owner=loop?r.owner:null;
                releasing=false;
                silent=0;
                fade=loop?0:1;
                voice.clip=r.clip;
                voice.loop=loop;
                Set(r);
                voice.Play();
                if(toe && r.toe)
                {
                    toe.clip=r.toe;
                    toe.PlayDelayed(r.delay);
                }
            }

            internal void Set(Request r)
            {
                voice.transform.position=r.at;
                voice.pitch=r.pitch;
                (gain,toeGain)=(r.gain,r.toeGain);
                filter.enabled=r.cutoff<22000;
                if(filter.enabled) filter.cutoffFrequency=r.cutoff;
                Level(Foreground);
            }

            void Level(int priority)
            {
                voice.priority=priority;
                voice.volume=gain*fade;
                if(toe)
                {
                    toe.priority=priority;
                    toe.volume=toeGain*fade;
                }
            }

            internal void Tick()
            {
                if(!Busy) { owner=null; return; }
                // Give the mixer at least one full buffer at zero before reuse.
                fade=Mathf.MoveTowards(fade,releasing?0:1,Mathf.Min(.5f,Time.unscaledDeltaTime/.045f));
                Level(releasing?Release:Foreground);
                if(fade>0) { silent=0; return; }
                if(silent==0)
                {
                    AudioSettings.GetDSPBufferSize(out int samples,out _);
                    silent=AudioSettings.dspTime+2.0*samples/AudioSettings.outputSampleRate;
                }
                else if(AudioSettings.dspTime>=silent) Stop();
            }

            internal void Stop()
            {
                if(voice) voice.Stop();
                if(toe) toe.Stop();
                owner=null;
            }
        }

        sealed class Lane
        {
            internal float nearest=float.PositiveInfinity;
            internal Request next;
            Slot front=new(),tail=new();

            internal void Mix(Expedition game,Kind kind)
            {
                bool loop=kind is Kind.Hose or Kind.Wheels or Kind.Oil;
                Select(game,kind,loop);
                front.Tick();
                tail.Tick();
            }

            void Select(Expedition game,Kind kind,bool loop)
            {
                var r=next;
                float range=nearest;
                next=default;
                nearest=float.PositiveInfinity;
                if(!r.clip)
                {
                    if(loop) front.releasing=true;
                    return;
                }
                // Two riders crossing back and forth can reverse a fade in place.
                if(loop && tail.Busy && tail.owner==r.owner && tail.voice.clip==r.clip)
                {
                    front.releasing=true;
                    (front,tail)=(tail,front);
                }
                if(loop && front.Busy && front.owner==r.owner && front.voice.clip==r.clip)
                {
                    front.releasing=false;
                    front.Set(r);
                    return;
                }
                if(front.Busy)
                {
                    if(!loop && (front.voice.transform.position-game.eyes.transform.position).sqrMagnitude<=range) return;
                    front.releasing=true;
                    // During rapid changes keep only the closest pending attack.
                    if(tail.Busy)
                    {
                        if(!loop) { next=r; nearest=range; }
                        return;
                    }
                    (front,tail)=(tail,front);
                }
                front.Start(game,kind,r,loop);
            }

            internal void Stop()
            {
                front.Stop();
                tail.Stop();
                next=default;
                nearest=float.PositiveInfinity;
            }
        }
    }
}
