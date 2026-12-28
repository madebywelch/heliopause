using UnityEngine;

namespace Heliopause
{
    // Latches, drawers and the charger, each heard from the cell that moved.
    // A swap overlaps two cells, so a second voice lets both finish.
    internal sealed class CellVoices
    {
        static readonly (string name,int takes)[] Table={
            ("CellRelease",3), ("CellSlide",3), ("CellLatch",3), ("CellSetDown",2),
            ("CellSetDownGround",2), ("CellChargeStart",0), ("CellChargeComplete",0)
        };
        readonly Expedition game;
        readonly Takes[] cues=new Takes[Table.Length];
        readonly AudioSource[] voices=new AudioSource[3];
        readonly AudioLowPassFilter[] walls=new AudioLowPassFilter[3];
        int next;

        internal CellVoices(Expedition game,VesselAudio owner)
        {
            this.game=game;
            for(int i=0;i<cues.Length;i++)
            {
                var (name,takes)=Table[i];
                cues[i]=takes==0 ? new Takes("Flight/"+name,1,Resources.Load<AudioClip>("Flight/"+name)) : new Takes("Flight/"+name,takes);
            }
            for(int i=0;i<voices.Length;i++)
            {
                var place=new GameObject("Fuel cell voice").transform;
                place.SetParent(owner.transform,false);
                var voice=voices[i]=owner.Own(place.gameObject.AddComponent<AudioSource>());
                voice.playOnAwake=false;
                voice.spatialBlend=1;
                voice.minDistance=.9f;
                voice.maxDistance=600;
                voice.dopplerLevel=0;
                walls[i]=place.gameObject.AddComponent<AudioLowPassFilter>();
                walls[i].enabled=false;
            }
            game.Cells.Cued+=Play;
        }

        void Play(CellCue cue,Vector3 at)
        {
            if(game.Halted || AudioListener.pause || game.Lost || game.AtTitle) return;
            var clip=cues[(int)cue].Next();
            if(!clip) return;
            // Air carries it. The glove on the handle carries a little without any.
            float air=game.Outside ? Squall.DensityAt(game.Altitude) : game.damage.Pressure/101.3f;
            var home=game.Home.Reach(at);
            var voice=voices[next];
            walls[next].enabled=home.Gain<.999f;
            walls[next].cutoffFrequency=home.Cutoff;
            next=(next+1)%voices.Length;
            voice.transform.position=at;
            voice.clip=clip;
            voice.volume=VesselAudio.Answer*game.Settings.steps*Mathf.Lerp(.16f,1,Mathf.Sqrt(Mathf.Clamp01(air)))*home.Gain;
            voice.Play();
        }

        internal void Stop()
        {
            game.Cells.Cued-=Play;
            foreach(var voice in voices) if(voice) Object.Destroy(voice.gameObject);
        }
    }
}
