using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Foldrays within a few metres, for somebody who came to look. Whoever draws them
    // calls Hear for each one every frame with the seconds it draws them at, Drop when a
    // pearl falls into its hollow, and then Tick once.
    // The nearest flier leads, one stroke for each beat of its fins and none in a glide,
    // so a burst says that one is coming and the silence after the pat that it is home.
    // A sleeping pile has one breath at a time, for an ear right at the stone.
    internal sealed class FoldrayAudio
    {
        // Metres at which each is gone. It fades over the outer half.
        const float WingReach=5, TouchReach=4, BreathReach=1.5f;
        // Seconds between breaths of a pile, whoever draws them.
        const float Hush=5;

        readonly Takes strokes=new("Fauna/FoldrayWing",6), pats=new("Fauna/FoldrayLand",3),
            scuffs=new("Footsteps/ScuffHard",3), clicks=new("Fauna/FoldrayPearl",4), sighs=new("Fauna/FoldrayBreath",3);
        readonly AudioSource wing, touch, chest;
        readonly AudioLowPassFilter wingTone, touchTone, chestTone;
        readonly Dictionary<uint,float> aloft=new();
        readonly List<FaunaContact> near=new();
        Vector3? landed, dropped;
        uint? roller;
        float lastTurn;
        // What the ear has got used to, 0 to 1. Ninety strokes or ten breaths fill it.
        float flown, slept;
        float now=float.NaN, before=float.NaN, breathed=float.NegativeInfinity;

        internal FoldrayAudio(Transform parent)
        {
            (AudioSource,AudioLowPassFilter) Voice(string name)
            {
                var child=new GameObject(name);
                child.transform.SetParent(parent,false);
                var voice=child.AddComponent<AudioSource>();
                (voice.playOnAwake,voice.spatialBlend,voice.dopplerLevel,voice.minDistance,voice.maxDistance)=(false,1,0,.7f,WingReach);
                return (voice,child.AddComponent<AudioLowPassFilter>());
            }
            (wing,wingTone)=Voice("Foldray wings");
            (touch,touchTone)=Voice("Foldray feet and pearls");
            (chest,chestTone)=Voice("Foldrays asleep");
        }

        internal void Hear(in FaunaContact a,float seconds)
        {
            now=seconds;
            if(a.Dead) return;
            near.Add(a);
        }

        internal void Drop(Vector3 at) => dropped=at;

        internal void Tick(Expedition game,float dt)
        {
            var weather=game.weather;
            if(game.Halted || AudioListener.pause || weather.Surroundings==null || weather.StormSound==null)
            {
                Forget();
                return;
            }
            float exposure=game.Passage.Indoors?1:weather.StormSound.Exposure;
            float gain=game.Settings.nature*game.sounds.Others*game.Passage.Gain*Hearing.CallGain(game,exposure);
            Play(dt,game.eyes.transform.position,gain,weather.LocalAir.Density,exposure,weather.Surroundings,
                Hearing.HullCutoff(game,game.Passage.Cutoff,exposure));
        }

        void Forget()
        {
            near.Clear();
            aloft.Clear();
            (landed,dropped)=(null,null);
            before=float.NaN;
        }

        internal void Play(float dt,Vector3 ear,float nature,float density,float exposure,Soundscape sky,float walls=22000)
        {
            flown=Max(0,flown-dt/60);
            slept=Max(0,slept-dt/300);
            // After a jump of the clock nobody has just landed and no stroke was missed.
            bool steady=now>before && now-before<.25f;
            if(!steady) aloft.Clear();
            FaunaContact lead=default, sleeper=default, pushing=default;
            float leads=WingReach*WingReach, sleeps=BreathReach*BreathReach, rolls=BreathReach*BreathReach;
            foreach(var a in near)
            {
                float square=(a.Position-ear).sqrMagnitude;
                if(a.Leap>.5f)
                {
                    aloft[a.Id]=now;
                    if(square<leads) (lead,leads)=(a,square);
                    continue;
                }
                if(aloft.Remove(a.Id,out float seen) && now-seen<.25f) landed=a.Position;
                if(a.Act==FaunaAct.Roll && square<rolls) (pushing,rolls)=(a,square);
                if(a.Rest>.9f && square<sleeps && Crossed(FoldrayMotion.Breath(a.Id,before),FoldrayMotion.Breath(a.Id,now),FoldrayMotion.Out))
                    (sleeper,sleeps)=(a,square);
            }
            near.Clear();

            bool Say(AudioSource voice,AudioLowPassFilter tone,Takes takes,Vector3 at,float reach,float level,float pitch)
            {
                float metres=Vector3.Distance(at,ear);
                level*=nature*SmoothStep(1,0,InverseLerp(.5f*reach,reach,metres))*Lerp(.08f,1,exposure)*Hearing.Level(density);
                if(level<=.001f || takes.Count==0) return false;
                voice.transform.position=at;
                tone.cutoffFrequency=Min(walls,Hearing.Aperture(sky?.Cutoff(metres)??Hearing.Cutoff(metres,density,1),exposure));
                (voice.volume,voice.pitch,voice.clip)=(level,pitch,takes.Next());
                voice.Play();
                return true;
            }

            // The pearl moves for the first two thirds of each turn. A short stone scuff
            // just after the nose starts forward leaves room for the final click.
            float turn=Repeat(pushing.Phase/(2*PI),1);
            bool push=steady && roller==pushing.Id && Crossed(lastTurn,turn<lastTurn?turn+1:turn,.08f);
            roller=pushing.Act==FaunaAct.Roll?pushing.Id:null;
            lastTurn=turn;

            // A pearl that falls home is what one waited for, so it goes before a landing.
            if((dropped??landed) is {} spot)
                Say(touch,touchTone,dropped==null?pats:clicks,spot,TouchReach,1,1);
            else if(push && roller.HasValue)
                Say(touch,touchTone,scuffs,pushing.Position,BreathReach,.35f,1.75f);
            (landed,dropped)=(null,null);

            // The strength of the beat as drawn. Below a fifth the fins are held out.
            float beat=lead.Air.y;
            if(steady && beat>.2f && Crossed(FoldrayMotion.Beat(lead.Id,before),FoldrayMotion.Beat(lead.Id,now),FoldrayMotion.Down) &&
                // Heavy with nectar it sounds a little lower.
                Say(wing,wingTone,strokes,lead.Position,WingReach,Lerp(.3f,1,beat)*Lerp(1,.5f,flown),(.97f+.08f*(lead.Id%5)/4)*Lerp(1.04f,.94f,lead.Throat)))
                flown=Min(1,flown+1/90f);

            if(steady && sleeper.Species==FaunaKinds.Foldray && (now-breathed>Hush || now<breathed) &&
                Say(chest,chestTone,sighs,sleeper.Position,BreathReach,Lerp(1,.4f,slept),.95f+.1f*(sleeper.Id%5)/4))
                (breathed,slept)=(now,Min(1,slept+.1f));
            before=now;
        }

        // Whether a count of turns went past this part of a turn.
        static bool Crossed(float from,float to,float part) => Floor(to-part)>Floor(from-part);
    }
}
