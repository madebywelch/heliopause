using UnityEngine;
using static Heliopause.OrePreview;

namespace Heliopause
{
    // Stand-in until GroundOre ships. In the partial class below the instance
    // member GroundTool.Mining takes precedence over this imported default.
    static class OrePreview
    {
        internal static (bool Active,bool Aimed,bool Spent,float Progress,int Serial,Vector3 PiecePoint,float PieceRadius,Matter PieceOre) Mining => default;
    }

    sealed partial class GroundTool
    {
        // Same motor in ore, soil and wood. Original tools keep their recorded pitch.
        internal float CutTone => game.Pack.HeldFit switch
        {
            ClawFit.Basic=>1.09f,
            ClawFit.Upgraded=>.81f,
            _=>1
        };

        internal void SoundOre(OreAudio sound)
        {
            var state=Mining;
            // A trunk runs the same beam until the tree lets go and cracks. Without an
            // aim at ore nothing bridges a gap, so it stops in the frame the cut does.
            bool tree=CuttingTree;
            sound.Tick(tree || state.Active,!tree && state.Aimed,!tree && state.Spent,tree?TreeProgress:state.Progress,state.Serial,state.PiecePoint,state.PieceRadius,state.PieceOre);
        }
    }

    // Only the fracture and its short ring travel from the seam through air.
    // The beam and gulp come up the grip. OreFlight sounds the pack at landing.
    sealed class OreAudio
    {
        readonly Expedition game;
        readonly AudioClip pulse=Resources.Load<AudioClip>("Suit/OrePulse");
        readonly Takes breaks=new("Outdoors/OreBreak",3), rings=new("Outdoors/OreRing",3),
            pulls=new("Suit/OrePull",2);
        readonly AudioSource beam, leap, pull, crack, ring;
        readonly AudioLowPassFilter glove, air;
        readonly System.Random random=new();
        // Near-zero samples about a fifth of the way apart in OreBeam (48 kHz).
        static readonly int[] BeamStarts={256,40021,80106,120385,160240};
        readonly ShuffleBag<int> loads;
        readonly ShuffleBag<float>[] suction;
        int serial, streak, load, gulp;
        float beamPitch=1, beamGain=1;
        bool holding, fading;
        float level, progress, contact;
        float last=-10, leapGain, pullGain;

        internal OreAudio(Expedition game,Transform parent)
        {
            this.game=game;
            loads=new(new[]{-2,-1,0,1,2},random);
            // The two gulp recordings alternate. Shuffle three small pitch
            // offsets separately for each so neither returns the same way.
            suction=new ShuffleBag<float>[pulls.Count];
            for(int i=0;i<suction.Length;i++)
                suction[i]=new(new[]{.96f,1f,1.04f},random);
            GameObject Group(string name)
            {
                var go=new GameObject(name);
                go.transform.SetParent(parent,false);
                return go;
            }
            var grip=Group("Ore in the claw");
            var face=Group("Ore breaking free");
            beam=Voice(grip);
            beam.clip=Resources.Load<AudioClip>("Suit/OreBeam");
            beam.loop=true;
            beam.volume=0;
            leap=Voice(grip);
            pull=Voice(grip);
            crack=Voice(face,true);
            ring=Voice(face,true);
            glove=grip.AddComponent<AudioLowPassFilter>();
            air=face.AddComponent<AudioLowPassFilter>();
        }

        static AudioSource Voice(GameObject go,bool outside=false)
        {
            var v=go.AddComponent<AudioSource>();
            v.playOnAwake=false;
            v.outputAudioMixerGroup=VesselAudio.Workshop;
            v.priority=outside?55:40;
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

        float Softness() => .84f+.16f*(float)random.NextDouble();
        float Variation() => .95f+.1f*(float)random.NextDouble();

        internal void Tick(bool active,bool aimed,bool spent,float next,int receipt,Vector3 point,float radius,Matter ore)
        {
            if(!active && !holding && level==0 && serial==receipt) return;
            if(Time.time-last>1.5f) streak=0;
            float gain=game.Settings.steps*(game.sounds?game.sounds.Others:1);
            // Repeated hits settle back. The motor holds its level for the whole cut.
            float motor=gain*Hearing.Glove(game,glove);
            float repeat=Mathf.Lerp(1,.70f,streak/12f);
            gain*=repeat;
            float grip=motor*repeat;
            // Make room for the pack impact even during a pull already in flight.
            // Leave the break and ring at the seam in their world position.
            float bed=game.sounds?game.sounds.GripLevel:1;
            leap.volume=leapGain*bed;
            pull.volume=pullGain*bed;

            // Bridge the old rule's 100 ms gap only while still pulling on ore.
            // A fresh pull under the same hold marks the leap, even for a guest
            // whose receipt for the last piece hasn't arrived yet.
            if(active) contact=Time.time;
            bool live=!spent && (active || holding && aimed && Time.time-contact<.16f && game.Hands.Held(Act.Dig));
            bool handoff=live && holding && active && next<progress;
            // A new bite accents the continuous beam without retuning it.
            if(live && !holding) load=loads.Next();
            if(handoff)
            {
                leapGain=grip*.48f;
                Play(leap,pulse,leapGain*bed,1.36f*Variation());
            }
            if(active) progress=next;
            if(holding && !live) fading=spent;
            holding=live;

            // Release clips the current quickly. A spent seam winds down in pitch
            // and level, even if Spent was only true for a single frame.
            float duration=live?.055f:fading?.42f:.045f;
            level=Mathf.MoveTowards(level,live?1:0,Time.unscaledDeltaTime/duration);
            // Ease into each load over at most 100 ms. Seek only from
            // silence so a held beam keeps its continuous texture.
            float step=Time.unscaledDeltaTime/.1f;
            float tone=game.Cutter.CutTone*(1+load*.012f), strength=.91f-load*.04f;
            bool playing=beam.isPlaying;
            beamPitch=!playing?tone:Mathf.MoveTowards(beamPitch,tone,.048f*step);
            beamGain=!playing?strength:Mathf.MoveTowards(beamGain,strength,.16f*step);
            beam.pitch=!live && fading?Mathf.Lerp(.57f,beamPitch,level):beamPitch;
            beam.volume=motor*.74f*beamGain*level*bed;
            if(level>0 && beam.clip && !playing)
            {
                beam.timeSamples=BeamStarts[load+2];
                beam.Play();
            }
            if(level==0 && playing) beam.Stop();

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
            air.cutoffFrequency=Hearing.Cutoff(distance,density,Hearing.Helmet(game));
            if(loud>0) Play(crack,breaks.Next(),loud*.88f*Softness(),pitch);
            if(ore is not (Matter.Graphite or Matter.Quartz or Matter.Opal or Matter.Diamond))
                Play(ring,rings.Next(),loud*.34f,pitch*.84f);
            if(grip>0 && suction.Length>0)
            {
                pullGain=grip*.91f*Softness();
                Play(pull,pulls.Next(),pullGain*bed,pitch*suction[gulp].Next(),.046f);
                gulp=(gulp+1)%suction.Length;
            }
        }
    }
}
