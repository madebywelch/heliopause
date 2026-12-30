using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;
using Change=Heliopause.CrewPlants.Change;
using Clump=Heliopause.PipereedBed.Clump;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal const int ReedSlots=6;
        internal enum ReedAction:byte { None,Lift,Set,Cut,CutRunner }
        internal static bool Harvest(ReedAction action) => action is ReedAction.Cut or ReedAction.CutRunner;
        internal readonly Dictionary<int,Change> reedBeds=new();
        static int ReedYear => (int)Math.Floor(LifeClock.Year(0,BinarySystem.Time));

        Change Crown(int slot) => reedBeds.TryGetValue(slot,out var bed)?bed:
            new Change {kind=Change.Reed,site=slot,seed=Seed(0),carrier=-1};

        bool HoldingRunner(int peer,out Change held)
        {
            foreach(var bed in reedBeds.Values)
                if(bed.carrier==peer) { held=bed; return true; }
            held=default;
            return false;
        }

        internal void ReturnRunners(int peer,List<Change> outgoing)
        {
            if(!HoldingRunner(peer,out var held)) return;
            held.carrier=-1;
            held.revision++;
            reedBeds[held.site]=held;
            outgoing.Add(held);
        }

        static Vector3 RunnerAt(Change bed) => new(bed.x*.1f,0,bed.z*.1f);
        static float DepthAt(Vector3 p) => Waterline(ReedEast+p.x,ReedNorth+p.z)-OpenOcean.Draft-p.y;
        static bool CloseTo(Vector3 p,Vector3 q,float radius) =>
            (p.x-q.x)*(p.x-q.x)+(p.z-q.z)*(p.z-q.z)<radius*radius;

        // Only extend the surveyed belt into adjoining shallows. Don't
        // extrapolate the mouth's fresh water supply to the whole sea.
        bool WetBed(ref Vector3 p)
        {
            double e=ReedEast+p.x,n=ReedNorth+p.z;
            p.y=OceanWorld.Height(e,n);
            return DepthAt(p) is >0 and <=.8f && !game.Drill.Barren(0,e,n);
        }

        bool Room(Vector3 p)
        {
            bool near=false;
            foreach(var root in reeds.clumps)
            {
                if(CloseTo(p,root.At,.8f)) return false;
                near|=CloseTo(p,root.At,4);
            }
            foreach(var bed in reedBeds.Values)
                if(bed.carrier==-2 && CloseTo(p,RunnerAt(bed),.8f)) return false;
            return near && WetBed(ref p) && !OverlapsRock(ReedEast+p.x,ReedNorth+p.z,.25f);
        }

        static bool Ready(Change bed,bool runner,Vector3 at,float scale) =>
            LifeClock.Season(0,BinarySystem.Time,out _)==LifeSeason.Hard &&
            (runner?bed.runnerYear:bed.cutYear)<ReedYear &&
            (!runner || BinarySystem.Time>=bed.time+RootSeconds) && scale>DepthAt(at)+.05f;

        internal bool AcceptReed(ref Change move,ReedAction action,int peer,CrewFrame? vessel=null,CrewFrame pilot=default)
        {
            if(move.kind!=Change.Reed || !move.Valid() || move.seed!=Seed(0) ||
                ReedRoots(out _,out _)==null) return false;
            var bed=Crown(move.site);
            if(move.revision!=bed.revision) return false;
            var root=reeds.clumps[move.site];
            bool runner=action==ReedAction.CutRunner || action==ReedAction.Lift && bed.carrier==-2;
            var at=action==ReedAction.Set?RunnerAt(move):runner?RunnerAt(bed):root.At;
            if(vessel is {} ship && !Change.Reaches(ship,pilot,ReedEast+at.x,ReedNorth+at.z)) return false;
            switch(action)
            {
                case ReedAction.Lift:
                    if(bed.carrier>=0 || HoldingRunner(peer,out _) || CarriedSedge(peer,out _)) return false;
                    bed.carrier=peer;
                    break;
                case ReedAction.Set:
                    if(bed.carrier!=peer || !Room(at)) return false;
                    bed.x=move.x;
                    bed.z=move.z;
                    bed.time=BinarySystem.Time;
                    bed.carrier=-2;
                    break;
                case ReedAction.Cut:
                case ReedAction.CutRunner:
                    if(runner && (bed.carrier!=-2 || !WetBed(ref at))) return false;
                    if(!Ready(bed,runner,at,root.Scale)) return false;
                    if(runner) bed.runnerYear=ReedYear;
                    else bed.cutYear=ReedYear;
                    break;
                default: return false;
            }
            bed.revision++;
            move=reedBeds[bed.site]=bed;
            if(peer==Gardener && !Harvest(action)) RunnerNotice(bed);
            return true;
        }

        internal void RunnerNotice(Change bed) =>
            game.CrewNotice(bed.carrier==-2?"Pipereed planted":"Runner lifted. Look for shallow water beside the bed");

        internal bool AimReed(double e,double n,out Change move,out ReedAction action,out bool lift,out string hint)
        {
            lift=false;
            action=ReedAction.None;
            move=default;
            hint=null;
            if(!PipereedPair.Arrived || InHand(out _)) return false;
            var p=new Vector3((float)(e-ReedEast),0,(float)(n-ReedNorth));
            bool near=p.sqrMagnitude<40*40 && ReedRoots(out _,out _)!=null;
            if(HoldingRunner(Gardener,out move))
            {
                hint="Pipereed runner     Find shallow water beside the bed";
                if(!near) return true;
                move.x=Mathf.RoundToInt(p.x*10);
                move.z=Mathf.RoundToInt(p.z*10);
                var target=RunnerAt(move);
                bool room=Room(target);
                MarkBed(ReedEast+target.x,ReedNorth+target.z,room?BedMark.Roots:BedMark.Wilts);
                if(room)
                {
                    hint="E   Plant Pipereed runner";
                    action=ReedAction.Set;
                }
                return true;
            }
            if(!near) return false;
            for(int i=0;i<reeds.clumps.Count;i++)
            {
                var root=reeds.clumps[i];
                var bed=Crown(i);
                bool runner=bed.carrier==-2 && CloseTo(p,RunnerAt(bed),.4f);
                var at=runner?RunnerAt(bed):root.At;
                if(!runner && !CloseTo(p,at,.4f)) continue;
                bool wet=!runner || WetBed(ref at);
                move=bed;
                hint=runner && BinarySystem.Time<bed.time+RootSeconds?"Pipereed rooting":"Pipereed";
                if(runner || bed.carrier==-1)
                {
                    lift=true;
                    hint+="     Hold E   Lift runner";
                    MarkBed(ReedEast+at.x,ReedNorth+at.z,BedMark.Lift);
                }
                if(wet && Ready(bed,runner,at,root.Scale))
                {
                    action=runner?ReedAction.CutRunner:ReedAction.Cut;
                    hint+="     F   Cut dry stalks for compost";
                }
                return true;
            }
            return false;
        }

        internal void GatherReed()
        {
            if(game.Pack.Store.Put(Inventory.Tool.Cuttings,Bundle,-1,Inventory.BeltSize)<Bundle)
                game.CrewNotice("Pack full");
            else game.CrewNotice("Cut 5 g of dry Pipereed for compost");
        }

        internal void TendReed(Change move,ReedAction action)
        {
            if(game.Crew?.Get<CrewPlants>() is {} crew) crew.TendReed(move,action);
            else if(AcceptReed(ref move,action,0) && Harvest(action)) GatherReed();
        }
    }
}
