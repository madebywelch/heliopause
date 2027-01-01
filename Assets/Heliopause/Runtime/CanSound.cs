using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Oil that runs into the canister in the hand, heard at its mouth. One recorded
    // phrase lasts longer than a whole fill, so it never loops: it starts with the
    // flow, sinks once the hand is sure of it, and ends on release or a full can.
    sealed class CanSound
    {
        // Seconds for a whole can, for letting go, and until a new press is a new gulp.
        const float Whole=4, Release=.08f, Same=1;
        // Seven decibels below the first gulp.
        const float Sunk=.45f;
        readonly Expedition game;
        readonly AudioSource voice, draw, stop;
        float level, age, gap=Same, at;
        bool was;
        int dipping=-1;

        internal CanSound(Expedition game)
        {
            this.game=game;
            // Not on the canister, which is switched off the moment it is put away.
            var go=new GameObject("Canister mouth");
            go.transform.SetParent(game.eyes.transform,false);
            voice=Mouth(go,"CanFill");
            // First gulp of CanFill at half gain (-33 LUFS), with the flow faded out.
            // ffmpeg -i CanFill.wav -af "atrim=end=0.33,afade=t=out:st=0.21:d=0.12,volume=0.5" CanDraw.wav
            draw=Mouth(go,"CanDraw");
            stop=Mouth(go,"TripodPlug");
        }

        static AudioSource Mouth(GameObject go,string clip)
        {
            var voice=go.AddComponent<AudioSource>();
            (voice.playOnAwake,voice.spatialBlend,voice.dopplerLevel,voice.volume)=(false,1,0,0);
            // An arm's length away. It only gives the direction.
            voice.rolloffMode=AudioRolloffMode.Linear;
            (voice.minDistance,voice.maxDistance,voice.spread)=(1000,1001,60);
            voice.clip=Resources.Load<AudioClip>("Outdoors/"+clip);
            return voice;
        }

        // A tank draw is instantaneous. Keep its single gulp independent of the dip fade.
        internal void Draw()
        {
            if(!draw.clip || game.Tools.CanMouth is not {} mouth) return;
            draw.transform.position=mouth;
            draw.volume=Gain();
            draw.Play();
        }

        internal void Tick(bool filling,float dt)
        {
            if(!voice.clip) return;
            if(filling)
            {
                dipping=game.Pack.CanisterSlot;
                float full=game.Pack.Store.Slots[dipping].OilLevel;
                if(!was && level<=0)
                {
                    // An aim that slips off the ragged edge goes on where it was.
                    // Otherwise every slip would gulp again.
                    bool on=gap<Same && at+Whole*(1-full)<voice.clip.length;
                    if(!on) age=at=0;
                    level=on?.01f:1;
                    voice.time=at;
                    voice.Play();
                }
                level=Mathf.MoveTowards(level,1,dt/Release);
                age+=dt;
                gap=0;
                voice.pitch=.96f+.08f*full;
                if(game.Tools.CanMouth is {} mouth) voice.transform.position=mouth;
            }
            else
            {
                // A spring stop at the mouth only on the last stroke. Lifting
                // a partly filled can out of the seep just fades the flow.
                if(was && dipping>=0 && dipping==game.Pack.CanisterSlot &&
                    game.Pack.Store.Slots[dipping].OilLevel>=1 && stop.clip)
                {
                    stop.volume=Gain();
                    stop.Play();
                }
                gap+=dt;
                level=Mathf.MoveTowards(level,0,dt/Release);
                if(voice.isPlaying)
                {
                    at=voice.time;
                    if(level<=0) voice.Stop();
                }
            }
            was=filling;
            if(level<=0) return;
            voice.volume=level*Mathf.Lerp(1,Sunk,Mathf.SmoothStep(0,1,(age-.5f)/1.2f))*Gain();
        }

        float Gain()
        {
            var sky=game.weather.Surroundings;
            return game.Settings.nature*
                (game.sounds?game.sounds.Others:1)*Hearing.Level(game.weather.LocalAir.Density)*(sky==null?1:1-sky.Here.Submerged);
        }

        internal void Dispose()
        {
            if(voice) Object.Destroy(voice.gameObject);
        }
    }
}
