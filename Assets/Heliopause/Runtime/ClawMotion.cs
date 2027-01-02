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
            // On the way down the pack holds nothing, and the nose stays as it was.
            if(game.Pack.Held==Inventory.Tool.Grip) nose.Rig.Fit(game.Pack.HeldFit);
            nose.Tick(wanted,game.Paused?0:dt,game.Settings.nature*(game.sounds?game.sounds.Others:1));
            var cut=game.Cutter;
            nose.Rig.Heat(nose.Digging?cut.HeatGlow:0);
            nose.Rig.Flow(nose.Digging?cut.Flow:GroundTool.Work.None,cut.Level,game.Paused?0:dt);
            return nose.Rig;
        }

        // Every mode has a reversible path from the same closed, empty throat.
        // Travel back along the current path until zero, then out along the latest choice.
        internal sealed class ClawMotion
        {
            internal readonly ClawRig Rig;
            // A remote claw can move between wearers with its pooled suit.
            internal int Peer;
            internal OrePull Pull;
            internal void Mine(Expedition game,OreContact ore,bool broke,bool plain,float dt)
            {
                if(broke || ore.Active) Pull??=new OrePull(game,Rig,remote:true);
                Pull?.Tick(ore,broke,dt,plain);
            }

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
                motor.priority=parts.priority=40;
                motor.loop=true;
                motor.clip=Resources.Load<AudioClip>("Outdoors/DrillMotor");
                parts.pitch=1.45f;
            }

            // Mode changes animate in sight. A tool taken from the belt is already set.
            internal void Equip(ClawMode mode)
            {
                travel=1;
                spin=0;
                Rig.Rest(mode);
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
                if(spin==0 || gain<=0) { if(motor.isPlaying) motor.Stop(); }
                else if(!motor.isPlaying && motor.clip) motor.Play();
                if(!moving) return;

                float step=dt/.2f;
                travel+=mode==wanted?step:-step;
                if(travel<=0 && mode!=wanted)
                {
                    mode=wanted;
                    travel=-travel;
                    if(gain>0 && slide.Next() is AudioClip collar) parts.Strike(collar,.28f*gain);
                }
                travel=Min(1,travel);
                if(travel==1 && gain>0 && click.Next() is AudioClip stop) parts.Strike(stop,.19f*gain);

                var (open,reach)=Casting.At(mode);
                if(mode==ClawMode.Dig) open*=SmoothStep(0,1,travel);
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
