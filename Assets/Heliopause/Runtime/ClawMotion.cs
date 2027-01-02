using UnityEngine;

namespace Heliopause
{
    public sealed partial class HeldTools
    {
        ClawMotion nose;

        internal ClawRig ChangeClaw(ClawMode wanted,float dt)
        {
            // On the way down the pack holds nothing, and the nose stays as it was.
            if(game.Pack.Held==Inventory.Tool.Grip) nose.Rig.Fit(game.Pack.HeldFit);
            if(game.Paused) dt=0;
            var cut=game.Cutter;
            nose.Tick(wanted,dt,wanted==ClawMode.Dig?cut.HeatGlow:0);
            nose.Rig.Flow(nose.Digging?cut.Flow:GroundTool.Work.None,cut.Level,dt,
                nose.Digging && cut.Mining.Active,GlassLight(game));
            return nose.Rig;
        }

        // A multi-tool at work in somebody's hand: its mode, its light and the ore it pulls.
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

            internal bool Digging => Rig.Mode==ClawMode.Dig;

            internal ClawMotion(ClawRig rig,ClawMode initial)
            {
                Rig=rig;
                Rig.Rest(initial);
            }

            internal void Tick(ClawMode wanted,float dt,float heat=0)
            {
                if(Rig.Mode!=wanted) Rig.Rest(wanted);
                Rig.Glow(dt,heat);
            }
        }
    }
}
