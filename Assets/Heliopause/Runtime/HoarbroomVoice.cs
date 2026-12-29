using UnityEngine;

namespace Heliopause
{
    // Ice flakes that fall off a brushed Hoarbroom, once, from the fan. The
    // thaw and bare straw are silent. As loud as a hand, so a step may cover it.
    internal sealed class HoarbroomVoice
    {
        // Beyond this the flakes are lost under the boots. A few minutes of
        // fog leave too little to hear, and must not cut off the first fall.
        const float Far=24, Least=.02f;
        readonly Expedition game;
        readonly Takes takes=new("Outdoors/Hoarfall",3);
        readonly AudioSource voice;
        readonly AudioLowPassFilter muffle;

        internal HoarbroomVoice(Expedition game)
        {
            this.game=game;
            var place=new GameObject("Hoarbroom ice");
            place.transform.SetParent(game.weather.transform,false);
            voice=place.AddComponent<AudioSource>();
            voice.playOnAwake=false;
            voice.spatialBlend=1;
            voice.minDistance=1;
            voice.maxDistance=Far;
            voice.dopplerLevel=0;
            muffle=place.AddComponent<AudioLowPassFilter>();
        }

        // Load is the share of a full coat of ice that fell.
        internal void Fall(Vector3 at,float load)
        {
            if(load<Least || game.Halted || AudioListener.pause || game.Lost || game.AtTitle) return;
            float metres=(game.eyes.transform.position-at).magnitude;
            if(metres>=Far) return;
            float density=game.weather.LocalAir.Density, open=game.weather.StormSound.Exposure;
            bool walking=game.Outside && !game.Exterior;
            // Many separate flakes add up in power, not in amplitude.
            float gain=Mathf.Sqrt(Mathf.Clamp01(load))*VesselAudio.Answer*game.Settings.steps*
                Hearing.Level(density)*open*game.Passage.Gain;
            var clip=gain>0?takes.Next():null;
            if(!clip) return;
            voice.transform.position=at;
            muffle.cutoffFrequency=Mathf.Min(game.Passage.Cutoff,
                Hearing.Aperture(Hearing.Cutoff(metres,density,walking?game.Visor.Worn:0),open));
            voice.clip=clip;
            voice.volume=gain;
            voice.Play();
        }
    }
}
