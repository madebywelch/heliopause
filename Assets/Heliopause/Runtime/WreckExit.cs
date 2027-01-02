using UnityEngine;

namespace Heliopause
{
    // Ways out of a ship that lies in the ground, and back into it. The hatch is
    // always one of them: soil against it can be dug away, a gap can be squeezed
    // through, and a line covers a drop or a wall that no staircase fits.
    public sealed partial class Expedition
    {
        internal bool AtClosedHelmDoor => focus==Use.BayDoor && !Bay.Door.Open;
        internal bool OpenHatchOffered => PointingAtDoor && !open && !Crew.VisitingHatchLocked &&
            (Aloft ? !Bleeding : steps.CanOpen);
        internal bool CloseHatchOffered => PointingAtDoor && open && !Crew.VisitingHatchLocked;
        internal bool PickupConfirmed => focus==Use.Return && CallingShip && ShipComing;
        internal bool ClimbOffered => focus==Use.ClimbIn || focus==Use.Return && !CallingShip;
        internal bool PickupOffered => focus==Use.Return && CallingShip && !ShipComing;

        Vector3 HatchSill => Model ? ObservedHull.Side.Sill : new(2.45f,.05f,-3.32f);
        Vector3 HatchHead => HatchSill+Vector3.up*1.9f;

        // The soil covers the opening when it stands above its lower edge, which
        // depends on how the ship lies.
        internal float HatchCover
        {
            get
            {
                if(!Local.Embedded) return 0;
                float sill=Local.SoilOver(Rotation,HatchSill), head=Local.SoilOver(Rotation,HatchHead);
                return Mathf.Min(sill,head)>-.9f ? Mathf.Max(sill,head) : 0;
            }
        }

        // The eyes of somebody aboard are below the level of the ground, where no rain
        // and no snow falls past an open door.
        internal bool Below => !Outside && !Exterior && Local.Embedded && Local.SoilOver(Rotation,eyes.transform.position)>0;

        // During a change of down the eyes still follow the old deck for
        // a moment. Keep the near plane above the visible bank outside the
        // hull. Inside a cabin or a dug tunnel the surface can be overhead.
        internal Vector3 ClearBank(Vector3 eye)
        {
            // The door plane is no step for the eye: the lift grows and goes at its own pace.
            // Under more earth than a stoop he stands in a doorway or a tunnel, never on top.
            float lift=BankOver(eye);
            bankLift=Mathf.MoveTowards(bankLift,lift<BankMost ? lift : 0,1.2f*Time.deltaTime);
            return eye+Feet.LocalUp*bankLift;
        }

        const float BankMost=.6f;
        float bankLift;
        float BankOver(Vector3 eye)
        {
            if(!Local.Embedded || Crew.Visiting || !Beyond(eye)) return 0;
            float lift=Local.SoilSeen(Rotation,eye)+.10f;
            if(lift<=0) return 0;
            var world=Rotation*eye;
            return GroundLedger.Gap(Latitude*OceanWorld.Radius+world.x,Local.Position.y+world.y,
                SurfaceAngle*OceanWorld.Radius+world.z) is >0 ? 0 : lift;
        }

        internal string Stuck
        {
            get
            {
                if(Seat!=Station.Helm || Lost || Crew.Visiting || InOrbit || Exterior) return "";
                if(!Local.Embedded) return "";
                if(Jacking && Local.Jacked) return "";
                if(TooHeavyToLift) return "Too heavy to lift. Unload cargo";
                if(!DriveReady) return "I   Start the engine to pull free";
                if(EngineSpool<.6f && Local.Given<=0) return "Hold Space to pull free";
                if(!Holding || !Local.Opening) return "Hold Space to pull free";
                if(Local.Given is >0 and <1) return "Rock the ship with Q and E";
                if(Boosting || PowerPercent<BoostReserve) return "";
                return Mass.AccelerationScale<.8f?"Heavy ship. Shift pulls harder":"Shift pulls harder";
            }
        }

        // A steep hold can leave a pilot standing under the lip with no way
        // to get upright on the deck. Reach through the open gate and pull
        // onto the nearest clear bit of the hold. Never pull through a closed leaf.
        bool byRamp,bySteps;
        bool ReachHold(Ray ray)
        {
            if(!Outside || !Local.Embedded || CargoRamp is not { Walkable:true } gate || Feet.OnRungs) return false;
            var sill=gate.Sill;
            var near=transform.position-sill;
            if(near.z>.25f || near.sqrMagnitude>16 || Mathf.Abs(near.x)>gate.Portal.x+1.1f ||
                near.y<-.3f || near.y>gate.Portal.y+.2f || (Rotation*Vector3.up).y>.82f) return false;
            var mouth=new Bounds(sill+Vector3.up*(gate.Portal.y*.5f),new Vector3(2*gate.Portal.x,gate.Portal.y,.1f));
            if(!mouth.IntersectRay(ray,out float distance) || distance>ReachFor(Use.ClimbIn) ||
                Physics.Raycast(ray,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            var gap=sill+Vector3.up*(gate.Portal.y*.45f);
            // A post may obscure the opening at eye level. The chest still
            // needs a clear line to the opening before the pilot can duck under.
            if(Vector3.Dot(ray.direction,(gap-ray.origin).normalized)<.45f || Local.SoilOver(Rotation,gap)>0 ||
                Physics.Linecast(transform.position+Feet.LocalUp*.65f,gap,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            focus=Use.ClimbIn;
            Prompt="E   Climb aboard through the hold";
            return true;
        }

        void PullIntoHold()
        {
            var gate=CargoRamp;
            var sill=gate.Sill;
            float half=gate.Portal.x-motor.radius-.1f;
            for(int k=0;k<9;k++)
            {
                float x=Mathf.Clamp(transform.position.x,-half,half)*(1-(k%3)*.5f);
                var at=sill+new Vector3(x,.7f,.68f+k/3*.45f);
                if(!Physics.Raycast(at,Vector3.down,out var deck,1.1f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    deck.normal.y<.7f || GroundBed.Terrain(deck.collider)) continue;
                var feet=deck.point+Vector3.up*.04f;
                var gap=sill+new Vector3(x,gate.Portal.y*.45f,-motor.radius);
                if(Beyond(feet) || Local.SoilOver(Rotation,gap)>0 ||
                    Physics.CheckCapsule(feet+Vector3.up*motor.radius,feet+Vector3.up*(Feet.StandingHeight-motor.radius),
                        motor.radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                Squeeze(feet,true,gap);
                return;
            }
            Notify("Hold blocked. Try the side door");
        }

        // When the ladder cannot reach the ground, the climb out leaves a line
        // hanging from the sill. Reach it sideways and look up at its anchor.
        // The line hangs outside the seal. Squeeze opens the door before entry.
        bool BelowSill(Ray ray,float reach)
        {
            if(!Feet.Grounded) return false;
            var up=Feet.LocalUp;
            var sill=HatchSill-ray.origin;
            float rise=Vector3.Dot(sill,up);
            if(rise<=0 || (sill-up*rise).sqrMagnitude>reach*reach) return false;
            float along=Vector3.Dot(sill,ray.direction);
            return along>0 && (sill-ray.direction*along).sqrMagnitude<.5f*.5f &&
                !Physics.Raycast(ray,along,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        bool AimWreck(Ray ray)
        {
            byRamp=bySteps=false;
            if(Hovering || Crew.Visiting && seal.enabled) return false;
            if(Outside && open && !Afloat && ObservedHull==ShipType.Swift && steps.BelowSteps(transform.position,Feet.LocalUp) &&
                HatchCover<=Passable && (!Local.Embedded || Local.SoilOver(Rotation,HatchSill)<=BankChokes))
            {
                float grasp=ReachFor(Use.ClimbIn);
                if(AtEntry(ray,grasp,grip:true) || (HatchSill-ray.origin).sqrMagnitude<=grasp*grasp && BelowSill(ray,grasp))
                {
                    focus=Use.ClimbIn;
                    Prompt="E   Climb aboard";
                    return bySteps=true;
                }
            }
            if(Crew.Visiting || !(Local.Embedded || steps.Stranded)) return false;
            if(ReachHold(ray)) return byRamp=true;
            float cover=HatchCover;
            if(steps.WalkedThrough) return AimBuried(ray,cover);
            if(Outside)
            {
                if(steps.Ready && !steps.Fallback) return false;
                float arm=ReachFor(Use.ClimbIn);
                if(!AtEntry(ray,arm) && (cover>Passable || !steps.Stranded || !BelowSill(ray,arm))) return false;
                if(cover>Passable)
                {
                    // Back in the way he came, from the hollow that he has dug.
                    if(WayDug)
                    {
                        focus=Use.ClimbIn;
                        Prompt="E   Climb aboard";
                        return true;
                    }
                    if(Vector3.Dot(ray.direction,(HatchMiddle-ray.origin).normalized)<.7f) return false;
                    Prompt=$"{cover:0.0} m of {Cover} over the side door{DigHint}";
                    return true;
                }
                focus=Use.ClimbIn;
                Prompt=HatchCrowded ? "E   Squeeze in through the gap" : "E   Climb aboard";
                return true;
            }
            // Earth that came in through the doorway may lie before the door, and it
            // stands in the frame when the door is open.
            var frame=steps.HatchBounds;
            frame.Expand(new Vector3(.8f,.1f,.1f));
            float reach=ReachFor(cover<=Passable ? Use.ClimbOut : open ? Use.Hatch : Use.Earth);
            if(!Physics.Raycast(ray,out var hit,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                hit.collider!=seal && !(GroundBed.Terrain(hit.collider) && (seal.Raycast(ray,out _,reach) || frame.Contains(hit.point)))) return false;
            if(steps.Ready && !steps.Fallback && cover<=Passable) return false;
            bool hollow=cover>Passable && open && FindHollow(out _);
            focus=cover<=Passable || hollow ? Use.ClimbOut : open ? Use.Hatch : Use.Earth;
            Prompt=hollow ? "E   Climb out" : cover>Passable ? open ? $"E   Close side door{DigHint}" : $"E   Open side door     {cover:0.0} m of {Cover} behind it" :
                HatchCrowded ? "E   Squeeze out through the gap" : "E   Climb out";
            return true;
        }

        internal bool OpenBuriedHatchOffered => focus==Use.Earth;
        internal bool ClimbOutOffered => focus==Use.ClimbOut;
        internal bool HatchBuried => HatchCover>Passable;

        const float BankChokes=.8f;

        // Only earth over the door changes what E says. A free one opens as on any landing.
        bool AimBuried(Ray ray,float cover)
        {
            // A free head above a high bank is no way out: less than a bent back is left.
            float bank=Local.Embedded ? Local.SoilOver(Rotation,HatchSill) : 0;
            if(cover<=Passable && bank>BankChokes) cover=bank;
            if(cover<=Passable) return false;
            bool dug=HatchCover>Passable ? WayDug : Hollowed(HatchSill+.45f*Vector3.up+.4f*Hull.Side.Out);
            if(Outside)
            {
                if(open || !AtEntry(ray,ReachFor(Use.Hatch))) return false;
                if(dug) return false;
                Prompt=$"{cover:0.0} m of {Cover} over the side door{DigHint}";
                return true;
            }
            if(open && ObservedHull==ShipType.Swift) return false;
            var frame=steps.HatchBounds;
            frame.Expand(new Vector3(.8f,.1f,.1f));
            float reach=ReachFor(open ? Use.Hatch : Use.Earth);
            // Over the top of the bank he still looks through the doorway that it fills.
            if(!(open && AtEntry(ray,reach)) && (!Physics.Raycast(ray,out var hit,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                hit.collider!=seal && !(GroundBed.Terrain(hit.collider) && (seal.Raycast(ray,out _,reach) || frame.Contains(hit.point))))) return false;
            focus=open ? Use.Hatch : Use.Earth;
            Prompt=open ? "E   Close side door"+(dug ? "" : DigHint) :
                dug ? "E   Open side door" : $"E   Open side door     {cover:0.0} m of {Cover} behind it";
            return true;
        }

        // The steps and the ramp are ladders while they are out. Beside a shut
        // hatch a swimmer climbs in by hand.
        bool AimLadder(Ray ray)
        {
            if(!Afloat || !Outside || Feet.OnRungs) return false;
            if(Fall.AtDoor(out boardingDeck))
            {
                focus=Use.Return;
                Prompt="E   Climb aboard";
                return true;
            }
            // The rungs under an open door are climbed like any others.
            if(steps.Laddered && HatchRequested && !Fall.Afoot) return false;
            if(HatchRequested && Feet.Water<=.05f) return false;
            if(!AtEntry(ray,ReachFor(steps.Laddered && !Crew.Visiting ? Use.Hatch : Use.ClimbIn))) return false;
            // A press opens the door of a ship with a ladder, which then comes down.
            focus=steps.Laddered && !Crew.Visiting ? Use.Hatch : Use.ClimbIn;
            Prompt=focus==Use.Hatch ? "E   Open side door" : "E   Climb aboard";
            return true;
        }

        string DigHint => !Settings.hints ? "" : Pack.Function==Inventory.Tool.Mover ? "     Dig a way through" :
            Pack.Store.Holds(Inventory.Tool.Grip)>0 ? $"     {Items.Of(Inventory.Tool.Grip).Name}   /   Dig a way through" :
            $"     The {Items.Of(Inventory.Tool.Mover).Name} digs a way through";

        // Earth that a pilot can still get past.
        const float Passable=.25f;
        string Cover => OceanWorld.World==3 ? "snow" : GroundMatter.Sandy(OceanWorld.World,Latitude*OceanWorld.Radius,SurfaceAngle*OceanWorld.Radius) ? "sand" : "earth";
        bool HatchCrowded => Mathf.Max(Local.SoilOver(Rotation,HatchSill),Local.SoilOver(Rotation,HatchHead))>-.3f;

        // A folded stair can be closer than the seal. Stop at the first solid,
        // including the soil in a buried doorway.
        bool AtEntry(Ray ray,float reach,bool grip=false)
        {
            bool hit=Physics.Raycast(ray,out var surface,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(hit && (surface.collider==seal || steps.IsSwitch(surface.collider) ||
                (grip ? steps.StepGrip(surface.collider) : steps.IsTread(surface)))) return true;
            float clear=hit ? surface.distance : reach;
            return steps.ReachShutter(ray,clear) ||
                steps.HatchBounds.IntersectRay(ray,out float d) && d>0 && d<=clear;
        }

        // The leaf slides into its pocket whatever leans on it. Behind it the earth
        // stands as a wall, and only the tool takes that away.
        void OpenOntoEarth()
        {
            doorsLocked=false;
            RequestHatch(true);
        }

        // Within reach of the earth in the open doorway, where the tool works too.
        internal bool AtEarth => !Outside && Local.Embedded && !Crew.Visiting && !Hovering && HatchAperture>.9f &&
            (transform.position-new Vector3(Hull.Entry.Out*Hull.Entry.Seal,0,Hull.Entry.Z)).sqrMagnitude<2.4f*2.4f;

        // Somebody has dug a way up to the door, under however much of a roof.
        bool WayDug => Hollowed(HatchMiddle+.4f*Hull.Side.Out);

        bool Hollowed(Vector3 at)
        {
            var p=Rotation*at;
            return GroundLedger.Gap(Latitude*OceanWorld.Radius+p.x,Local.Position.y+p.y,SurfaceAngle*OceanWorld.Radius+p.z) is >.2f;
        }

        Vector3 HatchMiddle => .5f*(HatchSill+HatchHead);

        // The hollow that the tool digs from an open hatch: from where its round front
        // touches the doorway to where a body stands in it. A hatch that looks up at the
        // sky has nothing but the cabin below it, so there it bends aside.
        internal const float HollowRadius=1.25f;
        internal (Vector3 from,Vector3 to) Hollow
        {
            get
            {
                var way=Hull.Side.Out;
                var up=Feet.LocalUp;
                float lies=Mathf.Max(0,Vector3.Dot(way,up));
                var aside=Vector3.ProjectOnPlane(way,up);
                aside=aside.sqrMagnitude>.01f ? aside.normalized : Vector3.forward;
                return (HatchMiddle-HollowRadius*way,HatchMiddle+1.6f*way+1.4f*lies*aside);
            }
        }

        // Where he can stand upright in what has been dug before the hatch.
        internal bool FindHollow(out Vector3 feet)
        {
            feet=default;
            var up=Feet.LocalUp;
            var middle=Hollow.to;
            if(Physics.Linecast(HatchMiddle,middle,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !Physics.Raycast(middle,-up,out var floor,2.2f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                Vector3.Dot(floor.normal,up)<.6f) return false;
            feet=floor.point+.06f*up;
            return Beyond(feet) && !Physics.CheckCapsule(feet+up*(motor.radius+.12f),feet+up*(Feet.StandingHeight-motor.radius),
                motor.radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        // Between the deck and the hollow down changes, and a body that walks across is
        // caught in the frame. Whoever walks into the open doorway climbs through it.
        void StepOut(Hands k)
        {
            if(steps.WalkedThrough || !AtEarth || HatchCover<=Passable) return;
            var door=Hull.Entry;
            if(transform.position.x*door.Out<door.Seal-.35f || Mathf.Abs(transform.position.z-door.Z)>door.Reach ||
                transform.TransformDirection(k.Walk).x*door.Out<.3f || !FindHollow(out _)) return;
            ClimbOut();
        }

        // The way through the hatch, from where the pilot stands to where he will.
        struct WayThrough
        {
            internal Vector3 eye,feet,gap,end;
            internal Quaternion look,turn,facing;
            internal float yaw,pitch,time,span;
            internal int pulls;
            internal bool stern,line;
        }
        WayThrough passage;
        bool Passing => passage.span>0;

        // The door is this far into its pocket before he moves, and gone when his head is there.
        const float DoorAside=.6f;

        void Squeeze(Vector3 feet,bool into,Vector3? stern=null)
        {
            if(!stern.HasValue && !Crew.Visiting)
            {
                doorsLocked=false;
                RequestHatch(true);
            }
            // When only the stair is out of reach, follow the line through
            // the clear doorway. A buried doorway may need a different gap.
            bool hanging=!stern.HasValue && !Local.Embedded;
            var hull=ObservedHull;
            var door=hull.Entry;
            var gap=hanging ? new Vector3(door.Out*door.Seal,Height-.12f,door.Z) : stern ?? HatchMiddle;
            // Through whatever the earth has left open.
            float least=float.PositiveInfinity;
            for(int i=0;!hanging && !stern.HasValue && i<9;i++)
            {
                var p=HatchSill+new Vector3(-.9f*hull.Side.Out.x,.45f+.5f*(i/3),.4f*(i%3-1));
                float over=Local.SoilOver(Rotation,p)+.3f*(p-HatchMiddle).magnitude;
                if(over<least) { least=over; gap=p; }
            }
            var up=into ? Vector3.up : Quaternion.Inverse(Rotation)*Vector3.up;
            float heading=stern.HasValue ? 0 : (Quaternion.Inverse(into ? Quaternion.identity : GravityMotor.Level(up))*Quaternion.LookRotation(
                Vector3.ProjectOnPlane(into ? -hull.Side.Out : feet-HatchSill,up))).eulerAngles.y;
            float distance=(feet-transform.position).magnitude;
            passage=new WayThrough { line=hanging, stern=stern.HasValue, eye=eyes.transform.position, look=eyes.transform.rotation, feet=transform.position, turn=transform.rotation, gap=gap,
                end=feet, yaw=heading, pitch=into ? 4 : -4, span=hanging ? Mathf.Max(.85f,.5f*distance) : Mathf.Clamp(.68f+.06f*distance,.8f,1.9f),
                facing=(into ? Quaternion.identity : GravityMotor.Level(up))*Quaternion.Euler(0,heading,0) };
            Feet.Reset();
            motor.enabled=false;
            if(suit) suit.gameObject.SetActive(false);
        }

        void Pass(float dt)
        {
            ref var p=ref passage;
            // If the captain shuts the door before we reach it, let go.
            if(Crew.Visiting && seal.enabled && Outside)
            {
                EndPassage();
                return;
            }
            if(!p.stern && open && slide<(p.line ? .98f : DoorAside)) return;
            p.time+=dt;
            float u=Mathf.Clamp01(p.time/p.span);
            // Hand over hand, in three pulls.
            float s=Mathf.Clamp01(Mathf.SmoothStep(0,1,u)-.012f*Mathf.Sin(6*Mathf.PI*u));
            if(p.pulls<3 && u>.05f+.3f*p.pulls)
            {
                p.pulls++;
                sounds.Scrape(.7f);
                if(!p.stern && HatchCrowded) weather.Crash.Crumble(this,p.gap+ObservedHull.Side.Out*.8f,5);
            }
            var through=p.stern ? Vector3.forward : (p.end.x>p.feet.x ? Vector3.right : Vector3.left);
            Vector3 Way(Vector3 from,Vector3 by,Vector3 to)
            {
                float k=s<.5f ? 2*s : 2*s-1,near=Mathf.Min((by-from).magnitude,(to-by).magnitude);
                var pull=through*near;
                return s<.5f ? Hermite(from,Vector3.zero,by,pull,k) : Hermite(by,pull,to,Vector3.zero,k);
            }
            var top=p.end+p.facing*new Vector3(0,Height,.11f);
            var sill=p.line ? new Vector3(p.gap.x,.04f,p.gap.z) : p.gap-Vector3.up*.55f;
            transform.SetPositionAndRotation(Way(p.feet,sill,p.end),Quaternion.Slerp(p.turn,p.facing,s));
            var ahead=Quaternion.LookRotation(through-.15f*Vector3.up,Vector3.up);
            var final=p.facing*Quaternion.Euler(p.pitch,0,0);
            var look=Quaternion.Slerp(Quaternion.Slerp(p.look,ahead,Mathf.SmoothStep(0,1,p.time/(.6f*p.span))),final,Mathf.SmoothStep(0,1,2*s-1));
            float effort=Mathf.Sin(Mathf.PI*u);
            // Outside the way swings wide round the frame when it goes along the hull.
            var seen=Way(p.eye,p.gap,top);
            bool leaving=Beyond(p.end);
            if(!p.line && !p.stern && leaving==s>=.5f)
            {
                float k=leaving ? 2*s-1 : 2*s;
                var aside=Vector3.ProjectOnPlane((leaving ? top : p.eye)-p.gap,ObservedHull.Side.Out);
                seen+=ObservedHull.Side.Out*(4*k*(1-k)*Mathf.Min(.8f,.3f*aside.magnitude));
            }
            eyes.transform.SetPositionAndRotation(ClearBank(seen),look*Quaternion.Euler(2*effort*Mathf.Sin(6*Mathf.PI*u),0,5*effort*Mathf.Sin(3*Mathf.PI*u)));
            if(u<1) return;
            (yaw,pitch)=(p.yaw,p.pitch);
            transform.position=p.end;
            EndPassage();
        }

        void EndPassage()
        {
            passage.span=0;
            Feet.Reset();
            transform.rotation=Feet.Facing(yaw);
            eyes.transform.SetLocalPositionAndRotation(new Vector3(0,Height,.11f),Quaternion.Euler(pitch,0,0));
            motor.enabled=!Feet.GravityWalk;
            if(suit) suit.gameObject.SetActive(true);
            RefreshAir();
        }

        static Vector3 Hermite(Vector3 a,Vector3 u,Vector3 b,Vector3 v,float t)
        {
            float q=t*t,c=q*t;
            return (2*c-3*q+1)*a+(c-2*q+t)*u+(3*q-2*c)*b+(c-q)*v;
        }

        // First dry, level ground away from the hatch, clear of the hull.
        bool FindFooting(out Vector3 feet)
        {
            var sill=Rotation*HatchSill;
            var way=Vector3.ProjectOnPlane(Rotation*Hull.Side.Out,Vector3.up);
            if(way.sqrMagnitude<.01f) way=Hull.Side.Out;
            way.Normalize();
            double east=Latitude*OceanWorld.Radius,north=SurfaceAngle*OceanWorld.Radius;
            var inverse=Quaternion.Inverse(Rotation);
            // The slope of the land knows nothing of a trench a few steps wide. In a deep
            // one the pilot would hang between its wall and the hull.
            bool Rises(float x,float z,float top,float steep)
            {
                float most=.5f*Mathf.Sqrt(1/(steep*steep)-1);
                for(int k=0;k<4;k++)
                    if(!OceanWorld.TryGround(east+x+(k<2 ? k-.5f : 0),north+z+(k<2 ? 0 : k-2.5f),out float side) || Mathf.Abs(side-top)>most) return true;
                return false;
            }
            for(float steep=.72f;steep>.2f;steep-=.24f)
            for(float reach=2.5f;reach<=34;reach+=1)
            for(int i=0;i<9;i++)
            {
                var turn=Quaternion.AngleAxis((i+1)/2*(i%2==0?22:-22),Vector3.up)*way;
                var p=sill+turn*reach;
                if(!OceanWorld.TryGround(east+p.x,north+p.z,out float top) ||
                    !OceanWorld.TryLand(east+p.x,north+p.z,out _,out var normal) || normal.y<steep || Rises(p.x,p.z,top,steep)) continue;
                feet=inverse*new Vector3(p.x,top-Local.Position.y+.06f,p.z);
                var up=inverse*Vector3.up;
                if(!Beyond(feet) || Physics.CheckCapsule(feet+up*(motor.radius+.12f),feet+up*(Feet.StandingHeight-motor.radius),
                    motor.radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                return true;
            }
            feet=default;
            return false;
        }

        bool Beyond(Vector3 feet) => ObservedHull.Walls?.Outside(feet) ?? Engineering.Outside(feet);

        void ClimbOut()
        {
            if(!(HatchCover>Passable && FindHollow(out var feet)) && !FindFooting(out feet))
            {
                Notify(CargoRamp!=null ? "No footing. Try the stern ramp" : "No footing. Pull the ship free");
                return;
            }
            Squeeze(feet,false);
        }

        void ClimbIn()
        {
            if(byRamp) { PullIntoHold(); return; }
            // A stranded stair on dry ground uses the line through the hatch
            // even when the hull itself is clear of the soil.
            if(!bySteps && !Local.Embedded && !steps.Stranded)
            {
                if(!ManualDoors) sounds.Hatch(true);
                EnterAisle(default,Crew.Visiting);
                Recovery=.8f;
                return;
            }
            // Just inside the door, or further in where something stands there.
            var hull=ObservedHull;
            var feet=bySteps || !Local.Embedded ? hull.Side.Landing : Model ? new Vector3(1.5f*hull.Entry.Out,.04f,hull.Entry.Z) : new Vector3(0,.035f,-1.82f);
            if(Physics.CheckCapsule(feet+Vector3.up*(motor.radius+.06f),feet+Vector3.up*(Feet.StandingHeight-motor.radius),motor.radius,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) feet=Model ? hull.Deck?.Spawn ?? Kestrel.Spawn : new Vector3(0,.035f,-1.82f);
            Squeeze(feet,true);
        }
    }
}
