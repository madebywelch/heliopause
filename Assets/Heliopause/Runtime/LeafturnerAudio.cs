using UnityEngine;

namespace Heliopause
{
    // Shared by the whole drift. Call at first movement with the world position
    // of the leaf or shell. The listener supplies the same cave return as drips.
    internal sealed class LeafturnerAudio
    {
        readonly Expedition game;
        readonly Takes walk=new("Fauna/LeafturnerWalk",3);
        readonly Takes lift=new("Fauna/LeafturnerLift",3);
        readonly Takes fall=new("Fauna/LeafturnerFall",3);
        readonly Takes shred=new("Fauna/LeafturnerShred",3);
        readonly Takes scurry=new("Fauna/LeafturnerScurry",3);
        readonly Takes shells=new("Fauna/LeafturnerShells",3);

        // Let a leaf land over the end of a scurry, but never
        // multiply the volume by the number of animals under it.
        readonly (AudioSource source,AudioLowPassFilter filter)[] voices=new (AudioSource,AudioLowPassFilter)[2];

        internal LeafturnerAudio(Expedition owner)
        {
            game=owner;
            for(int i=0;i<voices.Length;i++)
            {
                var child=new GameObject("Leafturner");
                child.transform.SetParent(game.weather.transform,false);
                var source=child.AddComponent<AudioSource>();
                (source.playOnAwake,source.spatialBlend,source.dopplerLevel)=(false,1,0);
                source.rolloffMode=AudioRolloffMode.Linear;
                source.minDistance=.65f;
                source.maxDistance=2.2f;
                voices[i]=(source,child.AddComponent<AudioLowPassFilter>());
            }
        }

        // Keep one cursor per animal. Each flurry covers two strides. A stopped
        // animal has no pending sounds, even if its last pose is never sent.
        internal struct Motion
        {
            float? lastPhase;
            int feeding;

            internal void Tick(LeafturnerAudio audio,in FaunaContact animal)
            {
                if(animal.Speed>0 && animal.Alarm==0)
                {
                    float phase=animal.Phase/(2*Mathf.PI);
                    if(!lastPhase.HasValue || Mathf.Abs(phase-lastPhase.Value)>=2)
                    {
                        audio?.Play(audio.walk,animal.Position,.5f);
                        lastPhase=phase;
                    }
                }
                else lastPhase=null;

                float age=animal.Act==FaunaAct.Shove?animal.ActAge:0;
                int cue=age<1.5f || age>=5.3f?0:age<2.7f?1:2+Mathf.FloorToInt((age-2.7f)/.52f);
                if(cue==feeding) return;
                feeding=cue;
                if(cue==1) audio?.Play(audio.lift,animal.Position);
                if(cue>=2) audio?.Play(audio.shred,animal.Position,.65f);
            }
        }

        internal void Fall(Vector3 at) => Play(fall,at);
        internal void Scurry(Vector3 at) => Play(scurry,at);
        internal void Shells(Vector3 at) => Play(shells,at);

        void Play(Takes takes,Vector3 at,float level=1)
        {
            if(game.Halted || AudioListener.pause || !game.Outside) return;
            float distance=Vector3.Distance(game.eyes.transform.position,at);
            if(distance>=voices[0].source.maxDistance) return;
            var sky=game.weather.Surroundings;
            float gain=game.Settings.nature*Hearing.Level(game.weather.LocalAir.Density)
                *(game.sounds ? game.sounds.Others*game.sounds.Yield : 1);
            if(sky==null || gain<=0) return;
            // Repeated taps and bites share one voice. Leave the other
            // free for the peel or a sudden retreat.
            bool detail=takes==walk || takes==shred;
            for(int i=detail?1:0;i<voices.Length;i++)
            {
                var (source,filter)=voices[i];
                if(source.isPlaying) continue;
                source.transform.position=at;
                filter.cutoffFrequency=sky.Cutoff(distance);
                source.volume=gain*level;
                source.clip=takes.Next();
                if(source.clip) source.Play();
                return;
            }
        }
    }
}
