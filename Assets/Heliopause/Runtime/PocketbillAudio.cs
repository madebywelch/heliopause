using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // One bank per flock. Call once at the shell split, each bill contact with
    // the filled hole, or the first sight of danger. No calls while fleeing.
    internal sealed class PocketbillAudio
    {
        internal const float CallRange=12;
        readonly Cue crack, tamp, alarm, hop;

        internal PocketbillAudio(Transform parent)
        {
            crack=new(parent,"PocketbillCrack",5);
            tamp=new(parent,"PocketbillTamp",2);
            alarm=new(parent,"PocketbillAlarm",CallRange,3);
            hop=new(parent,"PocketbillTamp",16,1.5f,1.15f);
        }

        internal void Crack(Expedition game,Vector3 stone) => crack.Play(game,stone);
        internal void Tamp(Expedition game,Vector3 soil) => tamp.Play(game,soil);
        internal void Alarm(Expedition game,Vector3 bill)
        {
            if(Time.time>=game.sounds.BillAlarmAt && alarm.Play(game,bill))
                game.sounds.BillAlarmAt=Time.time+FaunaVoices.CallGap;
        }

        // Pocketbills escape on foot. One light push per hop, grouped across the flock.
        internal void Hop(Expedition game,Vector3 at)
        {
            if(Time.time>=game.sounds.BillHopAt && hop.Play(game,at))
                game.sounds.BillHopAt=Time.time+.4f;
        }

        internal sealed class Cue
        {
            readonly Takes takes;
            readonly AudioSource voice;
            readonly AudioLowPassFilter tone;
            readonly float reach;
            readonly bool frame;

            // Through the frame: the hull carries the blow to anyone aboard, only duller.
            internal Cue(Transform parent,string name,float metres,float near=.7f,float pitch=1,bool frame=false)
            {
                this.frame=frame;
                takes=new("Fauna/"+name,3);
                reach=metres;
                var child=new GameObject(name);
                child.transform.SetParent(parent,false);
                voice=child.AddComponent<AudioSource>();
                (voice.playOnAwake,voice.spatialBlend,voice.dopplerLevel,voice.minDistance,voice.maxDistance)=(false,1,0,near,reach);
                voice.pitch=pitch;
                tone=child.AddComponent<AudioLowPassFilter>();
            }

            internal bool Play(Expedition game,Vector3 at)
            {
                // Let the first bird finish without moving its sound to a neighbour.
                if(game.Halted || AudioListener.pause || voice.isPlaying || takes.Count==0) return false;
                float metres=Vector3.Distance(at,game.eyes.transform.position);
                var weather=game.weather;
                if(metres>=reach || weather.Surroundings==null || weather.StormSound==null) return false;
                float exposure=game.Passage.Indoors?1:weather.StormSound.Exposure;
                bool struck=frame && !game.Outside && !game.Exterior;
                float level=game.Settings.nature*game.sounds.Others*game.Passage.Gain*Hearing.Level(weather.LocalAir.Density)
                    *(struck?1:Lerp(.08f,1,exposure)*Hearing.CallGain(game,exposure))*SmoothStep(1,0,InverseLerp(.5f*reach,reach,metres));
                if(level<=.001f) return false;
                voice.transform.position=at;
                float cutoff=Hearing.Aperture(weather.Surroundings.Cutoff(metres),exposure);
                tone.cutoffFrequency=Min(game.Passage.Cutoff,struck?Max(3000,cutoff):Hearing.HullCutoff(game,cutoff,exposure));
                voice.volume=level;
                voice.clip=takes.Next();
                voice.Play();
                return true;
            }
        }
    }
}
