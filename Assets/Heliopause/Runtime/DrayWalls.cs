using System;
using UnityEngine;

namespace Heliopause
{
    // The hold and the works lock share one straight tube. Steps climb from it
    // into the crew cell and the cab, which hang on springs ahead of it. The
    // frame, the engines and the clamps carry no air.
    sealed class DrayWalls : HullWalls
    {
        // The crew door's seal, the ramp's, and where the tube ends in front.
        const float Plug=-2.51f, Gate=-8.54f, Nose=7.65f;
        // The cargo rain liner must meet the ramp hinge in DrayPlan.
        const float SillZ=-8.64f;
        const float Side=2.2f, Ceiling=2.8f, Raised=1.4f, Overhead=3.55f;

        internal DrayWalls():base(-8,12.5f) {}

        // Half the width of the crew's deck. The cab narrows round its windows.
        static float Beam(float z) => z<12.95f ? 1.3f : Mathf.Lerp(1.46f,.86f,Mathf.InverseLerp(14.9f,16.2f,z));
        // The aisle over the steps, up to the deck they lead to.
        static float Tread(float z) => Mathf.Lerp(0,Raised,Mathf.InverseLerp(Nose,9.61f,z));

        internal override bool Outside(Vector3 feet)
        {
            float x=feet.x, y=feet.y, z=feet.z;
            if(z<SillZ || z>16.2f) return true;
            if(z>Nose) return y<Tread(z)-.3f || y>Overhead+.06f || Mathf.Abs(x)>Beam(z);
            if(y<-.22f || y>Ceiling+.06f || x>Side+.1f) return true;
            // The doorway is as deep as the wall. Its plug seals the outer face.
            return x<(z is >5.92f and <7.08f && y<2.13f ? Plug : -Side-.1f);
        }

        internal override Vector3 Inside(Vector3 p,bool hatch)
        {
            if(hatch) return p.z<-8 ? new(p.x,p.y,-8.4f) : new(-Side,p.y,p.z);
            if(p.z<Nose+.25f)
                return new(Mathf.Clamp(p.x,-Side,Side),Mathf.Clamp(p.y,.02f,Ceiling),Mathf.Clamp(p.z,-8.4f,Nose));
            float z=Mathf.Min(p.z,16.1f), beam=Beam(z);
            return new(Mathf.Clamp(p.x,-beam,beam),Mathf.Clamp(p.y,Tread(z)+.02f,Overhead),z);
        }

        internal override bool Loads(Vector3 p,Vector3 inward)
        {
            // Only the skin over a room. Most of this ship is outside of it.
            bool tube=p.z is >-8.75f and <8.05f && Mathf.Abs(p.x)<2.8f && p.y is >-.45f and <3.3f;
            bool cell=p.z is >7.9f and <16.8f && Mathf.Abs(p.x)<1.95f && p.y is >.85f and <4.1f;
            return (tube || cell) && Vector3.Dot(inward,(Inside(p,false)-p).normalized)>.4f;
        }

        internal override bool Seal(Vector3 point,Vector3 inward,float speed,bool gateShut,out Vector3 seal)
        {
            seal=default;
            if(point.x is >-2.95f and <-2.4f && inward.x>.65f && speed*inward.x>=16)
            {
                seal=point+inward*((Plug-point.x)/inward.x);
                return Rim(seal.z-6.5f,seal.y,.58f,2.13f)<.05f;
            }
            if(!gateShut || point.z is >-8.4f or <-9 || inward.z<.65f || speed*inward.z<16) return false;
            seal=point+inward*((Gate-point.z)/inward.z);
            return Rim(seal.x,seal.y,1.96f,2.83f)<.05f;
        }

        internal override bool Stern(Vector3 seal) => seal.z<-8;

        // Whether an eye is in one of the rooms.
        internal static bool Behind(Vector3 eye)
        {
            foreach(var room in linings) if(room.Contains(eye)) return true;
            return new Bounds(new(0,2.3f,15.5f),new(2.4f,2.2f,2)).Contains(eye);
        }

        // The backs of the linings of hold, lock, cell and cab. The hold's sheet
        // stands a hand's breadth behind its plates, long before the room begins.
        static readonly Bounds[] linings={
            Box(-2.4f,2.4f,-.08f,3.1f,-8.4f,4.6f), Box(-2.31f,2.31f,-.08f,3.1f,4.6f,Nose),
            Box(-1.41f,1.41f,1.3f,3.57f,Nose,12.95f), Box(-1.62f,1.62f,1.3f,3.57f,12.95f,14.9f)
        };

        internal override float Clearance(Vector3 p)
        {
            float free=(p-Inside(p,false)).magnitude-.08f;
            foreach(var lining in linings) free=Mathf.Min(free,Mathf.Sqrt(lining.SqrDistance(p)));
            return Mathf.Min(free,Openings(p));
        }

        // Crew door, ramp and the panes of the cab, starboard and middle. Glass
        // and seals hold their shape, and the metal runs out into them.
        static readonly Bounds[] frames={
            Box(-.84f,.84f,1.04f,1.83f,15.38f,16.65f), Box(-.83f,.83f,1.94f,3.36f,15.97f,16.67f),
            Box(.95f,1.58f,1.07f,1.80f,14.93f,16.42f), Box(.91f,1.62f,1.95f,3.36f,15.15f,16.55f),
            Box(1.59f,1.68f,2.02f,3.34f,13.82f,15.41f), Box(1.44f,1.48f,2.43f,3.12f,11.54f,12.37f),
            Box(1.44f,1.47f,2.49f,3.03f,10.27f,10.81f)
        };
        static readonly Bounds hatch=Box(-2.8f,-2.4f,-.12f,2.45f,5.8f,7.2f), ramp=Box(-2.05f,2.05f,-.3f,3,-9,-8.45f);

        internal override float Openings(Vector3 p)
        {
            float near=Mathf.Min(hatch.SqrDistance(p),ramp.SqrDistance(p));
            var side=new Vector3(Mathf.Abs(p.x),p.y,p.z);
            if(p.z>9.5f) foreach(var pane in frames) near=Mathf.Min(near,pane.SqrDistance(side));
            return Mathf.Sqrt(near);
        }

        // The cell and the cab stand higher than the tube behind them.
        internal override float Axis(float z) => Mathf.Lerp(.9f,2.45f,Mathf.InverseLerp(Nose-.6f,Nose+.6f,z));
        internal override bool Ridges => true;

        // The armour of the cab has an inner sheet. Torn with the plate opposite to
        // it, it would curl down through the ceiling.
        internal override bool Outer(Vector3 p,Vector3 n)
        {
            var beside=p-Inside(p,false);
            return beside.sqrMagnitude>4e-4f && Vector3.Dot(n,beside.normalized)>-.3f;
        }

        // The sheets of a wall stop one behind the other, in the order they were built.
        // On one plane their primed backs and painted fronts would show through each other.
        internal override Vector3 Behind(Vector3 rest,Vector3 bent)
        {
            foreach(var lining in linings)
            {
                var room=lining;
                room.Expand(.04f);
                // Window frames and the wall between lock and cell stand in it.
                if(room.Contains(rest))
                {
                    if(room.Contains(bent)) return rest;
                    continue;
                }
                float away=Mathf.Max(Mathf.Max(room.min.x-rest.x,rest.x-room.max.x),Mathf.Max(room.min.y-rest.y,rest.y-room.max.y));
                float stop=away>0 ? Mathf.Min(away,.004f+.25f*away) : .004f;
                room.Expand(new Vector3(2*stop,2*stop,0));
                if(!room.Contains(bent)) continue;
                Vector3 low=bent-room.min, high=room.max-bent;
                float side=Mathf.Min(low.x,high.x), flat=Mathf.Min(low.y,high.y);
                if(side<flat) bent.x=low.x<high.x ? room.min.x : room.max.x;
                else bent.y=low.y<high.y ? room.min.y : room.max.y;
            }
            return bent;
        }

        internal override bool Floor(float x,float z,out float y)
        {
            y=z<Nose ? 0 : Raised;
            return z<Nose ? z>-8.3f && Mathf.Abs(x)<Side : z is >9.65f and <15.2f && Mathf.Abs(x)<Beam(z);
        }

        // Hold, cell and toilet, the steps between the cupboards, and the way out.
        static readonly Bounds[] doors={ Box(-.66f,.66f,0,2.2f,4.5f,4.72f), Box(-.52f,.64f,0,2.5f,7.6f,7.95f), Box(-.56f,-.47f,1.4f,3.42f,10.36f,11.2f), Box(-.45f,.58f,0,1.45f,7.65f,9.55f) };
        internal override Bounds[] Doors => doors;

        // The outside as a drifting suit and its line meet it. Struts, clamps and
        // arms are filled in, or the line would catch in every gap between them.
        // Both places the line hooks on must lie outside of all of it.
        internal override Bounds[] Drift => outline;
        static readonly Bounds[] outline={
            Box(-2.55f,2.55f,-.39f,3.53f,-8.4f,7.95f), Box(-2.46f,2.46f,3.4f,5.9f,-12.8f,7.7f), Box(-5.55f,5.55f,2.65f,5.1f,-5,9.1f),
            Box(-3.38f,3.38f,4.7f,6.13f,7.7f,9.11f), Box(-3,3,3.05f,5.45f,-12.8f,-8.4f), Box(-6.54f,-2.9f,2.05f,5.45f,-12.6f,-5), Box(2.9f,6.54f,2.05f,5.45f,-12.6f,-5),
            Box(-6.2f,-3.2f,2.3f,5.25f,-16.75f,-12.6f), Box(3.2f,6.2f,2.3f,5.25f,-16.75f,-12.6f),
            Box(-2,2,-.27f,4.2f,7.9f,15.9f), Box(-1.93f,1.93f,3.45f,4.2f,12.7f,16.5f), Box(-1.25f,1.25f,.6f,3.5f,15.4f,16.8f), Box(-2.2f,2.2f,-.3f,.7f,15.9f,17.2f),
            Box(-5.47f,-4.62f,1.24f,3.4f,7.68f,8.7f), Box(4.62f,5.47f,1.24f,3.4f,7.68f,8.7f), Box(-5.24f,-4.9f,2.21f,3.4f,6.2f,7.7f), Box(4.9f,5.24f,2.21f,3.4f,6.2f,7.7f),
            Box(-4.07f,-2.5f,2.12f,3.4f,7.42f,8.91f), Box(2.5f,4.07f,2.12f,3.4f,7.42f,8.91f), Box(-5.38f,-4.06f,1.45f,2.1f,-7.81f,-6.49f), Box(4.06f,5.38f,1.45f,2.1f,-7.81f,-6.49f),
            Box(-5.9f,-5.07f,1,2.1f,-11.8f,-10.77f), Box(5.07f,5.9f,1,2.1f,-11.8f,-10.77f), Box(-5.1f,-2.1f,1.27f,3.47f,-11.8f,-8.4f), Box(2.1f,5.1f,1.27f,3.47f,-11.8f,-8.4f),
            // Beside the ramp there is room for a line under the braces, but none for
            // a suit. A cheek on either side leads both in from behind.
            Box(-3.2f,-2.1f,-1.7f,3.47f,-11.8f,-8.4f), Box(2.1f,3.2f,-1.7f,3.47f,-11.8f,-8.4f),
            // The ring round the ramp.
            Box(-2.85f,-2.03f,-.32f,3.25f,-8.95f,-8.4f), Box(2.03f,2.85f,-.32f,3.25f,-8.95f,-8.4f), Box(-2.85f,2.85f,2.9f,3.25f,-8.95f,-8.4f), Box(-2.85f,2.85f,-.32f,-.1f,-8.95f,-8.4f)
        };

        // The sloping pan under the steps, or one could crawl in between the treads.
        static readonly Bounds[] Pan={
            Box(-1.3f,1.3f,-.15f,.24f,7.93f,8.25f), Box(-1.3f,1.3f,.05f,.44f,8.25f,8.55f), Box(-1.3f,1.3f,.25f,.64f,8.55f,8.85f),
            Box(-1.3f,1.3f,.45f,.84f,8.85f,9.1f), Box(-1.3f,1.3f,.65f,1.04f,9.1f,9.4f), Box(-1.3f,1.3f,.85f,1.24f,9.4f,9.75f),
            // And the crevice on either side of it, below the cupboards.
            Box(-1.3f,-.5f,-.2f,1.04f,7.93f,9.7f), Box(.63f,1.3f,-.2f,1.04f,7.93f,9.7f)
        };

        // The drawn top, solid under boots. Printed by Tools/Blender/dray/tops.py
        // from the model. Low enough to stand on, and clear of the rooms below.
        internal override ReadOnlySpan<Bounds> Plates => plates??=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Concat(Tops,Pan));
        static Bounds[] plates;
        internal static readonly Bounds[] Tops={
            Box(-2,1.5f,3.47f,5.45f,-4.5f,6.5f), Box(-1.25f,1.25f,3.62f,3.95f,8.75f,14.5f), Box(-5.75f,-3.5f,2.05f,5.42f,-10.75f,-6.5f), Box(3.5f,5.75f,2.05f,5.42f,-10.5f,-6.5f),
            Box(1.5f,2,3.47f,5.23f,-8,8.75f), Box(-1.25f,1.25f,3.47f,5.45f,-5.75f,-4.5f), Box(-1.5f,1.5f,3.62f,3.8f,15.25f,16.25f), Box(-2.25f,-1.25f,2.89f,3.34f,-8.75f,-5.75f),
            Box(-1,1,3.47f,4.96f,-11.5f,-10), Box(-2,1.5f,3.62f,5.29f,7.75f,8.5f), Box(-1,1,3.47f,4.61f,-13.25f,-12), Box(-.5f,1,2.85f,3.24f,-7.5f,-6),
            Box(2,3,2.85f,3.21f,-8.75f,-6.5f), Box(-1.25f,-1,3.47f,5.26f,-13.25f,-5.75f), Box(1,1.25f,3.47f,5.26f,-13.25f,-5.75f), Box(-5.25f,-3.5f,3.2f,4.69f,7.75f,8.75f),
            Box(-3,-2.25f,2.85f,3.21f,-8.75f,-6.5f), Box(-2.25f,-1,4.8f,5.25f,6.5f,7.75f), Box(4,5.25f,3.94f,4.39f,-5.75f,-4.5f), Box(-5.25f,-4,3.94f,4.39f,-5.75f,-4.5f),
            Box(2,2.5f,2.85f,3.2f,4.75f,7.75f), Box(-1,1,3.62f,4.03f,14.5f,15.25f), Box(-1,1,3.47f,4.91f,-9.75f,-9), Box(-1,.75f,2.85f,3.22f,-8.5f,-7.75f),
            Box(2.25f,3.5f,3.2f,4.97f,7.75f,8.75f), Box(3.5f,4.75f,3.2f,4.69f,7.75f,8.75f), Box(-3.5f,-2.25f,3.2f,4.97f,7.75f,8.75f), Box(-3.25f,-3,2.05f,4.74f,-10.75f,-6),
            Box(3,3.25f,2.05f,4.74f,-10.75f,-6), Box(4.25f,5.75f,2.05f,4.34f,-12.5f,-11.75f), Box(-5.75f,-4.25f,2.05f,4.34f,-12.5f,-11.75f), Box(-3.5f,-3.25f,2.05f,4.99f,-10.75f,-6.25f),
            Box(5.75f,6,2.05f,5.18f,-10.75f,-6.25f), Box(3.25f,3.5f,2.05f,4.99f,-10.75f,-6.25f), Box(-6,-5.75f,2.05f,5.18f,-10.75f,-6.25f), Box(6,6.25f,2.05f,4.93f,-10.75f,-6.25f),
            Box(-6.25f,-6,2.05f,4.93f,-10.75f,-6.25f), Box(6.25f,6.5f,2.05f,4.68f,-10.75f,-6.5f), Box(-6.5f,-6.25f,2.05f,4.68f,-10.75f,-6.5f), Box(2,2.5f,2.85f,3.2f,1.25f,3.25f),
            Box(-2.5f,-2,2.85f,3.2f,1.25f,3.25f), Box(-5.5f,-4.5f,2.05f,4.84f,-11.75f,-10.75f), Box(-3.25f,-1.25f,4.18f,4.63f,-12.5f,-12), Box(4.25f,6.25f,2.05f,4.74f,-11.75f,-11.25f),
            Box(-1,1,3.47f,5.06f,-9,-8.5f), Box(1.25f,3.25f,4.18f,4.63f,-12.5f,-12), Box(4.75f,5,3.83f,4.28f,1,4.75f), Box(3.25f,4.5f,3.85f,4.3f,2.5f,3.25f),
            Box(-4.5f,-3.25f,3.85f,4.3f,2.5f,3.25f), Box(-5,-4.75f,3.83f,4.28f,1.25f,4.75f), Box(-3.75f,-2,4.25f,4.7f,-5,-4.5f), Box(2,3.75f,4.25f,4.7f,-5,-4.5f),
            Box(-2.5f,-2,2.85f,3.2f,4.75f,6.5f), Box(4.75f,5,3.83f,4.28f,-4.5f,-1.25f), Box(-5,-4.75f,3.83f,4.28f,-4.5f,-1.25f), Box(-1.75f,-1.5f,3.2f,3.65f,12.75f,16),
            Box(1.5f,1.75f,3.2f,3.65f,12.75f,16), Box(3.25f,3.5f,3.85f,4.3f,-4.5f,-1.5f), Box(-3.5f,-3.25f,3.85f,4.3f,-4.5f,-1.5f), Box(2,2.25f,3.03f,3.48f,-4.5f,-1.5f),
            Box(2.25f,2.5f,2.85f,3.02f,-4.5f,-1.5f), Box(-2.5f,-2.25f,2.85f,3.02f,-4.5f,-1.5f), Box(-2.25f,-2,3.03f,3.48f,-4.5f,-1.5f), Box(-6.25f,-5.75f,2.05f,4.69f,-12.25f,-10.75f),
            Box(-3.25f,-2.25f,2.85f,3.02f,3.75f,4.5f), Box(2.25f,3,2.85f,3.02f,3.5f,4.5f), Box(4,5.5f,2.05f,5.32f,-6.5f,-6), Box(-5.5f,-4,2.05f,5.32f,-6.5f,-6),
            Box(-1.25f,1.25f,3.62f,5.61f,8.5f,8.75f), Box(1.25f,1.5f,3.47f,5.05f,-8,-5.5f), Box(1,1.5f,3.62f,5.25f,6.5f,7.75f), Box(-1,-.5f,3.19f,3.64f,-7,-5.75f),
            Box(2.25f,2.5f,2.85f,3.02f,-1.25f,1), Box(-2.5f,-2.25f,2.85f,3.02f,-1.25f,1), Box(1.25f,1.5f,3.62f,3.82f,13,15.25f), Box(-1.5f,-1.25f,3.62f,3.82f,13,15.25f),
            Box(2.25f,3,3.04f,3.49f,-5.75f,-5), Box(1.25f,2,2.85f,3.21f,-8.75f,-8), Box(3.5f,5.75f,2.05f,5.42f,-10.75f,-10.5f), Box(-3,-2.25f,3.04f,3.49f,-5.75f,-5),
            Box(-1,1,3.47f,4.64f,6.5f,6.75f), Box(2,3,4.27f,4.72f,-6.5f,-6), Box(3.5f,4.5f,3.08f,3.53f,-3,-2.5f), Box(-4.5f,-3.5f,3.08f,3.53f,-3,-2.5f),
            Box(4.75f,5.75f,3.2f,4.47f,8.25f,8.75f), Box(-2,-1.5f,4.47f,4.92f,-5.5f,-4.5f), Box(3.5f,4,2.05f,4.47f,-11.75f,-10.75f), Box(-4,-3.5f,2.05f,4.47f,-11.75f,-10.75f),
            Box(4.5f,5.5f,2.05f,4.78f,-11.25f,-10.75f), Box(-1,1,3.47f,4.96f,-13.5f,-13.25f), Box(-1,1,3.47f,5.18f,-10,-9.75f), Box(-1,1,3.47f,4.97f,-12,-11.75f),
            Box(-1,1,3.47f,5.18f,-11.75f,-11.5f), Box(2,3.75f,4.26f,4.71f,1,1.25f), Box(-4.5f,-2.75f,4.14f,4.59f,1,1.25f), Box(2,3.75f,4.26f,4.71f,-1.5f,-1.25f),
            Box(-4.5f,-2.75f,4.14f,4.59f,-1.5f,-1.25f), Box(3,4.75f,4.1f,4.55f,4.5f,4.75f), Box(-3.75f,-2,4.26f,4.71f,4.5f,4.75f), Box(2,2.25f,2.92f,3.37f,-.75f,1),
            Box(-2.25f,-2,2.92f,3.37f,-.75f,1), Box(2.5f,3,2.57f,3.02f,-4.5f,-3.75f), Box(-3,-2.5f,2.57f,3.02f,-4.5f,-3.75f), Box(-4.5f,-3,3.1f,3.55f,8.75f,9),
            Box(3,4.5f,3.1f,3.55f,8.75f,9), Box(4.75f,5.5f,3.2f,4.71f,7.75f,8.25f), Box(5.5f,6.25f,2.05f,4.53f,-11.25f,-10.75f), Box(-1,-.5f,2.85f,3.24f,-7.75f,-7),
            Box(-3,-2.25f,4.27f,4.72f,-6.5f,-6), Box(4,5.5f,2.05f,4.87f,-6,-5.75f), Box(-5.5f,-4,2.05f,4.87f,-6,-5.75f), Box(3.5f,4.75f,3.08f,3.53f,4.25f,4.5f),
            Box(3.25f,3.5f,3.74f,4.19f,1.25f,2.5f), Box(3.5f,4.75f,3.08f,3.53f,1.25f,1.5f), Box(-3.5f,-3.25f,3.74f,4.19f,1.25f,2.5f), Box(-4.75f,-3.5f,3.08f,3.53f,1.25f,1.5f),
            Box(-4.75f,-3.5f,3.08f,3.53f,4.25f,4.5f), Box(2,2.25f,2.92f,3.37f,3.25f,4.5f), Box(3.25f,3.5f,3.74f,4.19f,3.25f,4.5f), Box(-3.5f,-3.25f,3.74f,4.19f,3.25f,4.5f),
            Box(3.5f,4.75f,3.88f,4.33f,-3.25f,-3), Box(3.5f,4.75f,3.07f,3.52f,-3.5f,-3.25f), Box(-4.75f,-3.5f,3.88f,4.33f,-3.25f,-3), Box(-4.75f,-3.5f,3.07f,3.52f,-3.5f,-3.25f),
            Box(-3.75f,-2.5f,3.01f,3.46f,7.5f,7.75f), Box(-2.25f,-2,2.92f,3.37f,3.25f,4.5f), Box(-.25f,1,2.85f,3.24f,-6,-5.75f), Box(3.75f,4.75f,3.99f,4.44f,1,1.25f),
            Box(-5.5f,-4.5f,3.87f,4.32f,1,1.25f), Box(3.75f,4.75f,3.99f,4.44f,-1.5f,-1.25f), Box(2,3,4.26f,4.71f,4.5f,4.75f), Box(-4.75f,-3.75f,3.99f,4.44f,4.5f,4.75f),
            Box(2,2.25f,4.31f,4.76f,-6,-5), Box(1.25f,1.5f,3.47f,5.44f,-5.5f,-4.5f), Box(4.25f,5.25f,3.86f,4.31f,-12.75f,-12.5f), Box(5.75f,6.25f,2.05f,4.81f,-12.5f,-12),
            Box(-5.25f,-4.25f,3.86f,4.31f,-12.75f,-12.5f), Box(3.75f,4.75f,3.08f,3.53f,2.25f,2.5f), Box(-4.75f,-3.75f,3.08f,3.53f,2.25f,2.5f), Box(-5.75f,-5.25f,3.2f,4.44f,8.25f,8.75f),
            Box(2,2.25f,3.45f,5.04f,7.75f,8.75f), Box(2.75f,3.75f,3.01f,3.46f,7.5f,7.75f), Box(-2.25f,-2,3.45f,5.04f,7.75f,8.75f), Box(-5.75f,-5.5f,2.05f,4.53f,-11.75f,-10.75f),
            Box(-1.5f,-1.25f,3.47f,5.44f,-5.5f,-4.5f), Box(.75f,1,3.19f,3.64f,-8.5f,-7.5f), Box(2.5f,3.5f,3.04f,3.49f,-6,-5.75f), Box(-3.5f,-2.5f,3.04f,3.49f,-6,-5.75f),
            Box(1.25f,2.25f,3.47f,4.94f,-12,-11.75f), Box(-1.75f,-1.25f,3.47f,5.15f,-12,-11.5f), Box(-4.5f,-4,2.05f,4.76f,-11.5f,-11), Box(1.25f,2.25f,3.47f,4.57f,-12.75f,-12.5f),
            Box(-2.25f,-1.25f,4.12f,4.57f,-12.75f,-12.5f), Box(-2.75f,-2,4.26f,4.71f,1,1.25f), Box(-2.75f,-2,4.26f,4.71f,-1.5f,-1.25f), Box(3,3.25f,3.04f,3.49f,-4.5f,-3.75f),
            Box(-3.25f,-3,3.04f,3.49f,-4.5f,-3.75f), Box(-.25f,.5f,3.19f,3.64f,6.75f,7), Box(-1,-.25f,2.85f,3.24f,6.75f,7), Box(1,1.25f,3.62f,3.93f,14.5f,15.25f),
            Box(4,4.25f,2.05f,3.9f,-12.5f,-11.75f), Box(-4.25f,-4,2.05f,3.9f,-12.5f,-11.75f), Box(3,3.25f,2.36f,2.81f,3.75f,4.5f), Box(4.5f,4.75f,3.08f,3.53f,1.5f,2.25f),
            Box(-4.75f,-4.5f,3.08f,3.53f,1.5f,2.25f), Box(-3,-2.25f,2.85f,3.02f,3.5f,3.75f), Box(-3.25f,-2.5f,2.36f,2.81f,2,2.25f), Box(-3.25f,-2.5f,2.36f,2.81f,-2.75f,-2.5f),
            Box(-2,-1.25f,3.62f,5.29f,8.5f,8.75f), Box(-.5f,.25f,2.85f,3.16f,-7.75f,-7.5f), Box(-2.25f,-2,4.31f,4.76f,-5.75f,-5), Box(-2,-1.25f,2.85f,3.2f,-5.75f,-5.5f),
            Box(-2.5f,-2.25f,4.79f,5.24f,6.5f,7.25f), Box(2.5f,3.25f,2.36f,2.81f,2,2.25f), Box(2.5f,3.25f,2.36f,2.81f,-2.75f,-2.5f), Box(-3,-2.25f,4.26f,4.71f,-10.5f,-10.25f),
            Box(1.25f,2,3.47f,5.03f,-10.25f,-10), Box(-2,-1.25f,4.58f,5.03f,-10.25f,-10), Box(2.25f,3,4.26f,4.71f,-10.5f,-10.25f), Box(4,4.25f,2.05f,4.69f,-11.5f,-10.75f),
            Box(5,5.5f,3.79f,4.24f,1,1.25f), Box(2,2.25f,3.03f,3.48f,-1.25f,-.75f), Box(5,5.5f,3.79f,4.24f,-1.5f,-1.25f), Box(-2.25f,-2,3.03f,3.48f,-1.25f,-.75f),
            Box(-5.5f,-5,3.79f,4.24f,-1.5f,-1.25f), Box(5,5.5f,3.79f,4.24f,4.5f,4.75f), Box(-5.5f,-5,3.79f,4.24f,4.5f,4.75f), Box(5.25f,5.5f,3.75f,4.2f,-5,-4.5f),
            Box(-5.5f,-5.25f,3.75f,4.2f,-5,-4.5f), Box(3.75f,4,3.98f,4.43f,-5,-4.5f), Box(-4,-3.75f,3.98f,4.43f,-5,-4.5f), Box(-1.25f,-1,3.62f,3.93f,14.5f,15),
            Box(-6.25f,-5.75f,2.05f,4.81f,-12.5f,-12.25f), Box(5.75f,6.25f,2.05f,4.72f,-6.25f,-6), Box(-6.25f,-5.75f,2.05f,4.72f,-6.25f,-6), Box(5.5f,5.75f,3.2f,4.29f,7.75f,8.25f),
            Box(-5.75f,-5.5f,3.2f,4.29f,7.75f,8.25f), Box(-5.5f,-5.25f,3.2f,4.71f,7.75f,8.25f), Box(.25f,.75f,3.19f,3.64f,-7.75f,-7.5f), Box(-2.5f,-2.25f,4.52f,4.97f,7.25f,7.75f),
            Box(6.25f,6.5f,2.82f,3.27f,-12.5f,-12), Box(5.75f,6.25f,2.05f,4.53f,-12,-11.75f), Box(-6.5f,-6.25f,2.82f,3.27f,-12.5f,-12), Box(3.25f,3.75f,2.05f,4.78f,-6.25f,-6),
            Box(3.5f,4,2.05f,5.32f,-6.5f,-6.25f), Box(3.5f,4,2.05f,4.6f,-6,-5.75f), Box(-3.75f,-3.25f,2.05f,4.78f,-6.25f,-6), Box(-4,-3.5f,2.05f,4.6f,-6,-5.75f),
            Box(-4,-3.5f,2.05f,5.32f,-6.5f,-6.25f), Box(1.25f,1.75f,3.47f,5.15f,-11.75f,-11.5f), Box(-2.25f,-1.75f,4.49f,4.94f,-12,-11.75f)
        };

        internal override void Build(Transform ship) => ship.GetComponentInChildren<KestrelModel>(true).Rig.Solidify(ship,Plates);

        internal override Bounds[] Dry => dry;
        static readonly Bounds[] dry={
            Box(-2.45f,2.45f,0,2.8f,4.7f,7.6f), Box(-2.2f,2.2f,0,2.8f,SillZ,4.6f), Box(-1.28f,1.28f,1.415f,3.535f,9.65f,12.95f),
            Box(-.8f,.8f,.3f,3.5f,7.7f,9.6f), Box(-1.4f,1.4f,1.415f,3.535f,13,14.9f), Box(-.8f,.8f,1.55f,3.25f,14.9f,16)
        };

        // The aisle over the steps, the nose of the cab and the depth of the crew door,
        // which no level solid closes. Neither rain nor ground stands in them.
        internal override Bounds[] Roofs => roofs;
        static readonly Bounds[] roofs={
            Box(-1,1,.25f,3.6f,8.05f,8.85f), Box(-1,1,.8f,3.6f,8.85f,9.65f), Box(-.8f,.8f,1,3.2f,14.9f,15.9f), Box(-2.5f,-2.2f,0,2.2f,5.9f,7.1f)
        };

        internal override bool Encloses(string name)
        {
            foreach(string part in new[]{ "Hold deck","Hold wall","Hold ceiling","Lock deck","Lock wall","Stern header",
                "Crew deck","Cab deck","Cab lower","Cab side","Cab upper","Cab corner","Cab front","Cab roof","Cab nose",
                "Cell lower","Cell side","Cell upper","Cell roof" })
                if(name.StartsWith(part,StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
