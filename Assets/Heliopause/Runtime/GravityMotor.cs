using UnityEngine;

namespace Heliopause
{
    // CharacterController assumes Y-up. On a capsized vessel the scenery is
    // still ship-relative, so sweep the same walking capsule along gravity.
    internal sealed partial class GravityMotor
    {
        // Three faces meet at every corner of a box, and however a ship lies one
        // of them is no steeper than 55 degrees. Boots that hold on to 60 always
        // find a foothold on a hull.
        internal const float Skin=.007f;
        const float Walkable=.70f, StairLimit=.45f, HullLimit=.5f;
        readonly Expedition game;
        readonly CharacterController capsule;
        readonly Transform body, ship;
        Vector3 Up => body.up;
        float Radius => capsule.radius;
        float Height => capsule.height;

        public GravityMotor(CharacterController capsule,Expedition game)
        {
            this.capsule=capsule;
            this.game=game;
            body=capsule.transform;
            ship=game.Model ? game.Model.transform.parent.Find(KestrelWalk.StructureName) : null;
        }

        public static Quaternion Level(Vector3 up)
        {
            var nose=Vector3.ProjectOnPlane(Vector3.forward,up);
            if(nose.sqrMagnitude<.0001f) nose=Vector3.Cross(Vector3.right,up);
            return Quaternion.LookRotation(nose,up);
        }

        public bool CeilingExit(Vector3 up,bool starboard,out Vector3 feet)
        {
            // Stand just aft of the chair in the clear part of the aisle.
            // A rolled hull can put the head closer to a console than the feet.
            for(int i=0;i<6;i++)
            {
                float x=i<2 ? 0 : (starboard==(i%2==0) ? .29f : -.29f);
                bool forward=i is 0 or 2 or 3;
                var ceiling=Fleet.Active.Deck is ShipType.Layout deck ? new Vector3(x,deck.Overhead,forward ? deck.HelmExit.z : deck.Aft)
                                            : new Vector3(x,2.26f,forward ? 1.36f : .85f);
                var start=ceiling+up*.67f;
                if(!Physics.SphereCast(start,Radius,-up,out var hit,.72f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    hit.collider.name!="Cabin overhead" || Vector3.Dot(hit.normal,up)<Walkable) continue;
                feet=start-up*(hit.distance+Radius-2*Skin);
                if(!Physics.CheckCapsule(feet+up*Radius,feet+up*(Height-Radius),Radius,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return true;
            }
            feet=default;
            return false;
        }

        bool Sweep(Vector3 feet,Vector3 direction,float length,out RaycastHit hit) =>
            Physics.CapsuleCast(feet+Up*Radius,feet+Up*(Height-Radius),Radius,direction,out hit,
                length+Skin,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);

        // The boarding flight has physical treads but a smooth contact plane.
        // A failed leg can bank it past the normal slope limit. Only count
        // the top faces of the deployed steps, never a rail or an uphill wall.
        internal bool WalkableFace(in RaycastHit hit)
        {
            float slope=Vector3.Dot(hit.normal,Up);
            return slope>=Walkable || slope>=HullLimit && Hull(hit.collider) || slope>=StairLimit &&
                (game.steps.IsTread(hit) || game.ObservedRamp?.IsTread(hit)==true);
        }

        // The plates of a ship, from outside. Aboard the usual limits hold.
        internal bool Hull(Collider shape) => game.Outside && shape is BoxCollider && ShipPart(shape);

        bool ShipPart(Collider shape) => ship &&
            (shape.transform.IsChildOf(ship) || game.Model.Rig is ShipRig rig && shape.transform.IsChildOf(rig.Root));

        // The engine arms meet Swift's sides at right angles. A straight slide
        // into that corner loses both components of the stride. Round the arm
        // with the remaining stride, still subject to the ordinary collision sweep.
        internal Vector3 AlongSwift(Vector3 step,Vector3 desired)
        {
            var p=body.position;
            if(game.ObservedHull!=ShipType.Swift) return step;
            // Under the stern cover the shoulders flare out towards the centre.
            // Follow the flare until the boots clear the lip, then cross it.
            if(p.y is >-1.5f and <0 && p.z is >-4.95f and <-4.1f && Mathf.Abs(p.x)<1.25f &&
                desired.x*p.x<0 && Mathf.Abs(desired.x)>Mathf.Abs(desired.z) &&
                step.x*p.x<0 && game.Feet.Crouched)
            {
                float aft=Mathf.Clamp(p.z+4.85f,0,Mathf.Abs(step.x));
                return Vector3.ProjectOnPlane(new Vector3(step.x,0,Mathf.Min(step.z,-aft)),Up)
                    .normalized*step.magnitude;
            }
            // At the outer corner of the bottom tread, alternating between
            // rounding an engine arm and pressing into the stair walks in place.
            // Take the crosswise part of an approach until both boots line up.
            if(game.SideHatchOpen && desired.x<0 && desired.z*p.z<0 && Mathf.Abs(desired.z)>-.35f*desired.x &&
                Mathf.Abs(p.z) is >.5f and <1f && p.x>game.steps.RampTip.x+.14f &&
                game.steps.Steep(new Vector3(p.x,p.y,0)))
                return Vector3.ProjectOnPlane(Vector3.forward*step.z,Up);
            if(Mathf.Abs(step.z)<=Mathf.Abs(step.x) ||
                Mathf.Abs(p.x) is <1.8f or >3f || Mathf.Abs(p.z)>4.5f || p.y>0) return step;
            var along=Vector3.ProjectOnPlane(Vector3.forward*Mathf.Sign(step.z),Up).normalized;
            // Landing under the fore arm, an inward stride can undo the last
            // step around it whenever the probe just clears the yoke.
            if(p.y> -1.5f && p.z is >1.2f and <2f && Mathf.Abs(p.x)<2.65f && desired.z>0 &&
                step.z>0 && step.x*p.x<0 && game.Feet.Crouched)
                step=along*step.magnitude;
            // Leave the floor and the wall beside the shoulder out of the probe.
            if(!Physics.CapsuleCast(p+Up*(Radius+.1f),p+Up*(Height-Radius),Radius-.025f,along,out var hit,
                Radius+step.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                Vector3.Dot(hit.normal,along)>-.35f || !ShipPart(hit.collider)) return step;
            var away=Vector3.ProjectOnPlane(Vector3.right*Mathf.Sign(p.x),Up).normalized;
            return (away+along*Mathf.Clamp01(hit.distance/Radius)).normalized*step.magnitude;
        }

        // How fast a suit slips down a face that is too steep to stand on.
        internal bool Slipping {get; private set;}
        internal const float SlipSpeed=4;

        // A ship that settles, or a pilot who stands up under a wing, can leave
        // the suit inside a plate. Sweeps miss the shape they start in, so it
        // would sink through the hull. Push it out the shortest way, all of it at
        // once: a step down would miss the plate and snap to whatever lies below.
        readonly Collider[] touching=new Collider[32];
        public void PushOut(bool buildersOnly=false)
        {
            float slack=buildersOnly?0:.002f;
            for(int turn=0;turn<6;turn++)
            {
                var low=body.position+Up*Radius;
                var high=body.position+Up*(Height-Radius);
                int count=Physics.OverlapCapsuleNonAlloc(low,high,Radius-slack,touching,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                float deepest=slack;
                var way=Vector3.zero;
                for(int i=0;i<count;i++)
                {
                    if(touching[i] is not BoxCollider box) continue;
                    bool sail=!buildersOnly && game.Home?.Sail(box)==true;
                    if(buildersOnly)
                    {
                        // Plate stacks also belong to the yard, but have no robot.
                        if(!game.Home.Robotic(box,out var yard,out _) || yard==null) continue;
                    }
                    else if(!sail && !Hull(box)) continue;
                    var out_=Escape(box,low,high,Radius);
                    // A turning solar panel must never press anybody into the ground.
                    if(sail && Vector3.Dot(out_,Up)<0) out_=Vector3.ProjectOnPlane(out_,Up);
                    if(out_.magnitude>deepest) (deepest,way)=(out_.magnitude,out_);
                }
                if(way==Vector3.zero) return;
                body.position+=way*(1+.5f*Skin/deepest);
            }
        }

        // The shortest move that takes a capsule out of a box. Unity's own answer
        // needs a second collider that is switched on.
        internal static Vector3 Escape(BoxCollider box,Vector3 low,Vector3 high,float radius)
        {
            var frame=box.transform;
            Vector3 half=box.size*.5f, a=frame.InverseTransformPoint(low)-box.center, b=frame.InverseTransformPoint(high)-box.center;
            // The gap along the axis of the capsule has one lowest place.
            Vector3 Gap(float t)
            {
                var p=Vector3.Lerp(a,b,t);
                return p-Vector3.Max(-half,Vector3.Min(half,p));
            }
            float from=0,to=1;
            for(int i=0;i<24;i++)
            {
                float left=Mathf.Lerp(from,to,1/3f), right=Mathf.Lerp(from,to,2/3f);
                if(Gap(left).sqrMagnitude<=Gap(right).sqrMagnitude) to=right; else from=left;
            }
            var gap=Gap((from+to)*.5f);
            float distance=gap.magnitude;
            if(distance>=radius) return Vector3.zero;
            if(distance>1e-4f) return frame.TransformDirection(gap*((radius-distance)/distance));
            // The axis itself runs through the box: out by the nearest of its six sides.
            float least=float.MaxValue;
            var way=Vector3.zero;
            for(int k=0;k<3;k++)
            {
                float up=half[k]-Mathf.Min(a[k],b[k])+radius, down=half[k]+Mathf.Max(a[k],b[k])+radius;
                if(up<least) { least=up; way=Vector3.zero; way[k]=up; }
                if(down<least) { least=down; way=Vector3.zero; way[k]=-down; }
            }
            return frame.TransformDirection(way);
        }

        // The top edge that a pilot in front of a plate can pull up onto.
        public bool Ledge(Vector3 way,float reach,float standing,out Vector3 landing)
        {
            landing=default;
            way=Vector3.ProjectOnPlane(way,Up).normalized;
            if(way==Vector3.zero) return false;
            var feet=body.position;
            for(float ahead=Radius+.1f;ahead<Radius+.75f;ahead+=.1f)
            {
                if(!Physics.Raycast(feet+way*ahead+Up*(reach+.1f),-Up,out var top,reach-.35f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || !Hull(top.collider) || !WalkableFace(top)) continue;
                // The rounded foot of the capsule rests higher on a slope.
                landing=top.point+Up*(Radius*(1/Vector3.Dot(top.normal,Up)-1)+2*Skin);
                float rise=Vector3.Dot(landing-feet,Up);
                if(rise>reach) continue;
                // Up along the plate, then over the lip in front.
                if(!Clear(landing,standing) || Sweep(feet+Up*Skin,Up,rise+.12f,out _) ||
                    Sweep(feet+Up*(rise+.1f),way,ahead,out _)) continue;
                return true;
            }
            return false;
        }

        bool Clear(Vector3 feet,float height) => !Physics.CheckCapsule(feet+Up*(Radius+Skin),feet+Up*(height-Radius),Radius-Skin,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);

        // Turning the standing capsule from deck-up to gravity-up at the
        // hatch can bury its lower sphere in the sill. Sweeps starting
        // inside a collider miss it, so seat the sphere from above once.
        public void Settle(float height)
        {
            var start=body.position+Up*height;
            if(Sweep(start,-Up,height,out var hit) && WalkableFace(hit))
                body.position=start-Up*Mathf.Max(0,hit.distance-Skin);
        }

        // Ascend no farther than the normal step height. Both the head arc and
        // the descent have to be clear. This covers the 23 cm hatch lintel.
        bool Step(ref Vector3 feet,Vector3 delta,float height)
        {
            if(height<=0) return false;
            // A low overhead limits the lift, not the entire stride. Sweep
            // the full capsule at that clearance before accepting the step.
            if(Sweep(feet,Up,height,out var ceiling))
            {
                height=ceiling.distance-Skin;
                if(height<=Skin) return false;
            }
            var high=feet+Up*height;
            if(Sweep(high,delta.normalized,delta.magnitude,out var overhead))
            {
                // A banked doorway can be lower at the far end of the stride.
                // Keep the head below that plane and sweep the whole capsule again.
                float down=Vector3.Dot(overhead.normal,-Up);
                if(down<=0 || !game.steps.AtSill(feet)) return false;
                height-=Skin+Mathf.Max(0,-Vector3.Dot(delta,overhead.normal))/down;
                if(height<=Skin) return false;
                high=feet+Up*height;
                if(Sweep(high,delta.normalized,delta.magnitude,out _)) return false;
            }
            high+=delta;
            if(!Sweep(high,-Up,height+.025f,out var support)) return false;
            if(!WalkableFace(support) && !Hull(support.collider))
            {
                // Until the toe rolls onto a walkable normal the lower tread must
                // stay in reach. Allow for skin at both contacts. Mount takes taller edges.
                float toe=Radius*(1-Walkable)-2*Skin;
                if(Vector3.Dot(support.point-high,Up)>toe) return false;
                // A wall that leans away has no top just behind its edge.
                if(!Physics.Raycast(support.point+delta.normalized*.03f+Up*.06f,-Up,
                    out var top,.12f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || !WalkableFace(top)) return false;
            }
            feet=high-Up*Mathf.Max(0,support.distance-Skin);
            return true;
        }

        bool Supported(Vector3 feet,in RaycastHit hit,float stepHeight)
        {
            if(WalkableFace(hit)) return true;
            // Across the convex sill the capsule still touches the upper edge
            // while its centre is over the next tread. A sphere tangent to a
            // slope stands radius / cos(angle) above the centreline contact.
            float clearance=Radius*(1/StairLimit-1)+Skin;
            if(stepHeight<=0 || Vector3.Dot(hit.normal,Up)<=0 || !Physics.Raycast(feet+Up*Skin,-Up,out var tread,
                Mathf.Max(stepHeight,clearance)+Skin,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !WalkableFace(tread)) return false;
            float gap=Radius*(1/Vector3.Dot(tread.normal,Up)-1)+Skin;
            return tread.distance<=Mathf.Max(stepHeight,gap)+Skin;
        }

        public CollisionFlags Move(Vector3 step,float rise,float stepHeight)
        {
            var feet=body.position;
            var flags=CollisionFlags.None;
            // The tilted capsule can touch the post at shoulder height as the
            // upper tread lifts its toe. Keep a shoulder clear while crossing
            // the sill, before those two contacts pinch a short stride.
            if(stepHeight>0 && Mathf.Abs(step.x)>Mathf.Abs(step.z) && game.ObservedHull==ShipType.Swift &&
                game.SideHatchOpen && game.steps.AtSill(feet) && Mathf.Abs(feet.z)>Radius)
            {
                var inward=Vector3.ProjectOnPlane(Vector3.back*Mathf.Sign(feet.z),Up).normalized;
                float clearance=Mathf.Min(Mathf.Abs(feet.z)-Radius,.35f*Mathf.Abs(step.x));
                float correction=clearance-Vector3.Dot(step,inward);
                if(correction>0) step=(step+inward*correction).normalized*step.magnitude;
            }
            // The ground met by this step. Ground, plate and ground again take
            // three turns before the stride along them is made.
            var ground=Vector3.zero;
            for(int i=0;i<4 && step.sqrMagnitude>1e-10f;i++)
            {
                float length=step.magnitude;
                var direction=step/length;
                float free=length;
                bool slope=false;
                if(Sweep(feet,direction,length+8*Skin,out var wall))
                {
                    // Somebody who brushes along a wall comes nearer by less than the
                    // margin with every step. Keep half of it square to the wall, or
                    // the capsule ends up inside, where no sweep finds the floor.
                    // Boots that leave a hillside or land on it meet it as ground too. Taken
                    // for a wall it would turn a jump along the hill.
                    slope=stepHeight>0 ? WalkableFace(wall) : Vector3.Dot(wall.normal,Up)>=Walkable;
                    float margin=slope ? Skin : Mathf.Max(Skin,.5f*Skin/Mathf.Max(.06f,-Vector3.Dot(direction,wall.normal)));
                    free=Mathf.Max(0,wall.distance-margin);
                }
                if(free>=length)
                {
                    feet+=step;
                    break;
                }
                if(!slope && Step(ref feet,step,stepHeight)) break;
                feet+=direction*free;
                if(slope)
                {
                    // Lift along gravity without deflecting the walker sideways
                    // across a banked ramp. Keep speed along the walking surface.
                    ground=wall.normal;
                    var tangent=direction-Up*(Vector3.Dot(direction,wall.normal)/Vector3.Dot(Up,wall.normal));
                    step=tangent.normalized*(length-free);
                }
                else
                {
                    flags|=CollisionFlags.Sides;
                    // Beside a ship on a slope her plates lean over him. Sliding down
                    // such a plate ends in the ground, which sends him back into it, and
                    // he stands still. Follow the line where the two meet.
                    bool leans=Vector3.Dot(wall.normal,Up)<0;
                    var crease=leans ? Vector3.Cross(ground,wall.normal).normalized : Vector3.zero;
                    if(crease!=Vector3.zero) { step=Vector3.Project(direction*(length-free),crease); continue; }
                    var face=Hull(wall.collider) && !leans ? Vector3.zero : Vector3.ProjectOnPlane(wall.normal,Up);
                    step=Vector3.ProjectOnPlane(direction*(length-free),face.sqrMagnitude>.01f ? face.normalized : wall.normal);
                }
            }
            bool falling=rise<=0;
            var vertical=falling ? -Up : Up;
            float dy=Mathf.Abs(rise);
            Slipping=false;
            // A centre ray can miss the tread beneath the rounded capsule on
            // a steep descent. Snap only grounded steps to reachable support.
            // An uphill stride can put the boots just inside a plate. Start
            // above that overlap and keep the same reach below the feet.
            float lift=falling && stepHeight>0 ? 2*Skin : 0;
            float reach=falling ? Mathf.Max(stepHeight,dy) : dy;
            if(Sweep(feet+Up*lift,vertical,reach+lift,out var hit))
            {
                float contact=hit.distance-lift-Skin;
                if(contact<0)
                {
                    if(lift>0 && WalkableFace(hit) && !Sweep(feet,Up,-contact,out _))
                        feet-=Up*contact;
                    contact=0;
                }
                if(!falling) flags|=CollisionFlags.Above;
                else if(Supported(feet+vertical*contact,hit,stepHeight)) flags|=CollisionFlags.Below;
                float left=dy-contact;
                dy=(flags&CollisionFlags.Below)!=0 ? contact : Mathf.Min(contact,dy);
                if(falling && left>0 && (flags&CollisionFlags.Below)==0)
                {
                    feet+=vertical*dy;
                    body.position=Slip(feet,left,hit.normal,stepHeight,ref flags);
                    return flags;
                }
            }
            body.position=feet+vertical*dy;
            return flags;
        }

        // Too steep to stand on: slide down the face. Two faces that meet in a
        // groove hold the suit, and that counts as standing.
        Vector3 Slip(Vector3 feet,float length,Vector3 face,float stepHeight,ref CollisionFlags flags)
        {
            var start=feet;
            var first=face;
            float wanted=length;
            for(int i=0;i<3 && length>1e-5f;i++)
            {
                var way=Vector3.ProjectOnPlane(-Up,face);
                if(i>0)
                {
                    var groove=Vector3.Cross(first,face);
                    if(groove.sqrMagnitude>1e-4f) way=Vector3.Project(-Up,groove.normalized);
                }
                if(way.sqrMagnitude<1e-4f) break;
                float slope=way.magnitude;
                way/=slope;
                length*=slope;
                if(!Sweep(feet,way,length,out var next)) { feet+=way*length; length=0; break; }
                float free=Mathf.Clamp(next.distance-Skin,0,length);
                feet+=way*free;
                length-=free;
                if(Supported(feet,next,stepHeight)) { flags|=CollisionFlags.Below; return feet; }
                first=face;
                face=next.normal;
            }
            if(Vector3.Dot(start-feet,Up)<wanted*.02f) flags|=CollisionFlags.Below;
            else Slipping=true;
            return feet;
        }
    }
}
