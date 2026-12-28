using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // A push has no private inventory. While the blade is travelling both
    // patches still belong to the ground. A reload can measure them again.
    internal sealed class BladePush
    {
        internal const float Reach=.78f;
        readonly int world, records, changes;
        readonly double3 high,low,along;
        readonly bool varyWidth;
        readonly Dictionary<float,GroundChange> cuts=new(), fills=new();
        GroundChange wish, cut, fill;
        int probe;
        internal bool Done {get;private set;}
        internal float Volume {get;private set;}
        // One measure may already be on the worker. Discard its answer
        // without queuing another when the robot changes jobs.
        bool cancelled;
        internal void Cancel() => cancelled=true;
        internal bool Fresh => !cancelled && world==OceanWorld.World && !GroundLog.Guest && records==GroundLog.Order.Count &&
            changes==(GroundLedger.Current?.changes??0) && (GroundLedger.Current?.live.Count??0)==0;

        internal BladePush(HomeSite site,Vector3 top,Vector3 bottom,bool varyWidth)
        {
            this.varyWidth=varyWidth;
            world=site.Anchor.World;
            records=GroundLog.Order.Count;
            changes=GroundLedger.Current?.changes??0;
            double3 Point(Vector3 p)
            {
                site.Plan(p,out var x,out var z);
                return new double3(x,p.y,z);
            }
            high=Point(top);
            low=Point(bottom);
            along=math.normalizesafe(new double3(low.x-high.x,0,low.z-high.z));
            Probe();
        }

        // One shallow bite, at most 20 L of firm soil (30 kg), or its
        // equivalent in loose spoil. A flat blade leaves an open notch.
        // The 10 cm samples return whole litres. Try a few widths and
        // heights, accepting only an exact match after soil expansion.
        void Probe()
        {
            if(!Fresh || probe>=80) { Done=true; return; }
            int i=probe/2;
            bool digging=probe++%2==0;
            // Within one centimetre of tolerance a full bite at either
            // corner can make the next bed steep. Keep the first ten widths
            // inside the run. Leave another 10 cm for the 7 cm pile to spread.
            if(varyWidth && high.y-low.y<=PadWork.Uneven+.01f && i<10)
            {
                float width=.20f+i*.01f;
                wish=digging
                    ? new GroundChange(GroundKind.Dig,GroundForm.Passage,high+along*width-new double3(0,.04,0),
                        default,width,0,0,world)
                    : new GroundChange(GroundKind.Fill,GroundForm.Pad,low-along*(width+.10)+new double3(0,.07,0),
                        default,width,.20f,0,world);
            }
            else if(digging)
                wish=new GroundChange(GroundKind.Dig,GroundForm.Passage,high-new double3(0,.07+.01*(i/10),0),
                    default,.18f+i%10*.01f,0,0,world);
            // For a linked strip or an edge vary the fill
            // width in centimetres too, keeping the same budget of 40 fills.
            else if(varyWidth)
                wish=new GroundChange(GroundKind.Fill,GroundForm.Pad,low+new double3(0,.10+.04*(i/20),0),
                    default,.20f+.01f*(i%10),i/10%2==0?.2f:.1f,0,world);
            else
                wish=new GroundChange(GroundKind.Fill,GroundForm.Pad,low+new double3(0,.05+.01*(i%10),0),
                    default,.24f+.04f*(i/20),i/10%2==0?.2f:.1f,0,world);
            GroundJudge.Measure(world,wish,Measured);
        }

        void Measured(GroundJudge.Yield got)
        {
            if(got.refusal!=null || !Fresh) { Done=true; return; }
            bool digging=wish.Kind==GroundKind.Dig;
            float loose=0;
            if(digging) GroundTool.Bank(ref loose,got);
            else loose=got.poured;
            if(loose is >.005f and <=.02501f && got.rock==0 && (got.ore==0 || GroundJudge.Dusty(got)))
            {
                (digging?cuts:fills)[loose]=wish;
                if(cuts.TryGetValue(loose,out cut) && fills.TryGetValue(loose,out fill))
                {
                    Volume=loose;
                    Done=true;
                    return;
                }
            }
            Probe();
        }

        internal bool Commit(uint time)
        {
            if(!Done || Volume<=0 || !Fresh || !GroundJudge.Idle || records>GroundLog.Limit-2 ||
                GroundJudge.Veto?.Invoke(world,cut)!=null || GroundJudge.Veto?.Invoke(world,fill)!=null) return false;
            var a=new GroundChange(cut,time);
            var b=new GroundChange(fill,time);
            return GroundLog.Transfer(world,a,b);
        }
    }

    internal sealed partial class HomeField
    {
        // The host runs this inside Robots, after Watchful has put all pilots
        // and wheels in this home's frame. A sleeping site has no safe sweep.
        bool BladeClear(View v,RobotCrew crew,int i,in HomeFitting spot)
        {
            if(!v.Awake || !v.Root || v.Site.Anchor.World!=OceanWorld.World) return false;
            if(!ClearBed(v,crew,i,spot)) return false;
            byte far=v.Site.Pads[spot.Id].Partner;
            return far==0 || ClearBed(v,crew,i,v.Site.Fittings[far]);
        }

        bool ClearBed(View v,RobotCrew crew,int i,in HomeFitting spot)
        {
            var center=spot.Position;
            var box=new Vector2(center.x,center.z);
            float yaw=spot.Yaw*HomeFitting.Turn;
            bool edge=spot.State==PadWork.Edge;
            var half=PadWork.BladeSweep(spot.State);
            foreach(var p in people)
                if(Abs(p.y-center.y)<2.5f && RobotWay.Off(new(p.x,p.z),box,yaw,half)<.5f) return false;
            foreach(var (p,turn,size,_) in wheels)
                if(Abs(p.y-center.y)<2.5f && HomeShape.Crossed(new(p.x,p.z),turn,size,box,yaw,half)) return false;
            // A hull overhang may have no collider within blade height.
            float reach=edge?2.7f:1.8f;
            for(int corner=0;corner<4;corner++)
            {
                var p=center+spot.Rotation*new Vector3(corner<2?-1.8f:1.8f,0,corner%2==0?-reach:reach);
                if(NearShip(v.Root.TransformPoint(p),yaw)) return false;
            }
            int n=Physics.OverlapBoxNonAlloc(v.Root.TransformPoint(center+Vector3.up*.5f),new Vector3(half.x,1,half.y),
                hits,v.Root.rotation*spot.Rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(n==hits.Length) return false;
            for(int j=0;j<n;j++)
            {
                var other=hits[j];
                if(GroundBed.Terrain(other) || other.transform==game.transform) continue;
                if(Robotic(other,out var there,out var unit) && there==v && unit==(crew.Id,i)) continue;
                return false;
            }
            return true;
        }

        // Keep an edge order to direct, supported runs. The general router
        // assumes that both ends are open and can send a blocked robot ahead
        // to ask for help. Do not send it out carrying soil on that basis.
        bool EdgeRun(View v,ushort charger,Vector2 from,Vector2 to)
        {
            int steps=Max(1,CeilToInt(Vector2.Distance(from,to)/.35f));
            float last=0;
            for(int i=0;i<=steps;i++)
            {
                var p=Vector2.Lerp(from,to,(float)i/steps);
                if(!Passes(v,p,charger,out float level) || i!=0 && Abs(level-last)>.15f ||
                    NearShip(v.Root.TransformPoint(new Vector3(p.x,level,p.y)),0)) return false;
                last=level;
            }
            return true;
        }

        static HomeRefusal Bed(HomeSite site,IHomeWorld world,HomeFitting spot,out Vector3 bottom,out Vector3 top)
        {
            byte far=site.Pads[spot.Id].Partner;
            var other=far==0?default:site.Fittings[far];
            return HomeLedger.MeasureBed(site,world,far!=0,ref spot,ref other,out bottom,out top);
        }

        static Vector2 PlanPoint(Vector3 p) => new(p.x,p.z);

        static bool GroundReady => GroundJudge.Idle && !GroundLog.Guest &&
            (GroundLedger.Current is not { } ground || ground.live.Count==0 && ground.news.Count==0 && ground.dirty.Count==0);

        void Stage(HomeSite site,RobotCrew crew,in HomeFitting spot,PadWork pad,byte pass)
        {
            Ledger.Graded(site,spot,pad,pass);
            // A parked pair can now take the other strip. Starting to pave
            // this one would permanently occupy the shared safety margin.
            if(pass==0 && site.PendingBlade(spot)) crew.Pad=0;
            crew.Revision++;
            Touch();
        }

        // Only a parked pair can accept a new pass. Nothing is unloaded
        // until the ordinary level, water and clearance checks pass.
        void Grade(View v,RobotCrew crew,in HomeFitting charger,int i,in HomeFitting spot,PadWork pad,float dt)
        {
            var u=crew.Units[i];
            if(!crew.Idle || crew.Left<2.6f || (u.Since-=dt)>0 || !GroundReady) return;
            u.Since=.6f;
            if(!BladeClear(v,crew,i,spot)) return;
            var site=v.Site;
            var no=Bed(site,this,spot,out var bottom,out var top);
            if(no==HomeRefusal.None)
            {
                var near=PadWork.Level(site,spot,top.y);
                if(Paves(site,spot,near)!=HomeRefusal.None) return;
                if(pad.Partner!=0)
                {
                    var other=site.Fittings[pad.Partner];
                    var far=PadWork.Level(site,other,top.y);
                    if(Paves(site,other,far)!=HomeRefusal.None) return;
                    site.Pads[pad.Partner].Lift=far.Lift;
                }
                pad.Lift=near.Lift;
                Stage(site,crew,spot,pad,0);
                return;
            }
            if(pad.Pass>=PadWork.ByHand || u.Charge<RobotUnit.Ready) return;
            if(no!=HomeRefusal.Steep || !PadWork.CanPush(spot,bottom,top) || GroundLog.Order.Count>GroundLog.Limit-2)
            {
                Stage(site,crew,spot,pad,PadWork.ByHand);
                return;
            }
            var high=PlanPoint(top);
            var low=PlanPoint(bottom);
            var off=(low-high).normalized*BladePush.Reach;
            var gate=RobotPlan.Bay(charger,i,RobotPlan.Front);
            bool edge=spot.State==PadWork.Edge;
            if(edge && (!EdgeRun(v,crew.Id,gate,high-off) || !EdgeRun(v,crew.Id,high-off,low-off) ||
                !EdgeRun(v,crew.Id,low-off,gate)))
            {
                Stage(site,crew,spot,pad,PadWork.ByHand);
                return;
            }
            var way=edge?new[]{gate,high-off}:Route(v,crew.Id,crew.At[i],gate,high-off);
            if(way.Length>=RobotWay.Most) { Stage(site,crew,spot,pad,PadWork.ByHand); return; }
            System.Array.Resize(ref way,way.Length+1);
            way[^1]=low-off;
            u.Begin(RobotTask.Blade);
            (u.From,u.FromYaw,u.Way,u.Charging,u.Held)=(crew.At[i]-u.Slip,crew.Yaw[i],way,false,false);
            u.Push=new BladePush(site,top,bottom,pad.Partner!=0 || pad.Shape==PadWork.Edge);
            crew.Left=0;
            crew.Revision++;
        }

        bool SameRun(View v,RobotUnit u,in HomeFitting spot,PadWork pad,out Vector3 bottom,out Vector3 top)
        {
            bottom=top=default;
            var from=u.Way[^2];
            var to=u.Way[^1];
            var off=(to-from).normalized*BladePush.Reach;
            return pad.Grading && u.Charge>RobotUnit.Low && u.Slip.sqrMagnitude<.01f &&
                Bed(v.Site,this,spot,out bottom,out top)==HomeRefusal.Steep &&
                PadWork.CanPush(spot,bottom,top) && (PlanPoint(top)-from-off).sqrMagnitude<.001f &&
                (PlanPoint(bottom)-to-off).sqrMagnitude<.001f;
        }

        // Return to charge if somebody has moved the ground, if the work
        // was cancelled or the original route no longer meets both marks.
        void Spread(View v,RobotCrew crew,in HomeFitting charger,int i,in HomeFitting spot,PadWork pad)
        {
            var u=crew.Units[i];
            if(!GroundReady || !v.Awake) return;
            if(BladeClear(v,crew,i,spot) && SameRun(v,u,spot,pad,out var bottom,out var top))
            {
                // The route and battery survive a save. A quote never does.
                if(u.Push==null) { u.Push=new BladePush(v.Site,top,bottom,pad.Partner!=0 || pad.Shape==PadWork.Edge); return; }
                if(!u.Push.Done) return;
                if(u.Push.Fresh)
                {
                    bool clear=spot.State!=PadWork.Edge || EdgeRun(v,crew.Id,u.Way[^1],RobotPlan.Bay(charger,i,RobotPlan.Front));
                    Stage(v.Site,crew,spot,pad,clear && u.Push.Commit(GroundTool.Clock(game))?(byte)(pad.Pass+1):PadWork.ByHand);
                }
            }
            Send(v,crew,charger,i,RobotTask.Home,crew.At[i]-u.Slip,crew.Yaw[i],spot,pad);
        }
    }
}
