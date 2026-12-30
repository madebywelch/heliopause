using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Surveyed deck-frame sections of the Kestrel loft. The rigid footprint,
    // collision sweep, seabed clearance and overhead rollover all use this datum.
    static class KestrelHull
    {
        // One hull as the ground, the sea and other ships meet it. Boxes sweep
        // through the air, the thin underside finds crests between the bearings.
        internal sealed class Form
        {
            internal readonly Bounds[] Hull,Fairings,Underside;
            internal readonly Vector3[] Stations;
            // Depth of the lowest plate below the deck.
            internal readonly float Keel;
            internal Form(Bounds[] hull,Bounds[] fairings,Bounds[] underside,Vector3[] stations,float keel=KestrelHull.Keel)
            {
                if(stations.Length>StationCapacity) throw new System.ArgumentException($"{stations.Length} bearings exceed {StationCapacity}");
                Keel=keel;
                Hull=hull;
                Fairings=fairings;
                Underside=underside;
                Stations=stations;
            }
        }

        internal const float Keel=1.315f;
        // The aft upper corner at (-2.65, 3.44, -17.60) sweeps a
        // 18.13 m radius. Leave clearance for angular skin and trim. No ship
        // may reach farther, because contacts between ships start at this range.
        internal const float FreightRadius=18.5f;

        static Bounds Box(float left,float right,float bottom,float top,float aft,float bow)
        {
            var b=new Bounds();
            b.SetMinMax(new(left,bottom,aft),new(right,top,bow));
            return b;
        }

        static readonly Bounds[] vessel={
            Box(-.85f,.85f,.05f,.23f,12.82f,13.54f),
            Box(-1.82f,1.82f,-.35f,.18f,11.73f,12.93f),
            Box(-2.62f,2.62f,-.66f,.18f,10.03f,11.85f),
            Box(-3.34f,3.34f,-.69f,.18f,7.16f,10.17f),
            Box(-2.12f,2.12f,-.92f,-.62f,8.96f,10.79f),
            Box(-2.70f,2.70f,-1.09f,-.63f,5.68f,9.04f),
            Box(-2.89f,2.89f,-1.222f,-.62f,1.36f,5.81f),
            Box(-3.68f,3.68f,-.77f,.19f,4.24f,7.55f),
            Box(-3.88f,3.88f,-.81f,.32f,1.19f,4.76f),
            Box(-1.03f,1.03f,.20f,2.18f,11.43f,12.46f),
            Box(-1.85f,1.85f,-.51f,2.30f,10.04f,11.68f),
            Box(-2.64f,2.64f,-.85f,2.32f,7.92f,10.09f),
            Box(-3.12f,3.12f,-.75f,2.56f,5.18f,8.02f),
            Box(-3.55f,3.55f,-.67f,2.48f,1.09f,5.28f),
            Box(-2.58f,2.58f,-1.21f,2.41f,-6.22f,1.55f),
            Box(-2.91f,2.91f,-.90f,2.39f,-9.72f,-6.18f),
            Box(-2.92f,2.92f,-.40f,2.23f,-11.27f,-9.66f),
            Box(-2.38f,2.38f,-.60f,-.37f,-10.49f,-9.61f),
            Box(-4.67f,4.67f,.67f,1.17f,-12.68f,-11.46f),
            Box(-2.25f,2.25f,.21f,1.65f,-12.19f,-11.14f),
            Box(-2.18f,2.18f,1.40f,2.74f,9.10f,11.21f),
            Box(-2.74f,2.74f,2.17f,3.03f,5.34f,9.28f),
            Box(-3.75f,3.75f,2.21f,2.72f,-5.70f,6.48f),
            Box(-3.33f,3.33f,2.21f,2.73f,6.32f,8.60f),
            Box(-2.91f,2.91f,2.35f,3.19f,-3.38f,5.63f),
            Box(-1.25f,1.25f,2.81f,3.68f,-2.33f,3.03f),
            Box(-.64f,.64f,3.29f,3.85f,-.38f,2.14f),
            Box(-1.5f,1.5f,2.18f,2.99f,-6.44f,-3.15f)
        };

        static readonly Bounds[] wings={
            Box(2.35f,4.24f,-.37f,2.32f,-2.9f,.67f),
            Box(2.35f,4.13f,-.16f,.67f,.49f,1.81f),
            Box(2.35f,3.75f,-1.05f,.15f,-1.81f,1.38f),
            Box(2.35f,4.24f,-1.11f,.15f,-2.96f,-1.79f),
            Box(2.35f,4.57f,-1.02f,2.16f,-6.19f,-5.30f),
            Box(2.35f,4.00f,-.56f,.51f,-10.04f,-6.16f),
            Box(2.35f,4.24f,-.14f,.51f,-11.15f,-8.51f),
            Box(2.35f,5.14f,-.14f,1.96f,-7.44f,-6.12f),
            Box(2.55f,5.71f,.01f,1.59f,-8.84f,-7.23f),
            Box(2.70f,5.92f,.48f,1.45f,-11.83f,-8.72f),
            Box(2.68f,5.60f,.79f,1.15f,-12.51f,-11.8f)
        };

        // The engine cowl and its two bells, before the ship moves them.
        static readonly Bounds[] engines={
            Box(2.61f,4.71f,1,2.30f,-12.58f,-8.53f),
            Box(2.67f,3.63f,.985f,1.94f,-13.47f,-12.51f),
            Box(3.69f,4.65f,.985f,1.94f,-13.47f,-12.51f)
        };

        // Leave the porch behind the starboard door open, where the safety line hooks on,
        // and the narrower way out through the skin.
        static readonly Bounds[] cutterFairings=Shoulders();
        static Bounds[] Shoulders()
        {
            var result=new List<Bounds>(wings);
            result.AddRange(engines);
            for(int i=0,n=result.Count;i<n;i++)
                result.Add(new Bounds(Vector3.Reflect(result[i].center,Vector3.right),result[i].size));
            result.Add(Box(-4.35f,-2.52f,-.82f,2.31f,-5.31f,-2.87f));
            result.Add(Box(2.52f,2.68f,-1.18f,2.12f,-5.31f,-2.87f));
            result.Add(Box(2.52f,4.35f,2.09f,2.31f,-5.31f,-2.87f));
            result.Add(Box(2.52f,4.35f,-.82f,-.02f,-5.31f,-2.87f));
            // Whole on the outside. A line that bends round them must not find a joint.
            result.Add(Box(3.86f,4.35f,-.82f,2.31f,-5.31f,-4.66f));
            result.Add(Box(3.86f,4.35f,-.82f,2.31f,-3.54f,-2.87f));
            result.Add(Box(2.60f,3.90f,-.82f,2.31f,-5.31f,-5.06f));
            result.Add(Box(2.60f,3.90f,-.82f,2.31f,-3.14f,-2.87f));
            return result.ToArray();
        }

        // Thin keel strips also intercept a knife-edge ridge between stations.
        static readonly Bounds[] keel={
            Box(-1.15f,1.15f,-Keel,-1.26f,-.83f,3.51f),
            Box(-1.59f,1.59f,-1.255f,-1.20f,3.49f,5.92f),
            Box(-.92f,.92f,-1.15f,-1.10f,5.90f,8.72f),
            Box(-1.26f,1.26f,-.93f,-.88f,8.68f,10.87f),
            Box(-1.45f,1.45f,-.54f,-.49f,10.83f,12.19f),
            Box(-1.66f,1.66f,-1.232f,-1.18f,-5.51f,-.80f),
            Box(-1.69f,1.69f,-1.054f,-1f,-7.72f,-5.49f),
            Box(-1.85f,1.85f,-.86f,-.81f,-9.77f,-7.68f),
            Box(-2.8f,2.8f,-.48f,-.43f,-10.92f,-9.74f),
            Box(-3.47f,-1.65f,-.59f,-.54f,-8.35f,-5.38f),
            Box(1.65f,3.47f,-.59f,-.54f,-8.35f,-5.38f)
        };

        // Of the ship this pilot flies.
        internal static Bounds[] Hull => Fleet.Active.Form.Hull;
        internal static Bounds[] Fairings => Fleet.Active.Form.Fairings;
        internal static Bounds[] Underside => Fleet.Active.Form.Underside;
        internal static Vector3[] Stations => Fleet.Active.Form.Stations;

        // Lower and upper vertices of each pane strip follow both the rake
        // and sweep of the panoramic windshield. A flat wall misses the bow.
        static readonly (Vector3 lower,Vector3 upper)[] frames={
            (new(0,.168f,13.5f),new(0,2.156f,12.65f)),
            (new(.696f,.165f,13.36f),new(.629f,2.148f,12.509f)),
            (new(1.295f,.16f,13.026f),new(1.171f,2.149f,12.19f)),
            (new(1.957f,.158f,12.376f),new(1.778f,2.131f,11.607f)),
            (new(2.581f,.158f,11.277f),new(2.376f,2.075f,10.704f)),
            (new(3.128f,.158f,9.66f),new(2.949f,2.054f,9.434f)),
            (new(3.602f,.159f,7.418f),new(3.447f,2.171f,7.418f)),
            (new(3.92f,.175f,5.144f),new(3.752f,2.242f,5.144f)),
            (new(4.105f,.44f,2.629f),new(3.928f,2.124f,2.629f)),
            (new(4.194f,.763f,1.28f),new(4.013f,1.922f,1.28f)),
            (new(4.145f,1.172f,.49f),new(4.09f,1.513f,.49f))
        };
        // LookRotation in Panels is a native API. Defer it until the
        // first sweep on the main thread, after deserialization.
        internal static (Vector3 center,Vector3 size,Quaternion rotation)[] Glass=>Windows.panes;
        static class Windows
        {
            internal static readonly (Vector3,Vector3,Quaternion)[] panes=Panels();
        }

        static (Vector3,Vector3,Quaternion)[] Panels()
        {
            var result=new List<(Vector3,Vector3,Quaternion)>();
            for(int i=1;i<frames.Length;i++)
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 Face(Vector3 v)=>new(side*v.x,v.y,v.z);
                var a=Face(frames[i-1].lower);
                var b=Face(frames[i].lower);
                var c=Face(frames[i-1].upper);
                var d=Face(frames[i].upper);
                var up=((c-a)+(d-b)).normalized;
                var normal=Vector3.Cross(b-a+d-c,up).normalized*side;
                var orientation=Quaternion.LookRotation(normal,up);
                var inverse=Quaternion.Inverse(orientation);
                var bounds=new Bounds(inverse*a,Vector3.zero);
                bounds.Encapsulate(inverse*b);
                bounds.Encapsulate(inverse*c);
                bounds.Encapsulate(inverse*d);
                var size=bounds.size;
                size.z=.26f;
                var center=bounds.center;
                center.z=bounds.max.z+.012f-.5f*size.z;
                result.Add((orientation*center,size,orientation));
            }
            return result.ToArray();
        }

        internal static readonly Form Cutter=new(vessel,cutterFairings,keel,Bearings(keel));
        // Room for the bearings of any class. Counting them would read the
        // tables of ships that nobody flies, before Unity allows it.
        internal const int StationCapacity=512;

        static Vector3[] Bearings(Bounds[] underside)
        {
            var pts=new List<Vector3>{new(0,-Keel,.72f)};
            void Pair(float x,float y,float z)
            {
                pts.Add(new(x,y,z));
                pts.Add(new(-x,y,z));
            }
            void Bell(float x,float y) => Pair(x,y,-13.47f);
            foreach(var frame in frames)
            {
                var l=frame.lower;
                var u=frame.upper;
                Pair(l.x,l.y,l.z);
                Pair(u.x,u.y,u.z);
            }
            foreach(var strip in underside)
            {
                // The box sweep returns only its highest corner. Include the
                // other possible bearings in every trial roll and pitch, or
                // a hull missing both aft legs rocks between alternate toes.
                var a=strip.min;
                var b=strip.max;
                pts.Add(a);
                pts.Add(new(b.x,a.y,a.z));
                pts.Add(new(a.x,a.y,b.z));
                pts.Add(new(b.x,a.y,b.z));
            }
            Pair(.31f,.13f,13.56f);
            Pair(.87f,-.29f,12.4f);
            Pair(1.25f,-.51f,11.2f);
            Pair(1.83f,-.77f,9.15f);
            Pair(2.49f,-.63f,7.1f);
            Pair(2.61f,-.94f,5.2f);
            Pair(2.01f,-1.012f,5.84f);
            Pair(2.01f,-1.012f,4.56f);
            Pair(2.5f,-.91f,1.82f);
            Pair(3.57f,-.44f,-1.66f);
            Pair(2.33f,-1.02f,-4.1f);
            Pair(3.29f,-.69f,-5.83f);
            Pair(2.85f,-.832f,-7.10f);
            Pair(2.2f,-.832f,-6.45f);
            Pair(2.2f,-.832f,-7.75f);
            Pair(3.74f,-.32f,-9.48f);
            Pair(4.82f,.31f,-10.87f);
            Pair(4.98f,.90f,-12.70f);
            Pair(5.93f,.92f,-10.25f);
            Pair(5.77f,1.15f,-11.91f);
            Pair(5.83f,1.21f,-8.77f);
            Pair(5.11f,1.62f,-7.11f);
            Pair(4.35f,1.01f,-4.31f);
            Pair(4.15f,2.18f,-2.72f);
            Bell(4.65f,1.42f);
            Bell(4.16f,1.94f);
            Bell(4.16f,.99f);
            Bell(3.15f,1.94f);
            Bell(3.15f,.99f);
            Pair(3.71f,2.34f,-10.22f);
            Pair(1.48f,2.32f,-9.32f);
            Pair(.54f,3.84f,.90f);
            Pair(.36f,3.52f,-2.03f);
            Pair(.44f,3.76f,-.38f);
            Pair(.41f,3.81f,2.11f);
            Pair(1.6f,3.25f,3.57f);
            Pair(2.33f,2.84f,6.8f);
            Pair(1.64f,2.81f,9.13f);
            Pair(.30f,2.47f,11.68f);
            return pts.ToArray();
        }
    }
}
