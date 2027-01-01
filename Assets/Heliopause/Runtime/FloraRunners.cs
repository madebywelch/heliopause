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
        internal const int ReedSlots=6,MaxReeds=4096;
        internal enum ReedAction:byte { None,Lift,Set,Cut,CutRunner }
        internal static bool Harvest(ReedAction action) => action is ReedAction.Cut or ReedAction.CutRunner;
        internal Dictionary<(int,int,int),Change> reedBeds => history.reedBeds;
        static int ReedYear => (int)Math.Floor(LifeClock.Year(0,BinarySystem.Time));

        Change Crown(int slot,int x=0,int z=0) => reedBeds.TryGetValue((x,z,slot),out var bed)?bed:
            new Change {kind=Change.Reed,site=slot,x=x,z=z,seed=Seed(0),carrier=-1};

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
            history.reedBeds[held.Donor]=held;
            outgoing.Add(held);
        }

        static Vector3 RunnerAt(Change bed) => new(bed.bedX*.1f,0,bed.bedZ*.1f);
        static float DepthAt(Vector3 p,in Change bed=default) => Waterline(bed.ReedOriginX+p.x,bed.ReedOriginZ+p.z)-OpenOcean.Draft-p.y;
        static bool CloseTo(Vector3 p,Vector3 q,float radius) =>
            (p.x-q.x)*(p.x-q.x)+(p.z-q.z)*(p.z-q.z)<radius*radius;

        // Only extend the surveyed belt into adjoining shallows. Don't
        // extrapolate the mouth's fresh water supply to the whole sea.
        bool WetBed(ref Vector3 p) => WetBed(ref p,game.Drill);

        static bool WetBed(ref Vector3 p,Drilling drill,in Change bed=default)
        {
            double e=bed.ReedOriginX+p.x,n=bed.ReedOriginZ+p.z;
            if(bed.Margin)
            {
                if(Scoured(e,n) || !FloorAt(0,e,n,out p.y)) return false;
            }
            else p.y=OceanWorld.Height(e,n);
            return DepthAt(p,bed) is >0 and <=.8f && !(drill?.Barren(0,e,n) ?? ServerOil(e,n));
        }

        static bool Room(in Change move,Clump donor,IReadOnlyList<Clump> roots,FloraHistory history,Drilling drill,
            FloraField local=null)
        {
            var p=RunnerAt(move);
            double e=move.ReedOriginX+p.x,n=move.ReedOriginZ+p.z;
            if(move.Margin)
            {
                if(!CloseTo(p,donor.At,4)) return false;
                if(local==null ? !ClearMargin(e,n) : !local.ClearLoadedMargin(e,n)) return false;
            }
            else
            {
                bool near=false;
                foreach(var root in roots)
                {
                    if(CloseTo(p,root.At,.8f)) return false;
                    near|=CloseTo(p,root.At,4);
                }
                if(!near) return false;
            }
            foreach(var bed in history.reedBeds.Values)
            {
                if(bed.carrier!=-2) continue;
                var relative=new Vector3((float)(e-bed.ReedOriginX),0,(float)(n-bed.ReedOriginZ));
                if(CloseTo(relative,RunnerAt(bed),.8f)) return false;
            }
            return WetBed(ref p,drill,move) && !OverlapsRock(e,n,.25f);
        }

        bool ClearLoadedMargin(double e,double n)
        {
            foreach(var patch in layers[2].patches)
            {
                if(patch.x==int.MinValue || patch.margin==null || patch.margin.Count==0) continue;
                var p=new Vector3((float)(e-patch.x*(double)BedSide),0,(float)(n-patch.z*(double)BedSide));
                if(p.x<-.8f || p.z<-.8f || p.x>BedSide+.8f || p.z>BedSide+.8f) continue;
                foreach(var root in patch.margin)
                    if(CloseTo(p,root.At,.8f)) return false;
            }
            return true;
        }

        static bool Ready(Change bed,bool runner,Vector3 at,float scale,double now) =>
            LifeClock.Season(0,now,out _)==LifeSeason.Hard &&
            (runner?bed.runnerYear:bed.cutYear)<(int)Math.Floor(LifeClock.Year(0,now)) &&
            (!runner || now>=bed.time+RootSeconds) && scale>DepthAt(at,bed)+.05f;

        internal bool AcceptReed(ref Change move,ReedAction action,int peer,CrewFrame? vessel=null,CrewFrame pilot=default)
        {
            if(!AcceptReed(ref move,action,peer,vessel,pilot,Seed(0),BinarySystem.Time,history,move.Margin?null:ReedRoots(out _,out _),game.Drill)) return false;
            if(peer==Gardener && !Harvest(action)) RunnerNotice(move);
            return true;
        }

        internal static bool AcceptReed(ref Change move,ReedAction action,int peer,CrewFrame? vessel,CrewFrame pilot,
            uint terrain,double now,FloraHistory history,IReadOnlyList<Clump> roots,Drilling drill=null)
        {
            if(move.kind!=Change.Reed || !move.Valid() || move.seed!=terrain) return false;
            if(!history.reedBeds.TryGetValue(move.Donor,out var bed))
            {
                if(history.reedBeds.Count>=MaxReeds) return false;
                bed=new Change {kind=Change.Reed,x=move.x,z=move.z,site=move.site,seed=terrain,carrier=-1};
            }
            if(move.revision!=bed.revision) return false;
            Clump root;
            if(move.Margin)
            {
                if(World!=0 || ReliefMap.Revision!=4 || !ReliefMap.Covers(0) ||
                    !SurveyMargin(move.x,move.z,move.site,out root)) return false;
            }
            else
            {
                if(roots==null || move.site>=roots.Count) return false;
                root=roots[move.site];
            }
            bool runner=action==ReedAction.CutRunner || action==ReedAction.Lift && bed.carrier==-2;
            var at=action==ReedAction.Set?RunnerAt(move):runner?RunnerAt(bed):root.At;
            if(vessel is {} ship && !Change.Reaches(ship,pilot,bed.ReedOriginX+at.x,bed.ReedOriginZ+at.z,bed.Margin && pilot.Grounded)) return false;
            switch(action)
            {
                case ReedAction.Lift:
                    if(bed.carrier>=0 || HoldingRunner(history,peer,out _) || Carrying(history,peer)) return false;
                    bed.carrier=peer;
                    break;
                case ReedAction.Set:
                    if(bed.carrier!=peer || !Room(move,root,roots,history,drill)) return false;
                    bed.bedX=move.bedX;
                    bed.bedZ=move.bedZ;
                    bed.time=now;
                    bed.carrier=-2;
                    break;
                case ReedAction.Cut:
                case ReedAction.CutRunner:
                    if(runner && (bed.carrier!=-2 || !WetBed(ref at,drill,bed))) return false;
                    if(!Ready(bed,runner,at,root.Scale,now)) return false;
                    int year=(int)Math.Floor(LifeClock.Year(0,now));
                    if(runner) bed.runnerYear=year;
                    else bed.cutYear=year;
                    break;
                default: return false;
            }
            bed.revision++;
            move=history.reedBeds[bed.Donor]=bed;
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
            bool holding=HoldingRunner(history,Gardener,out move);
            if(holding) hint="Pipereed runner     Find shallow water beside the bed";
            if(ReliefMap.Revision==4 && (!holding || move.Margin))
            {
                foreach(var patch in layers[2].patches)
                {
                    if(patch.x==int.MinValue || patch.margin==null || patch.margin.Count==0) continue;
                    var p=new Vector3((float)(e-patch.x*(double)BedSide),0,(float)(n-patch.z*(double)BedSide));
                    if(p.x<-5 || p.z<-5 || p.x>BedSide+5 || p.z>BedSide+5) continue;
                    foreach(var root in patch.margin)
                    {
                        int slot=MarginSlot(root.At);
                        if(holding && move.Donor!=(patch.x,patch.z,slot)) continue;
                        if(AimClump(p,root,Crown(slot,patch.x,patch.z),holding,ref move,ref action,ref lift,ref hint)) return true;
                    }
                }
                if(holding) return true;
            }
            var mouth=new Vector3((float)(e-ReedEast),0,(float)(n-ReedNorth));
            if(mouth.sqrMagnitude>=40*40 || ReedRoots(out _,out _)==null) return holding;
            for(int i=0;i<reeds.clumps.Count;i++)
            {
                if(holding && move.site!=i) continue;
                if(AimClump(mouth,reeds.clumps[i],Crown(i),holding,ref move,ref action,ref lift,ref hint)) return true;
            }
            return holding;
        }

        static readonly string LiftRunner=$"Pipereed     Hold E   Lift runner   {Expedition.Digging:0.0}s";
        static readonly string LiftRooting=$"Pipereed rooting     Hold E   Lift runner   {Expedition.Digging:0.0}s";

        bool AimClump(Vector3 p,Clump root,Change bed,bool holding,ref Change move,ref ReedAction action,
            ref bool lift,ref string hint)
        {
            if(holding)
            {
                move.bedX=Mathf.RoundToInt(p.x*10);
                move.bedZ=Mathf.RoundToInt(p.z*10);
                var target=RunnerAt(move);
                bool room=Room(move,root,reeds?.clumps,history,game.Drill,this);
                MarkBed(bed.ReedOriginX+target.x,bed.ReedOriginZ+target.z,room?BedMark.Roots:BedMark.Wilts);
                if(room)
                {
                    hint="E   Plant Pipereed runner";
                    action=ReedAction.Set;
                }
                return true;
            }
            bool runner=bed.carrier==-2 && CloseTo(p,RunnerAt(bed),.4f);
            var at=runner?RunnerAt(bed):root.At;
            if(!runner && !CloseTo(p,at,.4f)) return false;
            bool wet=!runner || WetBed(ref at,game.Drill,bed);
            move=bed;
            hint="Pipereed";
            if(runner || bed.carrier==-1)
            {
                lift=true;
                hint=runner && BinarySystem.Time<bed.time+RootSeconds?LiftRooting:LiftRunner;
                MarkBed(bed.ReedOriginX+at.x,bed.ReedOriginZ+at.z,BedMark.Lift);
            }
            if(wet && Ready(bed,runner,at,root.Scale,BinarySystem.Time))
            {
                action=runner?ReedAction.CutRunner:ReedAction.Cut;
                hint="E   Cut dry stalks for compost";
            }
            return true;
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
