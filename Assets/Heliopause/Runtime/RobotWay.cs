using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The way of a robot over open ground, round whatever stands there. The one
    // who runs the home looks for it once and tells the others its few corners.
    internal sealed class RobotWay
    {
        internal const int Most=14;          // Corners of one way.
        const float Step=.5f, Margin=9;
        const int Limit=5200;                // Places looked at before it gives up.
        internal const float Passing=1.9f;   // Two turning bodies, each .95 by 1.52 m.
        internal const float Wide=.62f;      // Half of what it keeps clear to each side.

        internal delegate bool Free(Vector2 at);

        readonly Dictionary<long,(float cost,long from,bool done)> seen=new();
        readonly Dictionary<long,bool> known=new();
        readonly SortedSet<(float rank,long key)> open=new();

        static long Key(int x,int z) => (long)x<<32^(uint)z;
        static (int x,int z) Place(long key) => ((int)(key>>32),(int)key);

        // The stands may touch a fixed fitting. That allowance at either end
        // must never make a route through another robot look free.
        internal bool Find(Vector2 from,Vector2 to,Free free,List<Vector2> way,Vector2? beside=null,bool strict=false) =>
            Search(from,to,free,way,beside,strict,false);

        bool Search(Vector2 from,Vector2 to,Free free,List<Vector2> way,Vector2? beside,bool strict,bool edges)
        {
            way.Clear();
            seen.Clear();
            known.Clear();
            open.Clear();
            // Cover the gap between samples on a tangent and the rounding
            // of corners to centimetres in a saved or transmitted route.
            const float room=Passing+.05f;
            Free openCell=p=>
            {
                if(beside is Vector2 peer && (p-peer).sqrMagnitude<room*room) return false;
                return !strict && ((p-from).sqrMagnitude<.8f*.8f || (p-to).sqrMagnitude<.8f*.8f) || free(p);
            };
            // The first step can lead away from an already close partner.
            // Good checks the far end before this midpoint is considered.
            bool Edge(Vector2 a,Vector2 b) => beside is Vector2 peer && a==from &&
                (a-peer).sqrMagnitude<room*room && Vector2.Dot(b-a,a-peer)>=0 || openCell((a+b)*.5f);
            if(!openCell(to)) return false;
            if(Clear(from,to,openCell)) { way.Add(to); return true; }
            Vector2 low=Vector2.Min(from,to)-Vector2.one*Margin, high=Vector2.Max(from,to)+Vector2.one*Margin;
            (int x,int z) Cell(Vector2 p) => (RoundToInt((p.x-from.x)/Step),RoundToInt((p.y-from.y)/Step));
            Vector2 At((int x,int z) c) => from+new Vector2(c.x,c.z)*Step;
            var goal=Cell(to);
            long start=Key(0,0), end=Key(goal.x,goal.z), best=0;
            bool Good(long key)
            {
                if(known.TryGetValue(key,out bool good)) return good;
                good=openCell(At(Place(key)));
                return known[key]=good;
            }
            float Left(long key) => (At(Place(key))-to).magnitude;
            seen[start]=(0,start,false);
            open.Add((Left(start),start));
            for(int n=0;n<Limit && open.Count>0;n++)
            {
                var first=open.Min;
                open.Remove(first);
                long here=first.key;
                var (cost,back,_)=seen[here];
                seen[here]=(cost,back,true);
                if(here==end) { best=here; break; }
                var (x,z)=Place(here);
                for(int i=0;i<8;i++)
                {
                    int dx=i is 0 or 1 or 7?1:i is 3 or 4 or 5?-1:0, dz=i is 1 or 2 or 3?1:i is 5 or 6 or 7?-1:0;
                    long next=Key(x+dx,z+dz);
                    var p=At((x+dx,z+dz));
                    if(p.x<low.x || p.y<low.y || p.x>high.x || p.y>high.y || !Good(next)) continue;
                    if(dx!=0 && dz!=0 && (!Good(Key(x+dx,z)) || !Good(Key(x,z+dz)))) continue;
                    float sum=cost+Step*(dx!=0 && dz!=0?1.41421f:1);
                    bool found=seen.TryGetValue(next,out var had);
                    if(found && (had.done || had.cost<=sum)) continue;
                    if(edges && !Edge(At((x,z)),p)) continue;
                    if(found) open.Remove((had.cost+Left(next),next));
                    seen[next]=(sum,here,false);
                    open.Add((sum+Left(next),next));
                }
            }
            if(best==0 && end!=start) return false;
            var points=new List<Vector2> { to };
            for(long key=end;key!=start;key=seen[key].from) points.Add(At(Place(key)));
            points.Add(from);
            points.Reverse();
            // Straight on as far as nothing stands in between.
            for(int i=0;i<points.Count-1;)
            {
                int j=points.Count-1;
                while(j>i+1 && !Clear(points[i],points[j],openCell)) j--;
                // Two clear grid points can straddle a blocked corner. Only
                // then pay to check the midpoint of every candidate edge.
                if(j==i+1 && j<points.Count-1 && !Edge(points[i],points[j]))
                    return !edges && Search(from,to,free,way,beside,strict,true);
                way.Add(points[j]);
                i=j;
            }
            return way.Count<=Most;
        }

        static bool Clear(Vector2 a,Vector2 b,Free free)
        {
            int n=Max(1,CeilToInt((b-a).magnitude/(Step*.8f)));
            for(int i=0;i<=n;i++)
            {
                var p=Vector2.Lerp(a,b,i/(float)n);
                if(!free(p)) return false;
            }
            return true;
        }

        // In a single lane neither route may be open until one pulls into
        // a recess. Check the whole move there, then the way out after the
        // other passes. The ordinary brake still guards the way back out.
        internal bool PullOver(Vector2 from,Vector2 to,Vector2 beside,Vector2 course,Free free,List<Vector2> way)
        {
            var side=new Vector2(course.y,-course.x)*(Passing+.25f);
            for(int sign=1;sign>=-1;sign-=2)
            {
                // Aim into the recess, clear of the corner on which it turns.
                var stop=from+side*sign+course*Step;
                if(Gap(beside,from,stop)<Passing || !Clear(from,stop,free)) continue;
                if(!Find(stop,to,free,way) || way.Count>=Most) continue;
                way.Insert(0,stop);
                return true;
            }
            return false;
        }

        // Metres from a point to a stretch.
        internal static float Gap(Vector2 p,Vector2 a,Vector2 b)
        {
            var way=b-a;
            float t=way.sqrMagnitude<1e-6f?0:Clamp01(Vector2.Dot(p-a,way)/way.sqrMagnitude);
            return (a+way*t-p).magnitude;
        }
        internal static bool ClearYard(HomeSite site,Vector2 at,ushort charger,float y)
        {
            foreach(var crew in site.Crews.Values)
            {
                if(crew.Id!=charger)
                    foreach(var there in crew.At) if((at-there).sqrMagnitude<2*2) return false;
                if(!site.Pads.TryGetValue(crew.Pad,out var pad) || pad.Full || !site.Fittings.TryGetValue(crew.Pad,out var f)) continue;
                if(pad.Grading && crew.Id==charger) continue;
                if(pad.Partner!=0 && site.Fittings.TryGetValue(pad.Partner,out var far) &&
                    RobotWay.Off(at,new Vector2(far.Position.x,far.Position.z),far.Yaw*HomeFitting.Turn,Vector2.one*PadWork.Half)<.8f) return false;
                var p=pad.In(f,at);
                // An unstaffed outline has no stacks to avoid. Keep away from
                // active lanes, but leave the crew a route to its own stands.
                var halfSize=PadWork.Span(f.State);
                if(Abs(p.x)<halfSize.x+.8f && Abs(p.y)<halfSize.y+.8f) return false;
                if(crew.Id!=charger && RobotPlan.InLane(p)) return false;
                for(int half=0;half<2;half++)
                    if(pad.Pile[half]>0 && RobotWay.Off(p,RobotPlan.Stack(half),0,Vector2.one*.75f)<RobotWay.Wide) return false;
            }
            foreach(var f in site.Fittings.Values)
            {
                if(f.Mount!=HomeMount.Ground || f.Kind==HomeKind.Pad) continue;
                var bulk=f.Kind==HomeKind.Charger?new Vector2(1.2f,1):f.Kind==HomeKind.Solar?new Vector2(.4f,.4f):new Vector2(HomeShape.Bulk(f.Kind).x,HomeShape.Bulk(f.Kind).z);
                if(RobotWay.Off(at,new Vector2(f.Position.x,f.Position.z),f.Yaw*HomeFitting.Turn,bulk)<RobotWay.Wide) return false;
            }
            foreach(var part in site.Parts.Values)
            {
                if(HomeShape.Slot(part.Key)!=HomeShape.Floor) continue;
                var c=HomeShape.Centre(part.Key);
                if(c.y-y<1.6f && RobotWay.Off(at,new Vector2(c.x,c.z),0,Vector2.one*1.5f)<RobotWay.Wide) return false;
            }
            return true;
        }

        // From a point to the edge of a turned square, less than zero inside.
        internal static float Off(Vector2 p,Vector2 middle,float yaw,Vector2 half)
        {
            var q=PadWork.Turned(p-middle,-yaw);
            var d=new Vector2(Abs(q.x)-half.x,Abs(q.y)-half.y);
            return Vector2.Max(d,Vector2.zero).magnitude+Min(0,Max(d.x,d.y));
        }
    }

    // What the ground of a home has in a robot's way.
    internal sealed partial class HomeField
    {
        readonly RobotWay ways=new();
        readonly List<Vector2> turns=new();
        readonly Collider[] around=new Collider[16];

        // Something solid from knee height up, within reach of the sides of a robot. Pilots and
        // robots move, so they are waited for and nobody plans round them.
        internal bool Solidly(View v,Vector3 local,float yaw,Vector3 half,bool moving,out Collider what,ushort floor=0,(ushort charger,int robot)? driver=null)
        {
            what=null;
            if(!v.Awake || !v.Root) return false;
            int count=Physics.OverlapBoxNonAlloc(v.Root.TransformPoint(local+Vector3.up*(.30f+half.y)),half,around,v.Root.rotation*Quaternion.Euler(0,yaw,0),
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var other=around[i];
                if(GroundBed.Terrain(other) || other.transform==game.transform) continue;
                // Traffic handles the tracks. A reaching arm can enter the lane
                // while its tracks are still a safe distance to the side.
                if(Robotic(other,out var yard,out var unit) && (driver==null || yard==null ||
                    yard==v && unit==driver.Value || yard.Yard.Solid[unit.charger][unit.robot]==other)) continue;
                if(floor!=0 && v.Yard?.Of(other)==floor) continue;
                if(!moving && other.attachedRigidbody && !other.attachedRigidbody.isKinematic) continue;
                what=other;
                return true;
            }
            return false;
        }

        // Whether a robot could stand here on its way. Works without a picture of the place too.
        bool Passes(View v,Vector2 at,ushort charger) => Passes(v,at,charger,out _);
        bool Passes(View v,Vector2 at,ushort charger,out float y)
        {
            var site=v.Site;
            if(!Under(site,new Vector3(at.x,0,at.y),out y) || y+site.Anchor.Level<.2f) return false;
            if(!RobotWay.ClearYard(site,at,charger,y)) return false;
            if(!v.Awake) return true;
            site.Plan(new Vector3(at.x,0,at.y),out double e,out double n);
            return !OceanWorld.OverlapsRock(e,n,.5f) && !Solidly(v,new Vector3(at.x,y,at.y),0,new Vector3(RobotWay.Wide,.45f,RobotWay.Wide),false,out _);
        }

        // Corners from here to there. Straight on if nothing better is found, since it stops
        // before whatever is in the way and calls for help.
        internal Vector2[] Route(View v,ushort charger,Vector2 from,Vector2? through,Vector2 to)
        {
            var way=new List<Vector2>();
            if(through is Vector2 gate) { way.Add(gate); from=gate; }
            if(ways.Find(from,to,at=>Passes(v,at,charger),turns)) way.AddRange(turns);
            else way.Add(to);
            if(way.Count>RobotWay.Most) way.RemoveRange(1,way.Count-RobotWay.Most);
            return way.ToArray();
        }

        internal static Block PadClearance(in HomeFitting spot,PadWork pad)
        {
            var half=PadWork.Span(spot.State);
            return new Block { Centre=spot.Position+Vector3.up*(pad.Lift*.001f+.62f), Turn=pad.Pose(spot),
                Half=new Vector3(half.x-.05f,.45f,half.y-.05f) };
        }

        // Room for a pad: nothing solid over it, no rock in it and no hull or leg of a ship.
        public HomeRefusal Paves(HomeSite site,in HomeFitting spot,PadWork pad)
        {
            if(site.Anchor.World!=OceanWorld.World) return HomeRefusal.None;
            Locate(site,out var at,out var facing);
            for(int i=0;i<9;i++)
            {
                site.Plan(PadWork.Probe(spot,i),out double e,out double n);
                if(OceanWorld.OverlapsRock(e,n,1.3f)) return HomeRefusal.Rock;
            }
            var volume=PadClearance(spot,pad);
            int count=Physics.OverlapBoxNonAlloc(at+facing*volume.Centre,volume.Half,hits,facing*volume.Turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var other=hits[i];
                if(other.transform==game.transform || GroundBed.Terrain(other) || Robotic(other,out _,out _)) continue;
                if(other.TryGetComponent<FloraTrunk>(out _)) return HomeRefusal.Tree;
                if(other.name=="Fractured basalt") return HomeRefusal.Rock;
                if(other.transform.IsChildOf(game.weather.transform)) return HomeRefusal.Ship;
                if(root && other.transform.IsChildOf(root)) return HomeRefusal.PadHome;
                return HomeRefusal.PadBlocked;
            }
            return HomeRefusal.None;
        }
    }
}
