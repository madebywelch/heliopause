using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // Select before assembling a flight scene. A visiting pilot's contacts
    // use the same geometry without changing the local ship.
    [AutoStaticsCleanup]
    public static partial class Sounder
    {
        public static bool Active {get;private set;} =
            System.Environment.GetEnvironmentVariable("HELIOPAUSE_SHIP")=="Sounder";

        public static void Select(bool active) => Active=active;

        public static void BuildWalk(Transform parent)
        {
            var root=new GameObject("Sounder hull").transform;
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
            Box(-.43f,.43f,-.24f,.42f,14.96f,15.56f);
            Box(-.79f,.79f,-1.01f,.38f,14.33f,15.02f);
            Box(-1.41f,1.41f,-.98f,.33f,13.58f,14.42f);
            Box(-.92f,.92f,-1.16f,-.57f,11.22f,14.48f);
            Box(-1.87f,1.87f,-.76f,.21f,13.5f,13.69f);
            Box(-1.63f,1.63f,-.77f,.008f,12.42f,13.54f);
            Box(-1.57f,1.57f,2.31f,2.88f,11.61f,12.72f);
            Box(-.66f,.66f,2.35f,2.72f,12.68f,13.04f);
            Box(-2.43f,2.43f,2.38f,3.07f,10.03f,11.67f);
            Box(-2.84f,2.84f,2.57f,3.25f,6.21f,10.06f);
            Pair(2.68f,4.77f,.14f,2.59f,-5.98f,-5.38f);
            Pair(2.68f,5.48f,.04f,2.86f,-6.67f,-5.94f);
            Pair(2.84f,5.99f,-.05f,2.92f,-7.49f,-6.61f);
            Pair(2.84f,6.22f,.12f,2.83f,-11.76f,-7.47f);
            Pair(3.29f,5.67f,-.11f,.34f,-11.68f,-7.49f);
            Pair(6.20f,6.39f,.91f,1.985f,-11.67f,-7.51f);
            Pair(2.82f,5.96f,.29f,2.46f,-12.21f,-11.72f);
            Pair(3.26f,5.46f,.65f,2.19f,-12.47f,-12.18f);
            Pair(2.87f,3.41f,2.29f,2.83f,6.12f,9.25f);
            Pair(1.57f,2.14f,-.82f,.16f,12.42f,13.57f);
            Pair(2.02f,2.65f,-.71f,.14f,11.53f,12.46f);
            Pair(2.48f,3.13f,-.64f,.14f,10.13f,11.62f);
            return result.ToArray();
        }
    }
}
