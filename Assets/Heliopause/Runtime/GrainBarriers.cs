using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Sweep in the local coordinates of each structure. Cache the walking solids
    // until the mesh changes. Moving leaves are a separate, short list.
    sealed class GrainBarriers : System.IDisposable
    {
        internal struct Node
        {
            internal float3 low, high, centre, half;
            internal quaternion inverse;
            internal int skip;
        }

        internal struct Group
        {
            internal int first,end;
            internal float3 origin, low, high;
            internal quaternion inverse;
            internal bool ship;
        }

        internal struct Field
        {
            [ReadOnly] internal NativeArray<Group> groups;
            [ReadOnly] internal NativeArray<Node> nodes;

            // Segment against the three pairs of slabs. A parallel segment
            // inside a slab imposes no limit, including on the face itself.
            static bool Cuts(float3 p,float3 d,float3 half)
            {
                var parallel=math.abs(d)<1e-7f;
                var r=math.rcp(math.select(d,new float3(1),parallel));
                var a=(-half-p)*r;
                var b=(half-p)*r;
                var enter=math.select(math.min(a,b),new float3(0),parallel);
                var exit=math.select(math.max(a,b),new float3(1),parallel);
                return !math.any(parallel & (math.abs(p)>half)) && math.cmax(enter)<=math.cmin(exit)
                    && math.cmax(enter)<=1 && math.cmin(exit)>=0;
            }

            internal bool Stops(float3 a,float3 b,float3 priorShip)
            {
                for(int g=0;g<groups.Length;g++)
                {
                    var group=groups[g];
                    var from=group.ship?priorShip:a;
                    if(math.any((math.min(from,b)>group.high)|(math.max(from,b)<group.low))) continue;
                    var p=math.rotate(group.inverse,from-group.origin);
                    var q=math.rotate(group.inverse,b-group.origin);
                    var low=math.min(p,q);
                    var high=math.max(p,q);
                    for(int i=group.first;i<group.end;)
                    {
                        var node=nodes[i];
                        if(math.any((low>node.high)|(high<node.low))) { i=node.skip; continue; }
                        i++;
                        if(node.skip!=i) continue;
                        if(Cuts(math.rotate(node.inverse,p-node.centre),math.rotate(node.inverse,q-p),node.half)) return true;
                    }
                }
                return false;
            }
        }

        NativeList<Node> nodes;
        NativeList<Group> groups;
        readonly List<Node> parts=new();
        readonly List<Mesh> shells=new();
        readonly List<ShipPlan.Solid> moving=new();
        ShipRig ship;
        int fixedCount;
        internal Field Current => new() { groups=groups.AsArray(),nodes=nodes.AsArray() };

        static Node Box(Vector3 centre,Quaternion turn,Vector3 half)
        {
            // Overlap the seams between adjacent panels by a few millimetres.
            float3 h=(float3)half+.004f;
            var m=new float3x3((quaternion)turn);
            var extent=math.abs(m.c0)*h.x+math.abs(m.c1)*h.y+math.abs(m.c2)*h.z;
            return new Node { centre=centre,half=h,inverse=Quaternion.Inverse(turn),
                low=(float3)centre-extent,high=(float3)centre+extent };
        }

        // Depth first, with a jump over each whole branch on a miss.
        void Tree(int first,int count)
        {
            int index=nodes.Length;
            var node=parts[first];
            if(count==1) { node.skip=index+1; nodes.Add(node); return; }
            for(int k=first+1;k<first+count;k++)
            {
                node.low=math.min(node.low,parts[k].low);
                node.high=math.max(node.high,parts[k].high);
            }
            var span=node.high-node.low;
            int axis=span.x>span.y ? span.x>span.z?0:2 : span.y>span.z?1:2;
            parts.Sort(first,count,axes[axis]);
            nodes.Add(default);
            Tree(first,count/2);
            Tree(first+count/2,count-count/2);
            node.skip=nodes.Length;
            nodes[index]=node;
        }

        static readonly IComparer<Node>[] axes={
            Comparer<Node>.Create((a,b)=>a.centre.x.CompareTo(b.centre.x)),
            Comparer<Node>.Create((a,b)=>a.centre.y.CompareTo(b.centre.y)),
            Comparer<Node>.Create((a,b)=>a.centre.z.CompareTo(b.centre.z))
        };

        void Build(ShipRig rig,IReadOnlyList<HomeField.View> near)
        {
            ship=rig;
            moving.Clear();
            nodes.Clear();
            shells.Clear();
            parts.Clear();
            if(ship!=null)
                foreach(var s in ship.Plan.colliders)
                {
                    if(s.shape!="box" || s.use=="guard" || !ShipType.Swift.Walls.Encloses(s.name)) continue;
                    if(!string.IsNullOrEmpty(s.body)) moving.Add(s);
                    else parts.Add(Box(s.center,s.rotation,s.size*.5f));
                }
            if(parts.Count>0) Tree(0,parts.Count);
            for(int i=0;i<near.Count;i++)
            {
                var v=near[i];
                shells.Add(v.Awake && v.Shell?v.Shell.sharedMesh:null);
                if(!shells[i]) continue;
                parts.Clear();
                foreach(var block in v.Standing) parts.Add(Box(block.Centre,block.Turn,block.Half));
                if(parts.Count>0) Tree(0,parts.Count);
            }
            fixedCount=nodes.Length;
        }

        internal void Refresh(Expedition game)
        {
            if(!nodes.IsCreated)
            {
                nodes=new(2048,Allocator.Persistent);
                groups=new(8,Allocator.Persistent);
            }
            var rig=game.Hull==ShipType.Swift && game.Model?game.Model.Rig:null;
            var near=game.Home.Near;
            bool changed=rig!=ship || shells.Count!=near.Count;
            for(int i=0;!changed && i<near.Count;i++)
                changed=!ReferenceEquals(shells[i],near[i].Awake && near[i].Shell?near[i].Shell.sharedMesh:null);
            if(changed) Build(rig,near);
            nodes.ResizeUninitialized(fixedCount);
            groups.Clear();
            int first=0;
            void GroupAt(Transform root,bool hull)
            {
                var node=nodes[first];
                var box=Box(root.TransformPoint((node.low+node.high)*.5f),root.rotation,(node.high-node.low)*.5f);
                groups.Add(new Group { first=first,end=node.skip,origin=root.position,inverse=Quaternion.Inverse(root.rotation),
                    ship=hull,low=box.low,high=box.high });
                first=node.skip;
            }
            if(ship!=null) GroupAt(ship.Root,true);
            for(int i=0;i<near.Count;i++)
                if(shells[i] && near[i].Standing.Count>0) GroupAt(near[i].Root,false);

            foreach(var s in moving)
            {
                var at=ship.Body(s.body);
                Add(Box(at.TransformPoint(s.center),at.rotation*s.rotation,s.size*.5f));
            }
            Finish(true);
            for(int i=0;i<near.Count;i++)
                if(shells[i]) foreach(var d in near[i].Doors)
                    foreach(var leaf in d.Leaves)
                        if(leaf && leaf.enabled) Add(Box(leaf.transform.TransformPoint(leaf.center),leaf.transform.rotation,leaf.size*.5f));
            Finish(false);

            void Add(Node n) { n.skip=nodes.Length+1; nodes.Add(n); }
            void Finish(bool hull)
            {
                if(first==nodes.Length) return;
                var low=nodes[first].low;
                var high=nodes[first].high;
                for(int j=first+1;j<nodes.Length;j++)
                {
                    low=math.min(low,nodes[j].low);
                    high=math.max(high,nodes[j].high);
                }
                groups.Add(new Group { first=first,end=nodes.Length,inverse=quaternion.identity,ship=hull,low=low,high=high });
                first=nodes.Length;
            }
        }

        public void Dispose()
        {
            if(nodes.IsCreated) nodes.Dispose();
            if(groups.IsCreated) groups.Dispose();
        }
    }
}
