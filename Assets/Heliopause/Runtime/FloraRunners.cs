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
        internal Dictionary<int,Change> reedBeds => history.reedBeds;
        static int ReedYear => (int)Math.Floor(LifeClock.Year(0,BinarySystem.Time));

        Change Crown(int slot) => reedBeds.TryGetValue(slot,out var bed)?bed:
            new Change {kind=Change.Reed,site=slot,seed=Seed(0),carrier=-1};

        static bool HoldingRunner(FloraHistory history,int peer,out Change held)
        {
            foreach(var bed in history.reedBeds.Values)
                if(bed.carrier==peer) { held=bed; return true; }
            held=default;
            return false;
        }

        internal static void ReturnRunners(FloraHistory history,int peer,List<Change> outgoing)
        {
            if(!HoldingRunner(history,peer,out var held)) return;
            held.carrier=-1;
            held.revision++;
            history.reedBeds[held.site]=held;
            outgoing.Add(held);
        }

        static Vector3 RunnerAt(Change bed) => new(bed.x*.1f,0,bed.z*.1f);
        static float DepthAt(Vector3 p) => Waterline(ReedEast+p.x,ReedNorth+p.z)-OpenOcean.Draft-p.y;
        static bool CloseTo(Vector3 p,Vector3 q,float radius) =>
            (p.x-q.x)*(p.x-q.x)+(p.z-q.z)*(p.z-q.z)<radius*radius;

        // Only extend the surveyed belt into adjoining shallows. Don't
        // extrapolate the mouth's fresh water supply to the whole sea.
        bool WetBed(ref Vector3 p) => WetBed(ref p,game.Drill);

        static bool WetBed(ref Vector3 p,Drilling drill)
        {
            double e=ReedEast+p.x,n=ReedNorth+p.z;
            p.y=OceanWorld.Height(e,n);
            return DepthAt(p) is >0 and <=.8f && !(drill?.Barren(0,e,n) ?? ServerOil(e,n));
        }

        static bool Room(Vector3 p,IReadOnlyList<Clump> roots,FloraHistory history,Drilling drill)
        {
            bool near=false;
            foreach(var root in roots)
            {
                if(CloseTo(p,root.At,.8f)) return false;
                near|=CloseTo(p,root.At,4);
            }
            foreach(var bed in history.reedBeds.Values)
                if(bed.carrier==-2 && CloseTo(p,RunnerAt(bed),.8f)) return false;
            return near && WetBed(ref p,drill) && !OverlapsRock(ReedEast+p.x,ReedNorth+p.z,.25f);
        }

        static bool Ready(Change bed,bool runner,Vector3 at,float scale,double now) =>
            LifeClock.Season(0,now,out _)==LifeSeason.Hard &&
            (runner?bed.runnerYear:bed.cutYear)<(int)Math.Floor(LifeClock.Year(0,now)) &&
            (!runner || now>=bed.time+RootSeconds) && scale>DepthAt(at)+.05f;

        internal bool AcceptReed(ref Change move,ReedAction action,int peer,CrewFrame? vessel=null,CrewFrame pilot=default)
        {
            if(!AcceptReed(ref move,action,peer,vessel,pilot,Seed(0),BinarySystem.Time,history,ReedRoots(out _,out _),game.Drill)) return false;
            if(peer==Gardener && !Harvest(action)) RunnerNotice(move);
            return true;
        }

        internal static bool AcceptReed(ref Change move,ReedAction action,int peer,CrewFrame? vessel,CrewFrame pilot,
            uint terrain,double now,FloraHistory history,IReadOnlyList<Clump> roots,Drilling drill=null)
        {
            if(move.kind!=Change.Reed || !move.Valid() || move.seed!=terrain || roots==null || move.site>=roots.Count) return false;
            var bed=history.reedBeds.TryGetValue(move.site,out var current)?current:
                new Change {kind=Change.Reed,site=move.site,seed=terrain,carrier=-1};
            if(move.revision!=bed.revision) return false;
            var root=roots[move.site];
            bool runner=action==ReedAction.CutRunner || action==ReedAction.Lift && bed.carrier==-2;
            var at=action==ReedAction.Set?RunnerAt(move):runner?RunnerAt(bed):root.At;
            if(vessel is {} ship && !Change.Reaches(ship,pilot,ReedEast+at.x,ReedNorth+at.z)) return false;
            switch(action)
            {
                case ReedAction.Lift:
                    if(bed.carrier>=0 || HoldingRunner(history,peer,out _) || Carrying(history,peer)) return false;
                    bed.carrier=peer;
                    break;
                case ReedAction.Set:
                    if(bed.carrier!=peer || !Room(at,roots,history,drill)) return false;
                    bed.x=move.x;
                    bed.z=move.z;
                    bed.time=now;
                    bed.carrier=-2;
                    break;
                case ReedAction.Cut:
                case ReedAction.CutRunner:
                    if(runner && (bed.carrier!=-2 || !WetBed(ref at,drill))) return false;
                    if(!Ready(bed,runner,at,root.Scale,now)) return false;
                    int year=(int)Math.Floor(LifeClock.Year(0,now));
                    if(runner) bed.runnerYear=year;
                    else bed.cutYear=year;
                    break;
                default: return false;
            }
            bed.revision++;
            move=history.reedBeds[bed.site]=bed;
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
            if(HoldingRunner(history,Gardener,out move))
            {
                hint="Pipereed runner     Find shallow water beside the bed";
                if(!near) return true;
                move.x=Mathf.RoundToInt(p.x*10);
                move.z=Mathf.RoundToInt(p.z*10);
                var target=RunnerAt(move);
                bool room=Room(target,reeds.clumps,history,game.Drill);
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
                if(wet && Ready(bed,runner,at,root.Scale,BinarySystem.Time))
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
