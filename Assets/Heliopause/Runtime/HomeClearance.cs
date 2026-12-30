using System;
using UnityEngine;
using Block=Heliopause.HomeField.Block;

namespace Heliopause
{
    internal static class HomeClearance
    {
        // Work relative to the trunk axis. Clip the box to the height of the
        // trunk before projecting it, so a leaning pad keeps its low edge.
        internal static bool Trunk(Block box,Vector2 at,float bottom,float top,float radius)
        {
            var foot=new Vector3(at.x,bottom,at.y);
            var inverse=Quaternion.Inverse(box.Turn);
            var local=inverse*(foot-box.Centre);
            var bounds=new Bounds(Vector3.zero,box.Half*2);
            if(bounds.Contains(local) || bounds.IntersectRay(new Ray(local,inverse*Vector3.up),out float distance)
                && distance<=top-bottom) return true;

            Span<Vector3> corners=stackalloc Vector3[8];
            // Eight corners and at most two intersections per edge.
            Span<Vector2> points=stackalloc Vector2[32];
            int count=0;
            for(int i=0;i<8;i++)
            {
                var h=box.Half;
                var p=box.Centre-foot+box.Turn*new Vector3((i&1)==0?-h.x:h.x,(i&2)==0?-h.y:h.y,(i&4)==0?-h.z:h.z);
                corners[i]=p;
                if(p.y>=0 && p.y<=top-bottom) points[count++]=new(p.x,p.z);
                for(int bit=1;bit<=4;bit*=2)
                {
                    if((i&bit)==0) continue;
                    var q=corners[i-bit];
                    if(q.y==p.y) continue;
                    for(int cap=0;cap<2;cap++)
                    {
                        float t=(cap*(top-bottom)-p.y)/(q.y-p.y);
                        if(t<=0 || t>=1) continue;
                        var cut=p+t*(q-p);
                        points[count++]=new(cut.x,cut.z);
                    }
                }
            }
            // The axis missed. The nearest point lies on a projected edge.
            // All chords stay inside the convex projection, including its rim.
            for(int i=0;i<count;i++)
            {
                var p=points[i];
                if(p.sqrMagnitude<=radius*radius) return true;
                for(int j=0;j<i;j++)
                {
                    var d=points[j]-p;
                    float along=-Vector2.Dot(p,d);
                    if(along>0 && along<d.sqrMagnitude && (p+d*(along/d.sqrMagnitude)).sqrMagnitude<=radius*radius) return true;
                }
            }
            return false;
        }

        // Separating axes for two boxes, including the edge pairs of tilted plates.
        internal static bool Meets(Block a,Block b)
        {
            var gap=b.Centre-a.Centre;
            if(gap.sqrMagnitude>2*(a.Half.sqrMagnitude+b.Half.sqrMagnitude)) return false;
            static float Reach(Block box,Vector3 axis)
            {
                var v=Quaternion.Inverse(box.Turn)*axis;
                return Mathf.Abs(v.x)*box.Half.x+Mathf.Abs(v.y)*box.Half.y+Mathf.Abs(v.z)*box.Half.z;
            }
            bool Apart(Vector3 axis) => Mathf.Abs(Vector3.Dot(gap,axis))>Reach(a,axis)+Reach(b,axis);
            static Vector3 Axis(int i) => i==0?Vector3.right:i==1?Vector3.up:Vector3.forward;
            for(int i=0;i<3;i++)
            {
                var x=a.Turn*Axis(i);
                if(Apart(x) || Apart(b.Turn*Axis(i))) return false;
                for(int j=0;j<3;j++)
                    if(Apart(Vector3.Cross(x,b.Turn*Axis(j)))) return false;
            }
            return true;
        }

        static bool Door(Block box,Vector3 at,Quaternion turn,float depth)
        {
            foreach(var (x,y,w,h) in HomeField.Jambs)
                if(Meets(box,new Block { Centre=at+turn*new Vector3(x,y,0), Turn=turn, Half=new(w,h,depth) })) return true;
            return false;
        }

        internal static bool Solid(IHomeWorld world,HomeSite other,Block box)
        {
            bool Stairs(ushort key,Vector3 top,Vector3 way) =>
                (top-box.Centre).sqrMagnitude<Mathf.Pow(11+box.Half.magnitude,2) &&
                HomeField.Flight(world,other,top,way,out int n,out float rise,out float going) && n>0 &&
                Meets(box,HomeField.StairBlock(key,top,way,n,rise,going));

            foreach(var part in other.Parts.Values)
            {
                var at=HomeShape.Centre(part.Key);
                if(part.Kind==HomeKind.Steps)
                {
                    if(Stairs(part.Key,at,Quaternion.Euler(0,HomeShape.Yaw(part),0)*Vector3.back)) return true;
                    continue;
                }
                var block=HomeField.Bounds(part.Key,part.Kind);
                if(HomeShape.Doorway(part.Kind))
                {
                    for(int side=0;side<2;side++)
                        if(!(HomeShape.Beside(part.Key,side,out var cell) && other.Parts.ContainsKey(cell)) &&
                            Stairs(part.Key,at,block.Turn*(side==0?Vector3.forward:Vector3.back))) return true;
                    if(part.Is(HomePart.Open))
                    {
                        if(!part.Framed && Door(box,at,block.Turn,block.Half.z)) return true;
                        continue;
                    }
                }
                if((!part.Framed || HomeShape.Level(part.Kind)) && Meets(box,block)) return true;
            }
            foreach(var f in other.Fittings.Values)
            {
                if(HomeField.Solids(f,out var block) && Meets(box,block)) return true;
                if(f.Kind==HomeKind.SolarArray && Meets(box,HomeField.ArrayBase(f))) return true;
                if(f.Kind==HomeKind.Pad && other.Pads.TryGetValue(f.Id,out var pad))
                {
                    var turn=pad.Pose(f);
                    for(int i=0;i<PadWork.Plates;i++)
                        if(pad.Has(i) && Meets(box,new Block { Turn=turn, Centre=pad.Place(f,i)-turn*Vector3.up*(PadWork.Thick/2),
                            Half=new(PadWork.Plate/2,PadWork.Thick/2,PadWork.Plate/2) })) return true;
                }
                if(f.Kind!=HomeKind.Greenhouse) continue;
                other.DrayDeck(f,out var origin,out var rotation);
                foreach(var face in Greenhouse.Faces)
                {
                    if(f.State==Greenhouse.Frame && face.kind!=HomeKind.Deck) continue;
                    var at=origin+rotation*face.at;
                    var turn=rotation*face.turn;
                    if(face.kind==HomeKind.Door && f.State==Greenhouse.Open)
                    {
                        if(Door(box,at,turn,.055f)) return true;
                    }
                    else if(Meets(box,HomeField.GreenhouseBlock(f.Id,face.kind,at,turn))) return true;
                }
            }
            return false;
        }
    }
}
