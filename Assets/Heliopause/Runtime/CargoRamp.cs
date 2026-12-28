using System;
using UnityEngine;

namespace Heliopause
{
    // The pressure leaf is also the first tread. All sections are expressed
    // in the stationary deck frame, including remote and preview instances.
    public sealed partial class CargoRamp : SternGate
    {
        public static readonly Vector3 Hinge = new(0,.02f,-17.60f);
        public static readonly Vector3 InsideButton = new(2.079f,1.20f,-16.94f);
        public static readonly Vector3 OutsideButton = new(2.404f,.25f,-17.701f);
        const float Run=7.28f, Step=.041f, Stroke=1.38f, Reach=2.9f;
        const float Horizontal=.54f, PanelStart=.064f, PanelEnd=Run-4*Stroke;
        static float HalfSpan(int panel) => 1.918f-panel*.0325f;
        private protected override float Duration => 4.5f;
        private protected override float Level => 0;
        internal override Vector3 Sill => Hinge;
        internal override float Switch => InsideButton.z;
        internal override Vector2 Portal => new(1.90f,2.60f);
        // Degrees below the deck, from the steepest climb to the steepest descent.
        internal const float Highest=-28, Lowest=35;
        public Quaternion Tilt {get;private set;}
        public Quaternion HoodTilt => top.localRotation;
        public float RunLength {get;private set;}
        public override bool Walkable => Progress>=Horizontal;
        Quaternion previousTilt;
        float previousSlide;
        int motionFrame=-1;

        public CargoRamp(Transform ship,bool contacts=true):base(contacts)
        {
            Root=new GameObject("Sounder stern gate").transform;
            Root.SetParent(ship,false);
            Build();
            Pose(0,0);
        }

        public static bool InFootprint(Vector3 p) =>
            Mathf.Abs(p.x)<2.29f && p.z<=-17.10f && p.z>=-25.28f;

        public override bool Blocked(Vector3 deckFeet) =>
            InFootprint(deckFeet) && deckFeet.y<2.74f && deckFeet.y> -4.8f;

        public override bool BlocksLowering(Vector3 feet)
        {
            if(!Blocked(feet) || feet.z>=Hinge.z && feet.y>=Hinge.y-.10f) return false;
            if(!Walkable) return true;
            var local=Quaternion.Inverse(Tilt)*(feet-Hinge);
            return local.y>RunLength+.1f || local.z < -4*Step-.10f;
        }

        float SlideSpacing => (RunLength-PanelEnd)*.25f;

        static int SupportingSlide(Vector3 point,float slide)
        {
            if(point.y<0) return -1;
            for(int i=0;i<=4;i++)
            {
                // Nearer slides overlap the ones below. Only the first
                // exposed tread in the stack can be supporting the boots.
                if(point.y>PanelEnd+i*slide) continue;
                return Mathf.Abs(point.x)<=HalfSpan(i) && Mathf.Abs(point.z+i*Step)<=.115f ? i : -1;
            }
            return -1;
        }

        internal override bool IsRider(Vector3 feet) => Walkable && !disposed &&
            SupportingSlide(Quaternion.Inverse(Tilt)*(feet-Hinge),SlideSpacing)>=0;

        internal override bool IsTread(in RaycastHit hit) => Walkable && !disposed &&
            hit.transform.IsChildOf(walk) && Vector3.Dot(hit.normal,walk.forward)>.995f;

        internal override bool SupportsWheels(Collider shape) => Walkable &&
            (shape.transform.IsChildOf(walk) || shape is BoxCollider box &&
              box.transform==Root && box.center.y<0);

        // A single local walker consumes the change from the previous
        // pose. Guest poses can repeat or skip frames between packets.
        internal override bool RiderMotion(Vector3 feet,out Vector3 carry)
        {
            carry=Vector3.zero;
            int frame=motionFrame;
            motionFrame=-1;
            if(frame<0 || Time.frameCount-frame>1 || disposed) return false;
            var point=Quaternion.Inverse(previousTilt)*(feet-Hinge);
            int slide=SupportingSlide(point,previousSlide);
            if(slide<0) return false;
            point.z=-slide*Step;
            var old=previousTilt*point;
            point.y+=slide*(SlideSpacing-previousSlide);
            carry=Tilt*point-old;
            return carry.sqrMagnitude>1e-12f;
        }

        public static bool WithinReach(Vector3 eye) =>
            (eye.z>Hinge.z?eye-InsideButton:eye-OutsideButton).sqrMagnitude<=Reach*Reach;

        public override bool Aim(Ray ray)
        {
            if(!contacts || disposed || !Root.gameObject.activeInHierarchy) return false;
            var eye=Root.InverseTransformPoint(ray.origin);
            if(!WithinReach(eye)) return false;
            bool inside=eye.z>Hinge.z;
            var to=Root.TransformPoint(inside?InsideButton:OutsideButton)-ray.origin;
            float along=Vector3.Dot(to,ray.direction);
            if(along<=0 || (to-ray.direction*along).sqrMagnitude>.185f*.185f) return false;
            return !Physics.Raycast(ray.origin,to.normalized,to.magnitude-.02f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        internal override void LightWork(bool deck)
        {
            bool beam=Aperture>.7f && deck;
            if(!work || work.enabled==beam) return;
            work.enabled=beam;
            lenses.sharedMaterial=FreightCase.Palette[beam?7:Chrome];
        }

        static float Phase(float progress,float a,float b) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,progress));

        // Another crew's ramp is known only by these two replicated numbers.
        internal static Vector3 TipAt(float progress,float slope,out Quaternion tilt,out float run)
        {
            tilt=Quaternion.Euler(-90*Phase(progress,.11f,Horizontal)-slope*Phase(progress,.79f,1),0,0);
            run=Run-4*Stroke*(1-Phase(progress,.50f,.91f));
            return Hinge+tilt*new Vector3(0,run,-4*Step);
        }

        public override void Pose(float progress,float slopeDegrees)
        {
            if(disposed || !float.IsFinite(progress) || !float.IsFinite(slopeDegrees)) return;
            if(signal>=0 && Progress==progress && SlopeDegrees==slopeDegrees) return;
            motionFrame=Walkable && progress>Progress ? Time.frameCount : -1;
            previousTilt=Tilt;
            previousSlide=SlideSpacing;
            Progress=Mathf.Clamp01(progress);
            SlopeDegrees=Mathf.Clamp(slopeDegrees,Highest,Lowest);
            float cap=Phase(Progress,0,.30f);
            Tip=TipAt(Progress,SlopeDegrees,out var tilt,out float run);
            Tilt=tilt;
            RunLength=run;
            Aperture=.33f*cap+.67f*Phase(Progress,.11f,Horizontal);
            Apply(Tilt,cap,Phase(Progress,.50f,.91f));
        }

        private protected override void Release()
        {
            Teardown();
            if(Root) UnityEngine.Object.Destroy(Root.gameObject);
        }
    }
}
