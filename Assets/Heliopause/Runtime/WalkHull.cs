using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // What a suit meets on the outside of a hull, in ship metres. These boxes
    // fill the drawn plates, wings and engines from within. SolidSweep compares
    // the two and says where a hull needs another box or a smaller one. Leave
    // the rooms, the doorways and the paths of the legs and the stair open.
    [NoAutoStaticsCleanup]
    static class WalkHull
    {
        internal const string Plating="Hull plating";
        static readonly Bounds[] cutter=Sections();
        // The old rig brings its walls with the scene, as high as the headliner.
        static readonly Bounds[] surveyor={
            Section(-2.24f,2.24f,2.45f,2.95f,-5.46f,3.94f), Section(-1.6f,1.6f,2.7f,3.12f,-4.8f,3.34f),
            Section(-2.16f,2.16f,2.45f,2.96f,-6.65f,-5.4f), Section(-1.38f,1.38f,2.2f,2.71f,-7.5f,-6.5f),
            Section(-2.03f,2.03f,2.2f,2.76f,3.83f,4.37f)
        };

        internal static void Build(Transform parent) => Build(parent,Plating,cutter);
        internal static void BuildSurveyor(Transform parent) => Build(parent,Plating,surveyor);

        static Bounds Section(float l,float r,float b,float t,float a,float f) =>
            new(new((l+r)*.5f,(b+t)*.5f,(a+f)*.5f),new(r-l,t-b,f-a));

        static void Build(Transform parent,string name,ReadOnlySpan<Bounds> sections)
        {
            var root=new GameObject(name).transform;
            root.SetParent(parent,false);
            foreach(var section in sections)
            {
                var shape=root.gameObject.AddComponent<BoxCollider>();
                shape.center=section.center;
                shape.size=section.size;
            }
        }

        static Bounds[] Sections()
        {
            var result=new List<Bounds>();
            void Box(float l,float r,float b,float t,float a,float f) => result.Add(Section(l,r,b,t,a,f));
            void Pair(float l,float r,float b,float t,float a,float f)
            {
                Box(l,r,b,t,a,f);
                Box(-r,-l,b,t,a,f);
            }
            Box(-2.5f,2.5f,-.75f,0,-9.3f,9.4f); Pair(2.2f,5.2f,.9f,1.2f,-12.6f,-6.7f);
            Box(-2.4f,2.4f,-1.35f,-.7f,-5.9f,6.8f); Pair(2.45f,3.6f,-.3f,.95f,-9.9f,-5.35f);
            Pair(2.45f,3.4f,-.8f,0,-2.9f,5.9f); Pair(5.15f,5.8f,.9f,1.1f,-12,-8.1f); Box(-3,3,-.1f,0,-11,-9.85f);
            Pair(3.55f,4.5f,.45f,.95f,-10.3f,-5.4f); Box(-1.7f,1.7f,-.7f,0,9.35f,11);
            Box(-2.5f,2.5f,-.5f,-.05f,-10.3f,-9.25f); Pair(2.2f,3.4f,.3f,.95f,-11.6f,-9.85f);
            Pair(3.9f,4.8f,1.2f,1.8f,-13.4f,-8.6f); Box(-1.5f,1.5f,-1,-.7f,6.75f,9.9f);
            Pair(2.45f,3.1f,-.7f,0,5.85f,8.3f); Pair(4.45f,4.9f,.7f,.95f,-11.1f,-6.1f);
            Pair(2.45f,3,-.8f,-.25f,-7.5f,-5.35f); Pair(3.55f,4,.1f,.5f,-10,-5.35f);
            Pair(2.35f,3,-1,-.75f,-2.5f,5.8f); Pair(3.35f,4.2f,.6f,.95f,-11.7f,-10.25f);
            Box(-1.4f,1.4f,-1,-.7f,-8.5f,-5.85f); Pair(3.35f,3.8f,-.5f,0,-2.9f,5.4f);
            Box(-2.5f,2.5f,-.05f,0,-11.3f,-10.95f); Pair(2.2f,4,.75f,.95f,-12.3f,-11.65f);
            Box(-1.2f,1.2f,-.6f,0,10.95f,11.8f); Pair(1.65f,2.5f,-.6f,0,9.35f,10.5f);
            Pair(3.95f,4.3f,-.05f,.5f,-6.4f,-5.7f); Pair(2.7f,2.8f,1,1.9f,-13.4f,-12.55f);
            Pair(3.55f,3.85f,-.3f,.15f,-9.75f,-7.95f); Pair(3.35f,3.7f,.1f,.5f,-10.8f,-9.95f);
            Pair(2.95f,3.8f,-.5f,-.25f,-6,-5.35f); Pair(2,4.5f,1.15f,2,-6.8f,-5.7f);
            Box(-2.1f,2.1f,-.4f,-.05f,-10.7f,-10.25f); Box(-2.25f,2.25f,-.7f,-.45f,-9.85f,-9.25f);
            Pair(2.45f,2.8f,-.6f,0,8.25f,9.7f); Box(-1.3f,1.3f,-.9f,-.65f,9.85f,10.5f);
            Box(-1.1f,1.1f,2.7f,3.3f,-3.4f,5.7f); Pair(2.9f,4.4f,1.75f,2.2f,-12.5f,-8.7f);
            Pair(.2f,3.25f,2.4f,2.7f,-4.35f,-.5f); Box(-1.3f,1.3f,3.25f,3.5f,-1.7f,2.6f);
            Pair(2,4.8f,1.15f,1.7f,-8.65f,-6.75f); Pair(1.05f,2.7f,2.7f,3.1f,-1,5.5f);
            Box(-1.1f,1.1f,2.65f,2.9f,-5.3f,-3.35f); Box(-1.4f,1.4f,2.65f,3.1f,5.9f,8);
            Box(-.8f,.8f,3.45f,3.7f,-1.5f,2.1f); Pair(2.8f,4.5f,2.15f,2.3f,-11.2f,-9);
            Box(-2.9f,2.9f,2.05f,2.5f,-6.2f,-5.35f); Box(-1.2f,1.2f,2.5f,2.9f,7.95f,9.5f);
            Pair(1.05f,2.75f,2.65f,2.9f,-2.95f,-.95f); Pair(.2f,1,2.85f,3.2f,-4.1f,-3.35f);
            Pair(1.85f,2,2.5f,3.1f,5.45f,7.1f); Pair(1.05f,2.15f,3.05f,3.2f,0,4.75f);
            Pair(.15f,.95f,3.25f,3.5f,-2.65f,-1.65f); Box(-2.8f,2.8f,2.45f,2.6f,-5.7f,-4.3f);
            Pair(1.4f,1.65f,2.45f,2.9f,7.7f,9.15f); Pair(3.7f,4.6f,1.75f,2,-13.2f,-12.45f);
            Pair(3.2f,3.9f,2.4f,2.5f,-4.7f,5.1f); Pair(5.15f,5.45f,1.05f,1.25f,-12.05f,-7.65f);
            Pair(3.7f,4.1f,0,.7f,1.6f,5.3f); Pair(1.05f,1.5f,2.85f,3,-4,-.95f);
            Pair(2.2f,2.3f,1.15f,2,-10.9f,-9.7f); Pair(2.85f,4.1f,2.25f,2.4f,-6.1f,-5.35f);
            Box(-.8f,.8f,3.25f,3.5f,2.55f,3.5f); Pair(5.15f,5.55f,.9f,1,-12.55f,-11.95f);
            Pair(2.35f,4.1f,1.65f,1.9f,-7.3f,-6.75f); Pair(2.7f,2.95f,1.75f,2.1f,-12.5f,-8.7f);
            Pair(2.95f,3.4f,-.1f,.35f,-10.6f,-9.85f); Pair(3.65f,4,.35f,.5f,-11.1f,-9.95f);
            Pair(2.45f,2.8f,-.45f,-.25f,-10.2f,-7.45f); Pair(3.9f,4.5f,.75f,1.1f,-2.25f,-.8f);
            Pair(3.6f,3.7f,-.35f,2.2f,5.35f,6.8f); Pair(3.15f,3.45f,-.2f,1.1f,8.65f,8.85f);
            Pair(4.85f,5.4f,.85f,.95f,-11.3f,-7.1f); Pair(1.35f,2.3f,-.9f,-.7f,-9,-8.15f);
            Pair(2.35f,3,-.9f,-.7f,5.85f,7); Pair(2.95f,3.3f,-.6f,-.25f,-7.3f,-6.55f);
            Pair(2.45f,3.05f,-.3f,-.05f,-10.45f,-9.85f); Pair(4.45f,4.7f,1.05f,1.25f,-13.4f,-12.55f);
            Pair(2.35f,2.55f,-1.35f,-.75f,-5.4f,-2.85f); Box(-1.4f,1.4f,-.9f,-.7f,-9.1f,-8.45f);
            Pair(3.85f,4,-.3f,0,-1.8f,4.9f); Pair(3.15f,3.3f,-.45f,-.35f,7.25f,8.5f);
            Pair(2.2f,3,.2f,.35f,-11.6f,-9.85f); Pair(2,2.4f,1.65f,2.1f,-9.75f,-6.75f);
            Box(-2,2,2.05f,2.4f,-9.2f,-6.55f); Pair(3.8f,4.4f,1.95f,2.1f,-13.3f,-12.45f);
            Pair(2.35f,3.5f,.45f,.8f,-11.8f,-11.65f); Box(-3.75f,3.75f,2.35f,2.5f,-5.15f,-4.65f);
            Pair(2.95f,3.45f,2.35f,2.7f,5.05f,6.65f); Pair(2.65f,3.1f,2.35f,3,2,4.15f);
            Pair(1.6f,2.2f,2.4f,2.9f,7.8f,8.7f);
            // The casing round the stair, starboard only.
            Box(-3.4f,-2.45f,-.8f,0,-5.4f,-2.85f); Box(2.95f,4.7f,-.9f,-.45f,-6.1f,-5.35f);
            Box(3.9f,4.7f,-1,2,-2.9f,-2.2f); Box(3.55f,4.85f,-.3f,0,-6.5f,-5.95f);
            Box(3.05f,3.5f,-.5f,0,5.85f,7.3f); Box(2.95f,4,-.6f,-.25f,-6.6f,-6.05f);
            Box(-3.5f,-3.35f,-.6f,-.45f,-6.4f,6.9f); Box(3.75f,4.35f,-.6f,0,-2.25f,-1.75f);
            Box(2.35f,4.8f,-1.35f,-.85f,-5.8f,-5.35f); Box(2.35f,4.8f,-1.35f,-.95f,-2.9f,-2.3f);
            Box(3.9f,4.7f,2.2f,2.3f,-5.3f,-2.9f); Box(-2.2f,2.8f,-1.35f,-.95f,-6.2f,-5.85f);
            Box(4.45f,4.8f,.9f,1.9f,-6.75f,-5.35f); Box(-3.3f,-3.15f,-.4f,.2f,7.15f,8.7f);
            Box(-4.7f,-4.45f,.45f,.75f,-7.1f,-5.9f); Box(3.55f,4.2f,-.3f,-.2f,-6.8f,-6.45f);
            Box(-2.6f,-1.35f,-.9f,-.7f,-8.2f,-7.9f); Box(-3.9f,-3.75f,-.35f,0,-6.25f,5.5f);
            Box(3.95f,4.8f,-.5f,-.25f,-6.3f,-5.35f); Box(2.95f,3.8f,-.9f,-.75f,-2.9f,-1.8f);
            Box(-2.25f,2.25f,.75f,1.3f,-12.6f,-9.7f); Pair(2.9f,4.5f,.9f,1.25f,-13.4f,-12.55f);
            Box(-2.4f,2.4f,.3f,.8f,-11.9f,-11.55f); Box(-1.8f,1.8f,1.25f,2,-11.4f,-9.7f);
            Box(-2,2,1.95f,2.3f,-10.7f,-9.7f); Pair(4.75f,5.4f,1.2f,1.6f,-10.7f,-7.8f);
            Pair(2.9f,3.75f,1.2f,2,-13.5f,-12.45f); Box(-2.2f,2.2f,1.25f,1.7f,-11.8f,-11.35f);
            Pair(1.65f,2,-.5f,0,10.45f,11.4f); Box(-2.95f,2.95f,.55f,.8f,-12.15f,-11.85f);
            Pair(3.95f,4.3f,.3f,.5f,-10.1f,-6.35f); Box(-2.75f,2.75f,.9f,1.1f,-12.8f,-12.55f);
            Box(-2.8f,2.8f,.1f,.25f,-11.5f,-9.85f); Pair(4.75f,4.9f,1.15f,1.7f,-7.85f,-6.4f);
            Pair(2.75f,3.1f,-.4f,0,8.25f,9.4f); Pair(2.45f,2.6f,-.4f,0,9.65f,10.8f);
            Pair(4.85f,5.2f,.8f,.9f,-11.3f,-6.6f);
            Box(4.45f,5.1f,.2f,.75f,-6.9f,-6.4f); Box(-1.4f,1.4f,-.4f,0,11.75f,12.2f);
            return result.ToArray();
        }
    }
}
