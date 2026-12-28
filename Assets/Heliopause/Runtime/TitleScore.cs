using System;
using UnityEngine;

namespace Heliopause
{
    // Music for the title: Night, once, and then nothing. The great pieces have to be
    // earned. The game's own sound stays paused behind the menu. Only this voice does not.
    sealed class TitleScore : IDisposable
    {
        const float Wait=4, In=4, Out=10, Level=.16f, From=7;
        readonly AudioSource voice;
        ResourceRequest load;
        float rest, leave=1;
        bool played;

        internal bool Silent => leave<=0 || !voice.isPlaying;
        // The player's setting for music. Master volume already covers this voice.
        internal float Gain {private get; set;}

        internal TitleScore(GameObject home)
        {
            voice=home.AddComponent<AudioSource>();
            voice.playOnAwake=voice.loop=false;
            voice.spatialBlend=0;
            voice.volume=0;
            voice.ignoreListenerPause=voice.bypassListenerEffects=true;
        }

        internal void Restart()
        {
            voice.Stop();
            voice.clip=null;
            load=null;
            played=false;
            rest=Wait;
            leave=1;
        }

        internal void Tick(bool leaving,float dt)
        {
            leave=Mathf.MoveTowards(leave,leaving ? 0 : 1,dt/.5f);
            if(voice.clip)
            {
                if(voice.isPlaying)
                {
                    float t=voice.time, swell=Mathf.Clamp01(Mathf.Min((t-From)/In,(voice.clip.length-t)/Out));
                    voice.volume=Level*Gain*leave*Mathf.Sin(swell*Mathf.PI*.5f);
                    return;
                }
                voice.clip=null;
                return;
            }
            if(played) return;
            // Fetch the piece well before it is due, off the main thread.
            if((rest-=dt)<5) load??=Resources.LoadAsync<AudioClip>("Music/Night");
            if(rest>0 || leaving || !load.isDone) return;
            played=true;
            var clip=load.asset as AudioClip;
            load=null;
            if(!clip) return;
            voice.clip=clip;
            voice.volume=0;
            voice.time=From;
            voice.Play();
        }

        public void Dispose() => voice.Stop();
    }
}
