using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The closest throat is only audible a few steps away. The hand combs
    // make one short rasp on alarm, with the same hearing path as a Stonepip.
    internal sealed class HearthSound
    {
        AudioSource air,comb;
        AudioClip draft,rattle;
        AudioLowPassFilter airFilter,combFilter;
        float volume;

        static AudioClip Rustle(bool alarm)
        {
            const int rate=22050;
            int count=alarm?8400:rate*6;
            var buffer=new float[count];
            var random=new System.Random(71);
            float band=0,bass=0,gust=0,grit=0;
            int next=0;
            for(int i=0;i<count;i++)
            {
                float noise=(float)random.NextDouble()*2-1;
                band+=(noise-band)*(alarm?.75f:.10f);
                bass+=(band-bass)*(alarm?.29f:.022f);
                if(i==next)
                {
                    next+=alarm?random.Next(360,870):random.Next(3300,10800);
                    grit=alarm?1:.025f;
                }
                gust=gust*.9993f+noise*.0007f;
                float amp=alarm?grit*(1-i/(float)count):(.73f+gust*10);
                float seam=Min(1,Min(i,count-1-i)*(alarm?.02f:.001f));
                buffer[i]=Clamp(((band-bass)*amp+noise*grit*.29f)*seam,-1,1);
                grit*=alarm?.985f:.999f;
            }
            var clip=AudioClip.Create(alarm?"Hand combs":"Hearth draft",count,1,rate,false);
            clip.SetData(buffer,0);
            return clip;
        }

        static AudioSource Source(Expedition game,bool alarm,out AudioLowPassFilter filter)
        {
            var go=new GameObject(alarm?"Keeper alarm":"Hearth breath");
            go.transform.SetParent(game.weather.transform,false);
            var source=go.AddComponent<AudioSource>();
            (source.playOnAwake,source.spatialBlend,source.dopplerLevel)=(false,1,0);
            source.loop=!alarm;
            source.rolloffMode=AudioRolloffMode.Linear;
            source.minDistance=alarm?2:.65f;
            source.maxDistance=alarm?27:6;
            filter=go.AddComponent<AudioLowPassFilter>();
            return source;
        }

        internal static float Gain(Expedition game,Vector3 p,float range,out float cutoff)
        {
            var weather=game.weather;
            cutoff=0;
            float d=(game.eyes.transform.position-p).magnitude;
            if(d>=range || AudioListener.volume<=0 || weather.Surroundings==null ||
                weather.StormSound==null || game.Settings.nature<=0 || game.Paused) return 0;
            float open=weather.StormSound.Exposure;
            cutoff=Hearing.Aperture(weather.Surroundings.Cutoff(d),open);
            return game.Settings.nature*Hearing.Level(weather.LocalAir.Density)*Lerp(.02f,1,open);
        }

        internal void Hiss(Expedition game,Vector3 at,float flow,float dt)
        {
            float gain=Gain(game,at,6,out float cutoff);
            if(gain<=0) { Quiet(); return; }
            if(!air)
            {
                air=Source(game,false,out airFilter);
                air.clip=draft=Rustle(false);
            }
            airFilter.cutoffFrequency=cutoff;
            air.transform.position=at;
            volume=MoveTowards(volume,gain*flow*.32f,dt*.5f);
            air.volume=volume;
            air.pitch=.72f+.21f*flow;
            if(!air.isPlaying) air.Play();
        }

        internal void Alarm(Expedition game,Vector3 at,uint id)
        {
            float gain=Gain(game,at,27,out float cutoff);
            if(gain<=0 || comb && comb.isPlaying) return;
            if(!comb)
            {
                comb=Source(game,true,out combFilter);
                rattle=Rustle(true);
            }
            combFilter.cutoffFrequency=cutoff;
            comb.transform.position=at;
            comb.pitch=.89f+.03f*(id%8);
            comb.PlayOneShot(rattle,gain*.42f);
        }

        internal void Quiet()
        {
            if(air && air.isPlaying) air.Stop();
            volume=0;
        }

        internal void Dispose()
        {
            if(air) Object.Destroy(air.gameObject);
            if(comb) Object.Destroy(comb.gameObject);
            if(draft) Object.Destroy(draft);
            if(rattle) Object.Destroy(rattle);
        }
    }
}
