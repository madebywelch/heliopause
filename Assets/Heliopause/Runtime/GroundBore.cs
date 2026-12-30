using System;
using Unity.Mathematics;

namespace Heliopause
{
    // The host advances one tripod on the well clock. Its owner supplies the
    // actual power at the plug and the ground box beneath the lip each step.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    internal sealed partial class GroundBore
    {
        internal static event Action<int,double3,Matter> Cut;
        internal const int Reach=40, KW=31;
        const float Radius=.22f;
        internal enum State { Off, Tilted, Buried, Dry, Box, Rod, Bottom, Feeding, Sorting, Blocked }
        readonly GroundJudge.Sample[] cuttings=new GroundJudge.Sample[(int)Matter.Diamond+1];
        readonly int world;
        readonly double3 collar;
        readonly float face;
        internal int Rods { get; private set; }
        internal int Depth { get; private set; }
        internal Matter Delivered { get; private set; }
        internal Matter Contact { get; private set; }
        internal string Trouble { get; private set; }
        internal float Feed { get; private set; }
        float discharge;

        internal GroundBore(int world,double3 collar,Crafting goods)
        {
            this.world=world;
            this.collar=collar;
            face=goods.Face;
        }

        internal bool AddRod()
        {
            if(Rods>=Reach || Rods!=Depth) return false;
            Rods++;
            return true;
        }

        Matter Ready()
        {
            for(var ore=Matter.Quartz;ore<=Matter.Diamond;ore++)
                if(cuttings[(int)ore].volume>=face && Smelt.Uses(ore)) return ore;
            return Matter.Air;
        }

        // One millilitre per second. A full chute can finish a lump before
        // another rod is fitted. Keep the fines and their grade between boxes.
        internal State Advance(uint time,float kw,bool tilted,bool buried,ref float oilMl,Shipment box)
        {
            Trouble=null;
            if(GroundLog.Guest || world!=OceanWorld.World || !(kw>=KW)) return State.Off;
            if(buried) return State.Buried;
            if(tilted) return State.Tilted;
            if(!(oilMl>=WellState.Step)) return State.Dry;
            if(box is not { Own:true, Stage:FreightStage.Ground } || box.Filled>=Shipment.Most) return State.Box;
            var ore=Ready();
            if(ore!=Matter.Air)
            {
                ref var sample=ref cuttings[(int)ore];
                double grade=sample.assay/sample.volume;
                if(discharge+WellState.Step>=Stuff.LumpKg)
                {
                    if(box.Take(Stuff.Lump(ore,(float)grade))==0) return State.Box;
                    Delivered=ore;
                    sample.volume-=face;
                    sample.assay=sample.volume*grade;
                    discharge=0;
                }
                else discharge+=WellState.Step;
                oilMl-=WellState.Step;
                return State.Sorting;
            }
            if(Depth==Rods) return Depth==Reach?State.Bottom:State.Rod;
            if(Feed+WellState.Step>=1)
            {
                if(!GroundJudge.Idle) return State.Blocked;
                // A fine brush blends its wall again on every pass. A fixed
                // round cut leaves the same hole when a second bit follows.
                var at=collar-new double3(0,Depth-Radius,0);
                var cut=new GroundChange(GroundKind.Dig,at.x,at.y,at.z,new float3(0,-GroundKit.RodLength,0),Radius,time,world:world);
                if(!cut.On(world)) { Trouble="Outside the survey"; return State.Blocked; }
                var got=GroundJudge.Now(world,cut,cuttings);
                if(got.refusal!=null) { Trouble=got.refusal; return State.Blocked; }
                Contact=got.ore>0?got.best:got.rock>0?Matter.Rock:got.Volume>0?Matter.Soil:Matter.Air;
                Depth++;
                Feed=0;
                if(Contact!=Matter.Air) Cut?.Invoke(world,collar,Contact);
            }
            else Feed+=WellState.Step;
            // Feeding and conveying overlap. Never bank idle time in barren rock.
            discharge=Math.Min(1,discharge+WellState.Step);
            oilMl-=WellState.Step;
            return State.Feeding;
        }
    }
}
