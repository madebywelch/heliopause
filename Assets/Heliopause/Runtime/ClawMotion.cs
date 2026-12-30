using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public sealed partial class HeldTools
    {
        ClawMotion nose;
        internal bool MouthOpen => nose==null || !nose.Rig.Root.gameObject.activeInHierarchy || nose.Digging;

        internal ClawRig ChangeClaw(ClawMode wanted,float dt)
        {
            nose??=new ClawMotion(TakeClaw(mount),wanted);
            nose.Tick(wanted,game.Paused?0:dt,game.Settings.nature*(game.sounds?game.sounds.Others:1));
            var cut=game.Cutter;
            nose.Rig.Flow(nose.Digging?cut.Flow:GroundTool.Work.None,cut.Level,game.Paused?0:dt);
            return nose.Rig;
        }

        // Every mode has a reversible path from the same closed, empty throat.
        // Travel back along the current path until zero, then out along the latest choice.
        internal sealed class ClawMotion
        {
            internal readonly ClawRig Rig;
            readonly AudioSource motor, parts;
            readonly Takes slide=new("Flight/CellSlide",3), click=new("Flight/CellLatch",3);
            float travel=1, spin;
            internal bool Digging => Rig.Mode==ClawMode.Dig && travel==1;

            internal ClawMotion(ClawRig rig,ClawMode initial)
            {
                Rig=rig;
                Rig.Rest(initial);
                motor=rig.Root.gameObject.AddComponent<AudioSource>();
                parts=rig.Root.gameObject.AddComponent<AudioSource>();
                motor.playOnAwake=parts.playOnAwake=false;
                motor.loop=true;
                motor.clip=Resources.Load<AudioClip>("Outdoors/DrillMotor");
                parts.pitch=1.45f;
            }

            internal void Tick(ClawMode wanted,float dt,float gain)
            {
                if(dt<=0) return;
                var mode=Rig.Mode;
                bool moving=mode!=wanted || travel<1;
                if(!moving && spin==0) return;
                spin=MoveTowards(spin,moving?1:0,dt*20);
                motor.volume=.16f*gain*spin;
                motor.pitch=1.35f+.35f*spin;
                if(spin==0) motor.Stop();
                else if(!motor.isPlaying && motor.clip) motor.Play();
                if(!moving) return;

                float step=dt/.2f;
                travel+=mode==wanted?step:-step;
                if(travel<=0 && mode!=wanted)
                {
                    mode=wanted;
                    travel=-travel;
                    if(slide.Next() is AudioClip collar) parts.Strike(collar,.28f*gain);
                }
                travel=Min(1,travel);
                if(travel==1 && click.Next() is AudioClip stop) parts.Strike(stop,.19f*gain);

                var (open,reach)=Casting.At(mode);
                if(mode==ClawMode.Build)
                {
                    // The orange ring needs clearance in both directions.
                    open=SmoothStep(0,5,Min(travel,1-travel)/.2f);
                    reach*=SmoothStep(0,1,InverseLerp(.2f,.8f,travel));
                }
                else if(mode==ClawMode.Dig) open*=SmoothStep(0,1,travel);
                else
                {
                    open*=SmoothStep(0,1,travel/.6f);
                    reach*=SmoothStep(0,1,InverseLerp(.6f,1,travel));
                }
                Rig.Turn(mode,open,reach);
            }
        }
    }
}
