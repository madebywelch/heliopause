using System;
using UnityEngine;

namespace Heliopause
{
    // The van is one rounded tube with three rooms in a row, and four engines that
    // reach into them as round housings. Her sections are those of HULL in the drawing.
    sealed class VanWalls : HullWalls
    {
        // The faces of her bulkheads, the edge of the helm's floor, the wall before the reactor.
        const float Skin=.14f, Plug=1.80f, ForwardDoor=1.10f, AftDoor=-1.10f, Edge=3.30f, Tail=-3.78f, Bow=4.25f, Low=.02f;

        // Station, height of the widest place, half width, how far the skin goes up
        // and down from there, and how square it is above and below.
        static readonly float[,] sections={
            {-4.47f,1.02f,.60f,.60f,.60f,2,2},{-4.42f,1.01f,.92f,.87f,.78f,2.4f,2.4f},{-4.20f,.95f,1.36f,1.19f,.97f,3,2.9f},{-3.72f,.86f,1.67f,1.54f,1.05f,3.2f,3.1f},
            {-2.90f,.77f,1.81f,1.68f,1.17f,3.3f,3.2f},{-1.40f,.75f,1.86f,1.79f,1.21f,3.3f,3.3f},{.40f,.75f,1.86f,1.81f,1.21f,3.3f,3.3f},{1.90f,.75f,1.83f,1.73f,1.20f,3.2f,3.2f},
            {2.85f,.75f,1.73f,1.62f,1.16f,2.9f,3},{3.58f,.74f,1.52f,1.29f,1.06f,2.6f,2.8f},{4.08f,.72f,1.20f,.94f,.89f,2.4f,2.5f},{4.34f,.70f,.74f,.55f,.56f,2.2f,2.2f},{4.47f,.69f,.01f,.01f,.01f,2,2}
        };

        readonly struct Section
        {
            internal readonly float Middle,Wide,Up,Down;
            readonly float above,below;
            internal Section(float z)
            {
                int last=sections.GetLength(0)-1, i=0;
                z=Mathf.Clamp(z,sections[0,0],sections[last,0]);
                while(i<last-1 && z>sections[i+1,0]) i++;
                float t=Mathf.InverseLerp(sections[i,0],sections[i+1,0],z);
                float At(int k) => Mathf.Lerp(sections[i,k],sections[i+1,k],t);
                (Middle,Wide,Up,Down,above,below)=(At(1),At(2),At(3),At(4),At(5),At(6));
            }
            // Half the width of the skin at a height, and its height at a distance from the middle.
            internal float Half(float y)
            {
                bool high=y>Middle;
                float n=high ? above : below, t=Mathf.Abs(y-Middle)/(high ? Up : Down);
                return t>=1 ? 0 : Wide*Mathf.Pow(1-Mathf.Pow(t,n),1/n);
            }
            internal float Top(float x) => Middle+Up*Bend(x,above);
            internal float Belly(float x) => Middle-Down*Bend(x,below);
            float Bend(float x,float n) => Mathf.Abs(x)>=Wide ? 0 : Mathf.Pow(1-Mathf.Pow(Mathf.Abs(x)/Wide,n),1/n);
        }

        internal static float Half(float y,float z) => new Section(z).Half(y);
        internal static float Top(float x,float z) => new Section(z).Top(x);
        internal static float Belly(float x,float z) => new Section(z).Belly(x);

        // A vertical line can miss the boxes between a window and the deck.
        // Cover both neighbours of a bilinear sample. Along the bow the drawn
        // spline rounds out beyond the straight stations by another row.
        internal static void FillShell(Vector2[] spans,int width,int length,float scale)
        {
            const int reach=2;
            for(int row=reach;row<length-reach;row++)
            {
                float z=(row+.5f-length*.5f)/scale;
                if(z<sections[0,0] || z>sections[sections.GetLength(0)-1,0]) continue;
                var hull=new Section(z);
                for(int col=0;col<width;col++)
                {
                    float x=Mathf.Max(0,Mathf.Abs(col+.5f-width*.5f)-1)/scale;
                    if(x>=hull.Wide) continue;
                    float low=hull.Belly(x), high=hull.Top(x);
                    for(int j=row-reach;j<=row+reach;j++)
                    {
                        ref var span=ref spans[j*width+col];
                        span.x=Mathf.Min(span.x,low);
                        span.y=Mathf.Max(span.y,high);
                    }
                }
            }
        }

        internal VanWalls():base(-3.7f,3.4f) {}

        internal override bool Outside(Vector3 feet)
        {
            if(feet.y is <-.25f or >2.4f || feet.z is <Tail-.05f or >Edge+.5f) return true;
            // The feet of somebody by the wall stand on the floor, which is narrower than the room.
            return Mathf.Abs(feet.x)>(feet.x>0 && Mathf.Abs(feet.z)<.66f ? Plug : Mathf.Min(1.76f,Half(Mathf.Max(feet.y,.45f),feet.z)));
        }

        internal override Vector3 Inside(Vector3 p,bool hatch)
        {
            if(hatch) return new(1.70f,p.y,p.z);
            float z=Mathf.Clamp(p.z,Tail+.02f,Bow-Skin);
            var here=new Section(z);
            float x=Mathf.Clamp(p.x,-here.Wide+Skin,here.Wide-Skin);
            float y=Mathf.Clamp(p.y,z>Edge ? here.Belly(x)+Skin : Low,here.Top(x)-Skin);
            float half=Mathf.Max(0,here.Half(y)-Skin);
            return new(Mathf.Clamp(x,-half,half),y,z);
        }

        // Behind the last bulkhead are only the reactor and the bell.
        internal override bool Loads(Vector3 p,Vector3 inward) => p.z>Tail-.1f && p.y>-.55f && Vector3.Dot(inward,(Inside(p,false)-p).normalized)>.4f;

        internal override bool Seal(Vector3 point,Vector3 inward,float speed,bool gateShut,out Vector3 seal)
        {
            seal=default;
            if(point.x is <1.65f or >2.2f || inward.x>-.65f || speed*-inward.x<16) return false;
            seal=point+inward*((Plug-point.x)/inward.x);
            return Rim(seal.z,seal.y,.65f,2.15f)<.05f;
        }

        internal override bool Stern(Vector3 seal) => false;
        internal override float Clearance(Vector3 p) => Mathf.Min((p-Inside(p,false)).magnitude-.05f,Openings(p));

        // The front glass, the side door, the windows of helm, porch and cabin, the roof
        // window and the wheel arches. Glass, frames and arches hold their shape.
        static readonly Bounds[] frames={
            Box(-1.7f,1.7f,-.45f,2.4f,2.95f,4.5f), Box(1.4f,2,-.1f,2.2f,-.72f,.72f), Box(1.3f,1.95f,1,1.9f,1.4f,2.7f), Box(-1.95f,-1.3f,1,1.9f,1.4f,2.7f),
            Box(-1.95f,-1.4f,1.15f,1.9f,-1.05f,.25f), Box(-1.95f,-1.4f,1.05f,1.7f,-3.35f,-2.13f), Box(-1.15f,-.3f,2.2f,2.6f,-3.35f,-2.1f),
            Box(1.2f,2,-.65f,.75f,1.84f,3.2f), Box(-2,-1.2f,-.65f,.75f,1.84f,3.2f), Box(1.2f,2,-.65f,.75f,-3.71f,-2.35f), Box(-2,-1.2f,-.65f,.75f,-3.71f,-2.35f)
        };

        internal override float Openings(Vector3 p)
        {
            float near=float.PositiveInfinity;
            foreach(var pane in frames) near=Mathf.Min(near,pane.SqrDistance(p));
            return Mathf.Sqrt(near);
        }

        internal override float Axis(float z) => 1;
        internal override bool Ridges => true;
        internal override bool Outer(Vector3 p,Vector3 n) => true;

        internal override Vector3 Behind(Vector3 rest,Vector3 bent)
        {
            if(bent.z<Tail || bent.z>Edge) return bent;
            // Its lining stays a hand before it. Bent skin that came through goes back.
            var room=Inside(bent,false);
            if((room-bent).sqrMagnitude>1e-6f || Openings(rest)<.02f) return bent;
            var here=new Section(bent.z);
            float half=here.Half(bent.y)-Skin+.004f;
            return new(Mathf.Sign(bent.x)*Mathf.Max(Mathf.Abs(bent.x),half),bent.y,bent.z);
        }

        // Flat floor between the wheel housings, without bench, bunk and washroom fittings.
        internal override bool Floor(float x,float z,out float y)
        {
            y=0;
            if(z>ForwardDoor) return z<Edge-.1f && Mathf.Abs(x)<(z>1.75f ? 1.15f : 1.5f);
            if(z>AftDoor) return x is >-1 and <1.55f;
            return z>Tail+.1f && x>-.70f && x<(z>-2.6f ? 1.2f : 1.15f);
        }

        // Side door, helm, cabin and washroom.
        static readonly Bounds[] doors={
            Box(1.6f,1.95f,0,2.15f,-.65f,.65f), Box(-.58f,.38f,0,2.15f,1.08f,1.18f), Box(-.58f,.38f,0,2.15f,-1.18f,-1.08f), Box(.38f,.46f,0,2.15f,-2.25f,-1.35f)
        };
        internal override Bounds[] Doors => doors;

        // The leaf without its rim, which belongs to the gasket.
        internal override bool OnLeaf(Vector3 p) => p.x>1.45f && Mathf.Abs(p.z)<=.60f && p.y is >=.05f and <=2.12f;
        // How far a tear in the leaf can run both ways before it meets the rim, or the frame
        // between the metal and the window.
        internal static float LeafRoom(Vector3 at,Vector3 way)
        {
            const float Rim=.60f, Pane=.43f, Frame=.46f, Low=.05f, Sill=1.02f, Head=1.86f, High=2.12f;
            float left=-Rim,right=Rim,bottom=Low,top=High;
            if(at.y<Sill) top=Sill;
            else if(at.y>Head) bottom=Head;
            else if(Mathf.Abs(at.z)<=Frame) (left,right,bottom,top)=(-Pane,Pane,1.06f,1.82f);
            else if(at.z>0) left=Frame;
            else right=-Frame;
            float Run(float room,float share) => Mathf.Abs(share)<1e-4f ? float.PositiveInfinity : room/Mathf.Abs(share);
            return Mathf.Max(.04f,Mathf.Min(Run(Mathf.Min(at.z-left,right-at.z),way.z),Run(Mathf.Min(at.y-bottom,top-at.y),way.y)));
        }

        // Metres of bare sheet between a place on the leaf and its rim or the frame of its window.
        internal static float LeafFree(Vector3 p)
        {
            float rim=Mathf.Min(.60f-Mathf.Abs(p.z),Mathf.Min(p.y-.05f,2.12f-p.y));
            var pane=new Vector2(Mathf.Max(0,Mathf.Abs(p.z)-.46f),Mathf.Max(0,Mathf.Max(1.02f-p.y,p.y-1.86f)));
            return Mathf.Max(0,Mathf.Min(rim,pane.magnitude));
        }

        internal override Vector3 Middle(bool above) => above ? new(0,2.55f,0) : new(0,-.46f,-.2f);
        internal override Bounds[] Drift => ShipPlan.Load("SwiftPlan").Hull;

        // The lock first.
        internal override Bounds[] Dry => dry;
        static readonly Bounds[] dry={
            Box(-1.68f,1.68f,0,2.36f,-1.08f,1.08f), Box(-1.5f,1.5f,0,2.2f,-3.72f,-1.2f), Box(-1.5f,1.5f,0,2.25f,1.2f,2.9f), Box(-1.15f,1.15f,.1f,1.8f,2.9f,3.8f)
        };
        internal override Bounds[] Roofs => roofs;
        static readonly Bounds[] roofs={ Box(-1.3f,1.3f,2.42f,2.5f,-3.3f,2.6f), Box(-1.1f,1.1f,2,2.1f,2.6f,3.7f) };

        // All of her solids stand round the rooms.
        internal override bool Encloses(string name) => !name.Contains("Leg",StringComparison.Ordinal) && !name.Contains("Engine",StringComparison.Ordinal) &&
            !name.Contains("tair",StringComparison.Ordinal) && !name.Contains("Step",StringComparison.Ordinal) && !name.Contains("seat",StringComparison.Ordinal);

        internal override void Build(Transform ship) => ship.GetComponentInChildren<KestrelModel>(true).Rig.Solidify(ship,default);
    }
}
