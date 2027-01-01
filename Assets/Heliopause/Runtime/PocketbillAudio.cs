using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // One bank per flock. Call once at the shell split, each bill contact with
    // the filled hole, or the first sight of danger. No calls while fleeing.
    internal sealed class PocketbillAudio
    {
        internal const float CallRange=12;
        readonly Cue crack, tamp, alarm;

        internal PocketbillAudio(Transform parent)
        {
            crack=new(parent,"PocketbillCrack",5);
            tamp=new(parent,"PocketbillTamp",2);
            alarm=new(parent,"PocketbillAlarm",CallRange);
        }

        internal void Crack(Expedition game,Vector3 stone) => crack.Play(game,stone);
        internal void Tamp(Expedition game,Vector3 soil) => tamp.Play(game,soil);
        internal void Alarm(Expedition game,Vector3 bill) => alarm.Play(game,bill);

        internal sealed class Cue
        {
            readonly Takes takes;
            readonly AudioSource voice;
            readonly AudioLowPassFilter tone;
            readonly float reach;

            internal Cue(Transform parent,string name,float metres,float near=.7f,float pitch=1)
            {
                takes=new("Fauna/"+name,3);
                reach=metres;
                var child=new GameObject(name);
                child.transform.SetParent(parent,false);
                voice=child.AddComponent<AudioSource>();
                (voice.playOnAwake,voice.spatialBlend,voice.dopplerLevel,voice.minDistance,voice.maxDistance)=(false,1,0,near,reach);
                voice.pitch=pitch;
                tone=child.AddComponent<AudioLowPassFilter>();
            }

            internal void Play(Expedition game,Vector3 at)
            {
                // Let the first bird finish without moving its sound to a neighbour.
                if(game.Halted || AudioListener.pause || voice.isPlaying || takes.Count==0) return;
                float metres=Vector3.Distance(at,game.eyes.transform.position);
                var weather=game.weather;
                if(metres>=reach || weather.Surroundings==null || weather.StormSound==null) return;
                float exposure=game.Passage.Indoors?1:weather.StormSound.Exposure;
                float level=game.Settings.nature*game.sounds.Others*game.Passage.Gain*Hearing.Level(weather.LocalAir.Density)
                    *Lerp(.08f,1,exposure)*SmoothStep(1,0,InverseLerp(.5f*reach,reach,metres));
                if(level<=.001f) return;
                voice.transform.position=at;
                tone.cutoffFrequency=Min(game.Passage.Cutoff,Hearing.Aperture(weather.Surroundings.Cutoff(metres),exposure));
                voice.volume=level;
                voice.clip=takes.Next();
                voice.Play();
            }
        }
    }
}
