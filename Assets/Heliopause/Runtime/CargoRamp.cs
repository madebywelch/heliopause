using System;
using UnityEngine;

namespace Heliopause
{
    // The pressure leaf is also the first tread. All sections are expressed
    // in the stationary deck frame, including remote and preview instances.
    public sealed partial class CargoRamp : IDisposable
    {
        public static readonly Vector3 Hinge = new(0,.02f,-17.60f);
        public static readonly Vector3 InsideButton = new(2.079f,1.20f,-16.94f);
        public static readonly Vector3 OutsideButton = new(2.404f,.25f,-17.701f);
        const float Duration=4.5f, Run=7.28f, Step=.041f, Stroke=1.38f, Reach=2.9f;
        const float Horizontal=.54f, PanelStart=.064f, PanelEnd=Run-4*Stroke;
        static float HalfSpan(int panel) => 1.918f-panel*.0325f;
        public Transform Root {get;}
        public float Progress {get;private set;}
        public float Aperture {get;private set;}
        // Degrees below the deck, from the steepest climb to the steepest descent.
        internal const float Highest=-28, Lowest=35;
        public float SlopeDegrees {get;private set;}
        public Vector3 Tip {get;private set;}
        public Quaternion Tilt {get;private set;}
        public Quaternion HoodTilt => top.localRotation;
        public float RunLength {get;private set;}
        public bool Safe => Progress==0;
        public bool Open => Progress==1;
        public bool Moving => !Safe && !Open;
        public bool Walkable => Progress>=Horizontal;
        readonly bool contacts;
        bool disposed;
        Quaternion previousTilt;
        float previousSlide;
        int motionFrame=-1;
        // The struts have moved the deck since the toe was fitted.
        bool shifted;
        float fitted;
        bool measured;

        public CargoRamp(Transform ship,bool contacts=true)
        {
            this.contacts=contacts;
            Root=new GameObject("Sounder stern gate").transform;
            Root.SetParent(ship,false);
            Build();
            Pose(0,0);
        }

        public static bool InFootprint(Vector3 p) =>
            Mathf.Abs(p.x)<2.29f && p.z<=-17.10f && p.z>=-25.28f;

        public bool Blocked(Vector3 deckFeet) =>
            InFootprint(deckFeet) && deckFeet.y<2.74f && deckFeet.y> -4.8f;

        // Opening moves away from the hold. A passenger waiting against
        // the gate or riding on top is safe. Anyone underneath stops it.
        public bool BlocksLowering(Vector3 feet)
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

        internal bool IsRider(Vector3 feet) => Walkable && !disposed &&
            SupportingSlide(Quaternion.Inverse(Tilt)*(feet-Hinge),SlideSpacing)>=0;

        internal bool IsTread(in RaycastHit hit) => Walkable && !disposed &&
            hit.transform.IsChildOf(walk) && Vector3.Dot(hit.normal,walk.forward)>.995f;

        internal bool SupportsWheels(Collider shape) => Walkable &&
            (shape.transform.IsChildOf(walk) || shape is BoxCollider box &&
              box.transform==Root && box.center.y<0);

        // A single local walker consumes the change from the previous
        // pose. Guest poses can repeat or skip frames between packets.
        internal bool RiderMotion(Vector3 feet,out Vector3 carry)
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

        public bool Aim(Ray ray)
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

        // Only something solid in the way keeps it shut. Anywhere but on settled
        // ground the slides run out level with the deck.
        public bool CanDeploy(Expedition game)
        {
            if(disposed || !contacts || game.Lost || game.AtTitle) return false;
            if(!Safe) return true;
            if(!Fit(out float slope,!game.FreightLanded)) return false;
            SlopeDegrees=slope;
            return true;
        }

        internal void LightWork(bool deck)
        {
            bool beam=Aperture>.7f && deck;
            if(!work || work.enabled==beam) return;
            work.enabled=beam;
            lenses.sharedMaterial=FreightCase.Palette[beam?7:Chrome];
        }

        public void Tick(Expedition game,float dt,bool requested)
        {
            if(disposed || !(dt>0) || !float.IsFinite(dt)) return;
            float target=requested?1:0;
            if(Progress!=target)
            {
                bool occupied=requested
                    ? BlocksLowering(game.transform.position) || game.Crew?.RampSweepBlocked==true
                    : InUse(game);
                // Hold the gate until the struts stop moving, then measure.
                if(!occupied && (!requested || !Safe || game.Local.Settled && CanDeploy(game)))
                    Pose(Mathf.MoveTowards(Progress,target,dt/Duration),SlopeDegrees);
                (fitted,measured)=(SlopeDegrees,true);
            }
            if(Safe) shifted=false;
            else if(!game.Local.Settled || game.Aloft) shifted=true;
            // Freight changes the ride height. Follow it with the toe once
            // the deck is still and nobody is on or under the ramp. One that was open
            // in the air comes down level and finds the ground the same way.
            if(Open && requested && measured && game.FreightLanded && game.Local.Settled &&
                (shifted || fitted!=SlopeDegrees) && !InUse(game))
            {
                if(shifted) fitted=Fit(out float slope) ? slope : SlopeDegrees;
                shifted=false;
                Pose(Progress,Mathf.MoveTowards(SlopeDegrees,fitted,2*dt));
            }
            // Held out into the stream it shivers, unless somebody stands on it.
            else if(Open && requested && game.Aloft && game.Ram>.02f && !InUse(game))
                Pose(Progress,1.1f*Mathf.Min(1,game.Ram)*Mathf.Sin(Time.time*17)*Mathf.Sin(Time.time*5.3f+1));
            LightWork(!Safe && game.systems.IsOn("Deck"));
            Bed(game,game.FreightLanded,dt);
        }

        static float Phase(float progress,float a,float b) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,progress));

        // Another crew's ramp is known only by these two replicated numbers.
        internal static Vector3 TipAt(float progress,float slope,out Quaternion tilt,out float run)
        {
            tilt=Quaternion.Euler(-90*Phase(progress,.11f,Horizontal)-slope*Phase(progress,.79f,1),0,0);
            run=Run-4*Stroke*(1-Phase(progress,.50f,.91f));
            return Hinge+tilt*new Vector3(0,run,-4*Step);
        }

        bool InUse(Expedition game) => Blocked(game.transform.position) ||
            game.Crew?.RampBlocked==true || game.VehicleOnRamp;

        public void Pose(float progress,float slopeDegrees)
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

        public void Dispose()
        {
            if(disposed) return;
            disposed=true;
            Teardown();
            if(Root) UnityEngine.Object.Destroy(Root.gameObject);
        }
    }
}
