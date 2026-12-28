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

        // Retain the open stair recess on starboard.
        static readonly Bounds[] cutterFairings=Shoulders(false), freightFairings=Shoulders(true);
        static Bounds[] Shoulders(bool sounder)
        {
            var result=new List<Bounds>(wings);
            foreach(var b in engines) result.Add(new Bounds(b.center+KestrelDrives.Seat(sounder),b.size));
            for(int i=0,n=result.Count;i<n;i++)
                result.Add(new Bounds(Vector3.Reflect(result[i].center,Vector3.right),result[i].size));
            result.Add(Box(-4.35f,-2.52f,-.82f,2.31f,-5.31f,-2.87f));
            result.Add(Box(2.52f,2.68f,-1.18f,2.12f,-5.31f,-2.87f));
            result.Add(Box(2.66f,4.35f,1.96f,2.31f,-5.31f,-2.87f));
            result.Add(Box(2.66f,4.30f,-1.16f,.02f,-5.29f,-2.90f));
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
            Box(1.58f,3.66f,-1.22f,-1.17f,-5.30f,-2.86f),
            Box(-1.69f,1.69f,-1.054f,-1f,-7.72f,-5.49f),
            Box(-1.85f,1.85f,-.86f,-.81f,-9.77f,-7.68f),
            Box(-2.8f,2.8f,-.48f,-.43f,-10.92f,-9.74f),
            Box(-3.47f,-1.65f,-.59f,-.54f,-8.35f,-5.38f),
            Box(1.65f,3.47f,-.59f,-.54f,-8.35f,-5.38f)
        };

        static Bounds[] Append(Bounds[] primary,params Bounds[] extra)
        {
            var result=new Bounds[primary.Length+extra.Length];
            primary.CopyTo(result,0);
            extra.CopyTo(result,primary.Length);
            return result;
        }

        // Deck-frame loft in Tools/Blender/Sounder/stern.py. Sidewalls
        // stop below the rolled shoulders and inside the engine bells.
        internal static readonly (float z,float width,float floor,float roof)[] bay={
            (-7.81f,2.515f,-.44f,3.43f),(-8.65f,2.555f,-.77f,3.89f),
            (-9.30f,2.594f,-1.048f,4.07f),(-10.54f,2.594f,-1.033f,4.09f),
            (-12.75f,2.575f,-.926f,3.97f),(-14.15f,2.575f,-.79f,3.84f),
            (-16.97f,2.648f,-.479f,3.494f),(-17.60f,2.65f,-.47f,3.44f)
        };

        static Bounds[] Trunk(bool underside)
        {
            var sections=new List<Bounds>();
            for(int i=1;i<bay.Length;i++)
            {
                var a=bay[i-1];
                var b=bay[i];
                float sole=Mathf.Min(a.floor,b.floor),w=Mathf.Max(a.width,b.width);
                if(underside) sections.Add(Box(-w+.55f,w-.55f,sole,sole+.05f,b.z,a.z));
                else
                {
                    sections.Add(Box(-w+.45f,w-.45f,sole,Mathf.Max(a.roof,b.roof),b.z,a.z));
                    sections.Add(Box(-w,w,sole+.30f,2.89f,b.z,a.z));
                }
            }
            // The stowed leaf and lift cylinders extend aft of the ring.
            if(!underside)
            {
                sections.Add(Box(-1.93f,1.93f,.02f,1.78f,-17.944f,-17.6f));
                sections.Add(Box(-1.93f,1.93f,1.78f,2.65f,-17.903f,-17.6f));
            }
            return sections.ToArray();
        }

        static readonly Bounds[] freighter=Append(Append(vessel,Sounder.Cladding),Trunk(false));
        static readonly Bounds[] stems=Append(Append(keel,Trunk(true)),
            Box(4.0f,6.24f,-.41f,-.36f,-10.86f,-7.10f),
            Box(-6.24f,-4.0f,-.41f,-.36f,-10.86f,-7.10f),
            Box(-1.23f,1.23f,-1.18f,-1.11f,9.61f,12.89f),
            Box(-.71f,.71f,-1.11f,-1.02f,12.84f,14.29f),
            Box(-.37f,.37f,-1.02f,-.94f,14.22f,14.78f),
            Box(.686f,.898f,-1.405f,-1.19f,11.59f,11.78f),
            Box(-.898f,-.686f,-1.405f,-1.19f,11.59f,11.78f));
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

        internal static readonly Form Cutter=new(vessel,cutterFairings,keel,Bearings(keel,false));
        internal static readonly Form Freighter=new(freighter,freightFairings,stems,Bearings(stems,true));
        // Room for the bearings of any class. Counting them would read the
        // tables of ships that nobody flies, before Unity allows it.
        internal const int StationCapacity=512;

        static Vector3[] Bearings(Bounds[] underside,bool freight)
        {
            var pts=new List<Vector3>{new(0,-Keel,.72f)};
            void Pair(float x,float y,float z)
            {
                pts.Add(new(x,y,z));
                pts.Add(new(-x,y,z));
            }
            var seat=KestrelDrives.Seat(freight);
            void Bell(float x,float y) => Pair(x+seat.x,y+seat.y,-13.47f);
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
            if(freight)
            {
                Pair(.11f,.40f,15.56f);
                Pair(.15f,-.98f,14.78f);
                Pair(.87f,-1.17f,11.01f);
                Pair(1.5f,-1.19f,9.74f);
                Pair(1.78f,-.93f,11.96f);
                Pair(2.55f,-.42f,12.38f);
                Pair(1.97f,.31f,13.52f);
                Pair(1.23f,.37f,14.52f);
                Pair(.58f,2.71f,13.01f);
                Pair(2.18f,3.05f,10.91f);
                Pair(3.53f,2.61f,8.08f);
                Pair(2.14f,3.28f,8.17f);
                Pair(4.61f,2.59f,-5.87f);
                Pair(5.68f,2.84f,-7.12f);
                Pair(5.64f,2.69f,-11.27f);
                Pair(6.18f,2.09f,-7.46f);
                Pair(6.18f,2.09f,-11.64f);
                Pair(6.39f,.95f,-11.5f);
                Pair(6.39f,.95f,-7.68f);
                Pair(6.18f,.39f,-11.64f);
                Pair(6.18f,.39f,-7.46f);
                Pair(5.17f,-.13f,-7.69f);
                Pair(5.17f,-.07f,-10.46f);
                Pair(5.46f,2.02f,-12.44f);
                foreach(var (z,w,floor,roof) in bay)
                {
                    Pair(w*.68f,floor,z);
                    Pair(w,floor+.46f,z);
                    Pair(w,2.74f,z);
                    Pair(w-.91f,roof,z);
                }
                Pair(1.545f,.45f,-17.944f);
                Pair(1.545f,1.29f,-17.944f);
                Pair(1.88f,2.60f,-17.903f);
                Pair(7.20f,.91f,-7.65f);
                Pair(7.20f,.91f,-11.47f);
                Pair(7.20f,1.98f,-7.65f);
                Pair(7.20f,1.98f,-11.47f);
                Pair(7.03f,2.72f,-8.25f);
                Pair(7.03f,2.48f,-11.45f);
                Pair(5.77f,3.96f,-8.16f);
                Pair(5.77f,3.88f,-10.66f);
                Pair(1.22f,4.25f,-9.82f);
                Pair(1.36f,4.79f,-6.49f);
                Pair(1.48f,4.845f,-.43f);
                Pair(1.50f,4.81f,3.60f);
                Pair(1.38f,4.61f,7.45f);
                Pair(2.36f,4.22f,7.31f);
                Pair(2.03f,3.93f,10.60f);
                Pair(1.64f,3.59f,12.24f);
            }
            return pts.ToArray();
        }
    }
}
