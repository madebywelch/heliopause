using UnityEngine;
using static Heliopause.OrePreview;

namespace Heliopause
{
    // Stand-in until GroundOre ships. In the partial class below the instance
    // member GroundTool.Mining takes precedence over this imported default.
    static class OrePreview
    {
        internal static (bool Active,float Progress,int Serial,Vector3 PiecePoint,float PieceRadius,Matter PieceOre) Mining => default;
    }

    sealed partial class GroundTool
    {
        internal void SoundOre(OreAudio sound)
        {
            var state=Mining;
            sound.Tick(state.Active,state.Progress,state.Serial,state.PiecePoint,state.PieceRadius,state.PieceOre);
        }
    }

    // Only the fracture and its short ring travel from the seam through air.
    // The pulse and gulp come up the grip. The last knock is inside the pack.
    sealed class OreAudio
    {
        readonly Expedition game;
        readonly AudioClip pulse=Resources.Load<AudioClip>("Suit/OrePulse");
        readonly Takes breaks=new("Outdoors/OreBreak",3), rings=new("Outdoors/OreRing",3),
            pulls=new("Suit/OrePull",2), knocks=new("Suit/OrePack",3);
        readonly AudioSource beam, pull, pack, crack, ring;
        readonly AudioLowPassFilter glove, air;
        readonly System.Random random=new();
        int serial, stage=-1, streak;
        float last=-10;

        internal OreAudio(Expedition game,Transform parent)
        {
            this.game=game;
            GameObject Group(string name)
            {
                var go=new GameObject(name);
                go.transform.SetParent(parent,false);
                return go;
            }
            var grip=Group("Ore in the claw");
            var face=Group("Ore breaking free");
            beam=Voice(grip);
            pull=Voice(grip);
            pack=Voice(Group("Ore in the pack"));
            crack=Voice(face,true);
            ring=Voice(face,true);
            glove=grip.AddComponent<AudioLowPassFilter>();
            air=face.AddComponent<AudioLowPassFilter>();
        }

        static AudioSource Voice(GameObject go,bool outside=false)
        {
            var v=go.AddComponent<AudioSource>();
            v.playOnAwake=false;
            v.priority=outside?100:40;
            v.spatialBlend=outside?1:0;
            v.dopplerLevel=0;
            v.rolloffMode=AudioRolloffMode.Linear;
            (v.minDistance,v.maxDistance)=(1000,1001);
            return v;
        }

        static void Play(AudioSource v,AudioClip clip,float gain,float pitch,float delay=0)
        {
            if(!clip || gain<=0) return;
            v.clip=clip;
            v.volume=gain;
            v.pitch=pitch;
            if(delay>0) v.PlayDelayed(delay);
            else v.Play();
        }

        float Variation() => .95f+.1f*(float)random.NextDouble();

        internal void Tick(bool active,float progress,int receipt,Vector3 point,float radius,Matter ore)
        {
            // A slow frame can skip a pulse. Never replay missed pulses in a burst.
            int next=!active?-1:progress<.46f?0:progress<.78f?1:2;
            bool beat=next>=0 && next!=stage;
            stage=next;
            if(!beat && serial==receipt) return;
            if(Time.time-last>1.5f) streak=0;
            float gain=game.Settings.cues*(game.sounds?game.sounds.Others:1)*Mathf.Lerp(1,.70f,streak/12f);
            float grip=gain*Hearing.Glove(game,glove);
            if(beat) Play(beam,pulse,grip*(.62f+.09f*stage),(.98f+.21f*stage)*Variation());
            // A guest can receive the result after letting go or changing aim.
            if(serial==receipt) return;
            serial=receipt;
            last=Time.time;
            streak=Mathf.Min(streak+1,12);
            float size=Mathf.InverseLerp(.10f,.41f,radius);
            float pitch=Mathf.Lerp(1.16f,.79f,size)*Variation();
            float density=game.weather.LocalAir.Density;
            float distance=Vector3.Distance(point,game.eyes.transform.position);
            float loud=gain*Hearing.Level(density)*4/(4+distance);
            crack.transform.position=point;
            air.cutoffFrequency=Hearing.Cutoff(distance,density,1);
            Play(crack,breaks.Next(),loud*.88f,pitch);
            if(ore is not (Matter.Graphite or Matter.Quartz or Matter.Opal or Matter.Diamond))
                Play(ring,rings.Next(),loud*.34f,pitch*.84f);
            Play(pull,pulls.Next(),grip*.91f,pitch*Variation(),.046f);
            Play(pack,knocks.Next(),gain*Mathf.Lerp(.55f,.78f,size),pitch*.93f,.165f+.055f*size);
        }
    }
}
