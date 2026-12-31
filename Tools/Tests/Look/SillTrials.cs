using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // crash-sill: out through the side door of a tilted wreck and back in with W, Shift and
    // Space alone. The place of the eye is read in every frame. A step longer than legs allow
    // or a frame in which somebody else moves the pilot fails. A number names one tilt, up
    // or down one side, run only runs, press also takes every offer to climb with E, and
    // film takes a picture at the sill and one outside.
    public static partial class CrashChecks
    {
        static IEnumerator Sill(Expedition e,Camera shoot,Predicate<string> has)
        {
            if(!Find("soil",0,out double x,out double z)) { Judge(false,"crash-sill found no soil"); yield break; }
            float pace=30;
            foreach(int speed in new[]{15,45,60}) if(has("v"+speed)) pace=speed;
            float prior=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/60;
            foreach(int tilt in new[]{10,20,35,90,180})
            foreach(bool high in new[]{false,true})
            foreach(bool run in new[]{false,true})
            {
                bool named=Array.Exists(new[]{"10","20","35","90","180"},w=>has(w));
                if(named && !has(tilt.ToString()) || has("up") && !high || has("down") && high || has("run") && !run) continue;
                ImpactField.Reset();
                GroundLog.Reset();
                Call(e,"RequestHatch",false);
                yield return Drop(e,x,z,pace,0,80,(high ? tilt : -tilt)*e.Hull.Entry.Out);
                yield return Wait(.4f);
                Call(e,"SetStation",Expedition.Station.Walking);
                yield return Wait(.3f);
                float seal=e.Hull.Entry.Seal;
                Put(e,Door(e,seal-.75f,e.steps.Overturned ? 1.95f : .05f),90*e.Hull.Entry.Out,4);
                yield return Wait(.3f);
                Toward(e,Door(e,seal,1.1f));
                yield return null;
                yield return null;
                string offered=e.Prompt;
                yield return Tap(Key.E);
                for(int i=0;i<300 && e.HatchAperture<.98f;i++) yield return null;
                yield return Wait(.5f);
                string label=$"crash-sill {e.Hull.Name} {tilt} {(high ? "up" : "down")} {(run ? "run" : "walk")}";
                Debug.Log($"LOOK {label} rests at {e.Rotation.eulerAngles:F0} embedded {e.Local.Embedded} offered '{offered}' cover {e.HatchCover:F2} door {e.HatchAperture:F2} buried {e.Local.Buried:P0} parked {e.steps.Parked} '{e.Prompt}' '{e.Message}'");
                bool film=has("film");
                yield return Cross(e,shoot,label,true,run,has("press"),film);
                if(e.Outside) yield return Cross(e,shoot,label,false,run,has("press"),film);
                Keys();
            }
            Time.captureDeltaTime=prior;
        }

        static IEnumerator Cross(Expedition e,Camera shoot,string label,bool leaving,bool run,bool press,bool film)
        {
            var eyes=e.eyes.transform;
            label+=leaving ? " out" : " in";
            // Where the way ends: clear of the hull, or a good step inside the door.
            float seal=e.Hull.Entry.Seal;
            // Under a downward door the hollow itself is the landing. Look back up and
            // press Space there, before walking away into the tunnel.
            bool underneath=e.steps.WalkedThrough && Vector3.Dot(e.Hull.Side.Out,e.Feet.LocalUp)<-.6f && !e.steps.Overturned;
            bool There() => leaving ? e.Outside && e.Feet.Grounded && (underneath
                ? e.transform.position.x*e.Hull.Entry.Out>seal+1.45f : (e.transform.position-Door(e,seal,0)).magnitude>2.6f)
                : !e.Outside && Mathf.Abs(e.transform.position.x)<seal-.35f && e.Feet.Grounded;
            Vector3 World(Vector3 p) => e.Rotation*p;
            // What stands before him, for the log of a way that is barred.
            string Bar()
            {
                var feet=e.Feet;
                var type=typeof(Footing);
                object Of(string n) => type.GetField(n,Hidden).GetValue(feet);
                string text=FormattableString.Invariant($" leg {Of("leg")} stance {Of("stance"):F2} way");
                foreach(var p in ((GravityMotor.Hold)Of("edge")).Way) text+=p.ToString("F2");
                text+=" ground";
                for(float x=1.6f;x<3.4f;x+=.2f)
                    text+=Physics.Raycast(new Vector3(x*e.Hull.Entry.Out,1.95f,e.Hull.Entry.Z),Vector3.down,out var hit,4) ? FormattableString.Invariant($" {x:F1}:{hit.point.y:F2}{(GroundBed.Terrain(hit.collider) ? "" : hit.collider.name)}") : " -";
                var p0=e.transform.position;
                foreach(var c in Physics.OverlapCapsule(p0+.35f*Vector3.up,p0+.95f*Vector3.up,.36f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) text+=" ["+c.name+"]";
                foreach(float y in new[]{.1f,.5f,.9f,1.3f,1.7f})
                    if(Physics.Raycast(new Vector3(p0.x,y,p0.z),e.Hull.Side.Out,out var hit,2)) text+=FormattableString.Invariant($" ahead {y:F1}:{hit.distance:F2} {hit.collider.name}");
                return text;
            }
            // A head turns no faster than this, also when down changes under it.
            void Aim(Vector3 at)
            {
                var field=typeof(Expedition).GetField("yaw",Hidden);
                float was=(float)field.GetValue(e);
                Toward(e,at);
                field.SetValue(e,Mathf.MoveTowardsAngle(was,(float)field.GetValue(e),240*Time.deltaTime));
            }
            // The turn of the head at the start is the trial's own.
            Toward(e,Door(e,leaving ? seal+2 : seal-.6f,1.1f));
            yield return Wait(.2f);
            var eye=World(eyes.position);
            var upright=e.Rotation*(e.Feet.Stance*Vector3.up);
            var stood=e.transform.position;
            float far=0,tip=0,still=0,start=Time.time;
            int moved=0,jumps=0,spaces=0,frames=0,shown=0;
            string worst="",trace="";
            bool space=false,tapped=false;
            bool dig=leaving && (e.HatchCover>.25f || e.Prompt.Contains("Dig a way")), digging=false, barred=false;
            var digger=dig ? e.StartCoroutine(Dug()) : null;
            IEnumerator Dug() { digging=true; yield return Hose(e,9,()=>e.Outside && Under(e) is >-.4f); digging=false; }
            while(Time.time-start<(dig ? 15 : 6) && !There())
            {
                var up=e.Feet.LocalUp;
                var way=Vector3.ProjectOnPlane(e.Hull.Side.Out,up).normalized;
                if(digging) {}
                else if(leaving) Aim(e.Outside ? eyes.position+3*way-.2f*up : Door(e,seal+2,1.2f));
                else Aim(Door(e,seal-.6f,1.1f));
                // Held up he pulls himself over the edge.
                still=(e.transform.position-stood).magnitude>.12f ? 0 : still+Time.deltaTime;
                if(still==0) stood=e.transform.position;
                bool pull=underneath && !leaving;
                bool wasSpace=space;
                space=pull ? e.Feet.EdgeInReach && e.Feet.Grounded : still>.6f && frames%30<3;
                if(space && !wasSpace) spaces++;
                bool offer=press && !tapped && e.Prompt.Contains("Climb") && e.Prompt.StartsWith("E ",StringComparison.Ordinal);
                tapped=offer;
                if(digging) {}
                else if(pull) { if(space) Keys(Key.Space); else Keys(); }
                else if(offer) Keys(Key.W,Key.E);
                else if(space && run) Keys(Key.W,Key.LeftShift,Key.Space);
                else if(space) Keys(Key.W,Key.Space);
                else if(run) Keys(Key.W,Key.LeftShift);
                else Keys(Key.W);
                bool was=e.Outside;
                yield return new WaitForEndOfFrame();
                frames++;
                var now=World(eyes.position);
                var stance=e.Rotation*(e.Feet.Stance*Vector3.up);
                float step=(now-eye).magnitude,turn=Vector3.Angle(upright,stance);
                (eye,upright)=(now,stance);
                far=Mathf.Max(far,step);
                tip=Mathf.Max(tip,turn);
                if(e.ChangingSeat) moved++;
                // Nobody runs faster than 7 m/s, down a stair that is 10 along it. A fall has its own pace on top.
                float legs=(10+Mathf.Abs(e.Feet.VerticalSpeed))*Time.deltaTime+.02f;
                if(step>legs || turn>6)
                {
                    jumps++;
                    if(worst.Length<500) worst+=FormattableString.Invariant($" [{step*100:F0} cm {turn:F0} deg at {e.transform.position:F2} {(e.ChangingSeat ? "carried" : "own feet")}]");
                }
                if(frames%20==0 && trace.Length<1400 || was!=e.Outside) trace+=FormattableString.Invariant($" {Time.time-start:F1}s {(e.Outside ? "o" : "i")}{(e.Feet.Grounded ? "g" : "a")}{e.transform.position:F2}");
                if(!barred && still>1.5f && !digging) { barred=true; Debug.Log($"LOOK {label} barred at {e.transform.position:F2}{Bar()}"); }
                if(frames==600 || digging && frames==200) Debug.Log($"LOOK {label} after {frames} frames holds {e.Pack.Function} digging {digging} records {GroundLog.Order.Count} at {e.transform.position:F2} '{e.Prompt}'");
                if(film && was!=e.Outside && shown++<1) yield return shoot(label.Replace(' ','-')+"-sill",eyes.position,eyes.position+eyes.forward,eyes.up,64);
            }
            if(digger!=null) e.StopCoroutine(digger);
            Mouse(false);
            Keys();
            yield return Wait(.4f);
            if(film) yield return shoot(label.Replace(' ','-')+"-end",eyes.position,eyes.position+eyes.forward,eyes.up,64);
            Debug.Log($"LOOK {label} way{trace}");
            Judge(There() && jumps==0 && moved==0,FormattableString.Invariant($"{label}: {(There() ? "through" : "NOT through")} in {Time.time-start-.4f:F1} s, ends at {e.transform.position:F2}, longest step {far*100:F0} cm, most tilt of the view {tip:F1} deg in a frame, {jumps} jumps, carried in {moved} frames, {spaces} Space, says '{e.Prompt}' '{e.Message}'.{worst}"));
        }
    }
}
