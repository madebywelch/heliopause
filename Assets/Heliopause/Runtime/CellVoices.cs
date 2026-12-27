using UnityEngine;

namespace Heliopause
{
    // Latches, drawers and the charger, each heard from the cell that moved.
    // A swap overlaps two cells, so a second voice lets both finish.
    internal sealed class CellVoices
    {
        static readonly (string name,int takes,float gain)[] Table={
            ("CellRelease",3,.62f), ("CellSlide",3,.55f), ("CellLatch",3,.80f), ("CellSetDown",2,.70f),
            ("CellSetDownGround",2,.62f), ("CellChargeStart",0,.40f), ("CellChargeComplete",0,.40f)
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
                var (name,takes,_)=Table[i];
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
            if(game.Paused || AudioListener.pause || game.Lost || game.AtTitle) return;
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
            voice.volume=Table[(int)cue].gain*game.Settings.steps*Mathf.Lerp(.16f,1,Mathf.Sqrt(Mathf.Clamp01(air)))*home.Gain;
            voice.Play();
        }

        internal void Stop()
        {
            game.Cells.Cued-=Play;
            foreach(var voice in voices) if(voice) Object.Destroy(voice.gameObject);
        }
    }
}
