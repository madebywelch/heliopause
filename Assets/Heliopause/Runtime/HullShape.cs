using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The outside of the ship as a drifting suit and its line meet it. The same
    // surveyed sections that strike terrain, plus what an open door swings out.
    // Pure geometry in deck metres, so a crew mate's ship can use it too.
    internal sealed class HullShape
    {
        internal readonly struct Solid
        {
            internal readonly Vector3 Center, Half;
            internal readonly float Size;
            internal readonly Quaternion Turn;
            // Nearly every section lies square to the deck, and a line asks often.
            readonly bool square;

            internal Solid(Vector3 center,Vector3 half,Quaternion turn)
            {
                square=turn==Quaternion.identity;
                Center=center;
                Half=half;
                Size=half.magnitude;
                Turn=turn;
            }

            internal Vector3 Local(Vector3 p) => square ? p-Center : Quaternion.Inverse(Turn)*(p-Center);

            // Which way out of this part of the hull, and how far. Negative inside.
            internal float Distance(Vector3 p,out Vector3 normal)
            {
                var at=Local(p);
                var side=new Vector3(at.x<0?-1:1,at.y<0?-1:1,at.z<0?-1:1);
                var over=Vector3.Scale(at,side)-Half;
                var beyond=Vector3.Max(over,Vector3.zero);
                float far=beyond.magnitude;
                if(far>1e-5f)
                {
                    normal=Vector3.Scale(beyond/far,side);
                    if(!square) normal=Turn*normal;
                    return far;
                }
                int axis=over.x>over.y ? over.x>over.z?0:2 : over.y>over.z?1:2;
                var face=Vector3.zero;
                face[axis]=side[axis];
                normal=Turn*face;
                return over[axis];
            }
        }

        readonly List<Solid> solids=new();
        int fixedParts;
        ShipType fitted;
        float gate=-1, stair=-1;

        void Add(Bounds b)
        {
            // The clearance strips are flat. Nothing can lean on them.
            if(b.extents.x>0 && b.extents.y>.03f && b.extents.z>0) solids.Add(new(b.center,b.extents,Quaternion.identity));
        }

        void Add(Vector3 low,Vector3 high) => solids.Add(new((low+high)*.5f,(high-low)*.5f,Quaternion.identity));

        // Doors move while someone watches from outside. Their parts follow at
        // the end of the list and the hull before them is only built once.
        internal void Fit(ShipType ship,float gateProgress,float steps)
        {
            if(fitted!=ship)
            {
                solids.Clear();
                fitted=ship;
                gate=stair=-1;
                if(ship.Plan!=null) foreach(var b in ship.Walls.Drift) Add(b);
                else
                {
                    foreach(var b in ship.Form.Hull)
                        // The stern ring is a doorway. Its frame is added below.
                        if(!ship.Stern || b.center.z>-16.9f) Add(b);
                    foreach(var b in ship.Form.Fairings) Add(b);
                    foreach(var b in KestrelWalk.Flanks()) Add(b);
                    // The thick jambs of the boarding recess, which hold the rail.
                    Add(new(2.75f,-1.22f,-3.19f),new(4.35f,2.18f,-2.90f));
                    Add(new(2.75f,-1.22f,-5.30f),new(4.35f,2.18f,-5.01f));
                }
                if(ship.Stern)
                {
                    const float aft=-17.60f, fore=-16.97f;
                    Add(new(-2.65f,-.48f,aft),new(-1.95f,3.44f,fore));
                    Add(new(1.95f,-.48f,aft),new(2.65f,3.44f,fore));
                    Add(new(-1.95f,2.62f,aft),new(1.95f,3.49f,fore));
                    Add(new(-1.95f,-.48f,aft),new(1.95f,.02f,fore));
                }
                fixedParts=solids.Count;
            }
            if(gate==gateProgress && stair==steps) return;
            gate=gateProgress;
            stair=steps;
            solids.RemoveRange(fixedParts,solids.Count-fixedParts);
            if(ship.Plan!=null)
            {
                if(stair==1) Add(Foot(ship));
                if(!ship.Ramped) return;
                // The two leaves of the hauler as one that grows while it swings.
                // Only the line and a glove meet it here. Lowered, it is thick below,
                // or whoever comes home under it would hang in the corner by the hinge.
                float thick=Mathf.Lerp(.12f,1.1f,gate);
                float run=Mathf.Lerp(2.83f,5.8f,Mathf.SmoothStep(0,1,gate*2-1));
                var fall=Quaternion.Euler(-102*Mathf.SmoothStep(0,1,gate),0,0);
                solids.Add(new(ship.Aft.Sill+fall*new Vector3(0,run*.5f,-thick),new(1.96f,run*.5f,thick),fall));
                return;
            }
            if(ship.Stern)
            {
                CargoRamp.TipAt(gate,0,out var tilt,out float run);
                solids.Add(new(CargoRamp.Hinge+tilt*new Vector3(0,run*.5f,-.18f),new(1.9f,run*.5f,.17f),tilt));
                if(gate==0) Add(new(-1.93f,1.6f,-17.90f),new(1.93f,2.65f,-17.60f));
                else Add(new(-1.93f,2.62f,-18.47f),new(1.93f,2.84f,-17.60f));
            }
            if(stair==1) solids.Add(BoardingSteps.Flight);
        }

        // The lower treads of the stair that every hull with a plan lets down. Its
        // upper ones would catch the line where it comes out of the door.
        static Bounds Foot(ShipType ship)
        {
            var stair=ShipPlan.Load(ship.Plan).stair;
            float side=Mathf.Sign(stair.foot.x);
            Vector3 outer=stair.foot+new Vector3(.06f*side,0,-.45f), inner=Vector3.Lerp(stair.foot,stair.top,.55f);
            var box=new Bounds(outer,Vector3.zero);
            box.Encapsulate(new Vector3(inner.x,Mathf.Lerp(stair.foot.y,stair.top.y,.73f),outer.z+.9f));
            return box;
        }

        // Push a ball out of everything it overlaps. False when it was clear.
        internal bool Clear(ref Vector3 p,float radius,out Vector3 normal)
        {
            normal=Vector3.zero;
            // Sections overlap, so leaving one can enter its neighbour.
            for(int pass=0;pass<4;pass++)
            {
                float deepest=0;
                Vector3 way=default;
                foreach(var part in solids)
                {
                    // Most of the ship is nowhere near any one point of the line.
                    if((p-part.Center).sqrMagnitude>(part.Size+radius)*(part.Size+radius)) continue;
                    float gap=part.Distance(p,out var n)-radius;
                    if(gap>=deepest) continue;
                    deepest=gap;
                    way=n;
                }
                if(deepest>-1e-4f) break;
                p-=way*deepest;
                normal+=way*-deepest;
            }
            if(normal==Vector3.zero) return false;
            normal.Normalize();
            return true;
        }

        // The closest skin a glove could reach.
        internal float Nearest(Vector3 p,out Vector3 normal)
        {
            float best=float.PositiveInfinity;
            normal=Vector3.up;
            foreach(var part in solids)
            {
                float gap=part.Distance(p,out var n);
                if(gap>=best) continue;
                best=gap;
                normal=n;
            }
            return best;
        }

        // The first part a straight stretch meets, how far along it, and by which
        // faces it goes in and out.
        int First(Vector3 from,Vector3 to,float radius,out float first,out int enter,out int leave,out Vector3 origin,out Vector3 step)
        {
            first=1;
            int part=-1;
            enter=leave=0;
            origin=step=default;
            for(int i=0;i<solids.Count;i++)
            {
                var s=solids[i];
                var a=s.Local(from);
                var d=s.Local(to)-a;
                float near=0,far=1;
                int into=-1,out_=-1;
                bool miss=false;
                for(int k=0;k<3 && !miss;k++)
                {
                    float reach=s.Half[k]+radius;
                    if(Mathf.Abs(d[k])<1e-7f) { miss=Mathf.Abs(a[k])>=reach; continue; }
                    float t0=(-Mathf.Sign(d[k])*reach-a[k])/d[k], t1=(Mathf.Sign(d[k])*reach-a[k])/d[k];
                    if(t0>near) { near=t0; into=k; }
                    if(t1<far) { far=t1; out_=k; }
                    miss=near>=far;
                }
                // Starting inside is contact, not a crossing. The ball test owns that.
                if(miss || into<0 || near>=first) continue;
                first=near;
                part=i;
                enter=into;
                leave=out_;
                origin=a+d*((near+far)*.5f);
                step=d;
            }
            return part;
        }

        // The face a ball on its way would strike, and how far along it is.
        internal bool Meets(Vector3 from,Vector3 to,float radius,out float along,out Vector3 normal)
        {
            normal=default;
            int part=First(from,to,radius,out along,out int enter,out _,out _,out var step);
            if(part<0) return false;
            normal[enter]=-Mathf.Sign(step[enter]);
            normal=solids[part].Turn*normal;
            return true;
        }

        // A straight stretch of line against the hull. Reports the first part it
        // meets and the edge it would have to bend over to get past.
        internal bool Crosses(Vector3 from,Vector3 to,float radius,out Vector3 edge,out Vector3 outward)
        {
            edge=outward=default;
            int part=First(from,to,radius,out _,out int enter,out int leave,out var origin,out var step);
            if(part<0) return false;
            var solid=solids[part];
            var local=origin;
            var way=Vector3.zero;
            way[enter]=-Mathf.Sign(step[enter]);
            local[enter]=way[enter]*solid.Half[enter];
            // Straight through two opposite faces, or ending within: go round
            // by whichever other side is closer.
            if(leave<0 || leave==enter)
            {
                int p=(enter+1)%3,q=(enter+2)%3;
                leave=solid.Half[p]-Mathf.Abs(origin[p])<solid.Half[q]-Mathf.Abs(origin[q]) ? p : q;
                way[leave]=origin[leave]<0?-1:1;
            }
            else way[leave]=Mathf.Sign(step[leave]);
            local[leave]=way[leave]*solid.Half[leave];
            outward=solid.Turn*way.normalized;
            edge=solid.Center+solid.Turn*local;
            return true;
        }
    }

    public sealed partial class BoardingSteps
    {
        // Unfolded in orbit the treads lie level with the deck, over nothing.
        internal static HullShape.Solid Flight => new(Landing+Tilt(Grade)*new Vector3(1.8985f,-.11f,0),
            new(1.9f,.11f,.93f),Tilt(Grade));
    }
}
