using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // Select before assembling a flight scene. A visiting pilot's contacts
    // use the same geometry without changing the local ship.
    [AutoStaticsCleanup]
    public static partial class Sounder
    {
        public static bool Active => Fleet.Chosen==ShipType.Sounder;

        public static void Select(bool active) => Fleet.Select(active?ShipType.Sounder:null);

        internal const string CladdingName="Sounder hull";

        public static void BuildWalk(Transform parent)
        {
            var root=new GameObject(CladdingName).transform;
            root.SetParent(parent,false);
            foreach(var box in Cladding)
            {
                var contact=root.gameObject.AddComponent<BoxCollider>();
                contact.center=box.center;
                contact.size=box.size;
            }
        }

        // Add only the external parts. The pressure deck, seat and boarding
        // hatch must stay clear, even when walking a capsized freighter.
        [NoAutoStaticsCleanup] internal static readonly Bounds[] Cladding=BuildCladding();
        static Bounds[] BuildCladding()
        {
            var result=new System.Collections.Generic.List<Bounds>();
            void Box(float l,float r,float b,float t,float a,float f) =>
                result.Add(new Bounds(new((l+r)*.5f,(b+t)*.5f,(a+f)*.5f),new(r-l,t-b,f-a)));
            void Pair(float l,float r,float b,float t,float a,float f)
            {
                Box(l,r,b,t,a,f);
                Box(-r,-l,b,t,a,f);
            }
            Box(-1.28f,1.28f,-.15f,.46f,14.96f,15.53f);
            Box(-1.61f,1.61f,-.71f,.41f,14.33f,15.22f);
            Box(-2.15f,2.15f,-.92f,.37f,13.58f,14.57f);
            Box(-1.17f,1.17f,-1.16f,-.57f,11.22f,14.48f);
            Box(-2.45f,2.45f,-.67f,.21f,13.5f,13.69f);
            Box(-1.63f,1.63f,-.77f,.008f,12.42f,13.54f);
            Box(-2.39f,2.39f,2.32f,3.46f,11.61f,12.72f);
            Box(-1.31f,1.31f,2.32f,3.17f,12.68f,13.18f);
            Box(-3.13f,3.13f,2.45f,3.93f,10.03f,11.67f);
            Box(-3.44f,3.44f,2.62f,4.12f,5.52f,10.06f);
            Box(-1.73f,1.73f,3.04f,4.82f,-6.4f,4.98f);
            Box(-1.56f,1.56f,3.17f,4.62f,4.97f,7.88f);
            Box(-1.63f,1.63f,3.03f,4.41f,-9.73f,-6.37f);
            Pair(2.68f,4.44f,.28f,2.36f,-5.78f,-5.38f);
            Pair(2.68f,5.12f,.08f,2.93f,-6.16f,-5.76f);
            Pair(2.68f,6.15f,-.13f,3.57f,-6.67f,-6.13f);
            Pair(2.84f,6.81f,-.17f,3.79f,-7.49f,-6.61f);
            Pair(2.84f,7.03f,.1f,3.08f,-11.76f,-7.47f);
            Pair(3.39f,6.57f,3f,3.85f,-11.76f,-7.47f);
            Pair(3.29f,5.89f,-.36f,.34f,-10.97f,-7.49f);
            Pair(7f,7.20f,.91f,1.985f,-11.67f,-7.51f);
            Pair(2.82f,6.91f,.25f,3.17f,-12.21f,-11.72f);
            Pair(3.26f,6.39f,.65f,2.75f,-12.47f,-12.18f);
            Pair(3.38f,3.88f,2.29f,3.23f,5.19f,9.25f);
            Pair(1.57f,2.85f,-.65f,.16f,12.42f,13.57f);
            Pair(2.02f,3.17f,-.71f,.14f,11.53f,12.46f);
            Pair(2.48f,3.37f,-.64f,.14f,10.13f,11.62f);
            return result.ToArray();
        }
    }
}
