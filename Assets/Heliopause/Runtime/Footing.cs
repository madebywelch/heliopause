using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The controller moves in the ship's frame. Animate only the distance it
    // actually travelled, so pushing on a closed hatch cannot produce footsteps.
    public sealed partial class Footing
    {
        readonly Expedition game;
        readonly CharacterController motor;
        readonly GravityMotor gravityMotor;
        readonly Transform body, suit;
        readonly SuitRig rig;
        internal Vector3 SuitRest {get;}
        internal readonly Footfalls boots;
        readonly float stepOffset;
        readonly Vector3 standingCenter;
        const float CrouchDrop = .56f, RampReach = 1.65f;
        internal const float DeckSprint = 4;
        internal const float GroundSprint = 6;
        Vector3 direction, landing, momentum, blocked;
        float stance;
        float phase = .5f, gait, stride, airborne, compression, airTime;
        // Gas in the suit, from trimmed to float, and the pull of the waves.
        float trim;
        Surge surge;
        Vector3 bank;
        float beaching, bankPace;
        // Where the last step of a wearer in the sea around a floating ship
        // ended, on the planet and in the frame of the ship.
        bool atSea;
        internal bool OnPack => atSea && Grounded && Water<=.05f && OceanWorld.World==PackIce.Rime;
        double seaEast, seaNorth;
        float seaLevel;
        Vector3 seaPlace;
        // Metres of water over the boots, and whether they have left the bottom.
        internal float Water { get; private set; }
        internal bool Swimming { get; private set; }
        // Seconds of air blown into the suit since it was last asked.
        internal float Vented { get; private set; }
        internal float TakeVented() { float used=Vented; Vented=0; return used; }
        Knees knees;
        // The least braking that stops short of what stands in the way, and how
        // long the legs still work off a hard landing.
        float hold, stagger, heading;
        bool driven, glides;
        const float Glide=.52f;
        internal WalkStyle Style { get; set; } = WalkStyle.New;
        // Where the load in a hand would rather be, in body axes, and how far
        // it trails a turn. Both run from -1 to 1.
        internal Vector3 Heave { get; private set; }
        internal float Trail { get; private set; }

        public float StandingHeight { get; }
        public bool Crouched => stance > .5f;
        public bool Climbing { get; private set; }
        // Hands on the edge of a plate. A tall person's reach and a small hop.
        const float HullReach=2.35f;
        bool hauling;
        public bool Grounded { get; private set; }
        public float VerticalSpeed { get; private set; }
        public int Contacts { get; private set; }
        public AudioClip LastFootfall { get; private set; }
        public int Jumps { get; private set; }
        internal Transform RightWrist => rig?.Right.Wrist;
        internal Transform LeftWrist => rig?.Left.Wrist;
        internal float StridePhase => phase;
        internal float Gait => gait;
        // Measured ground speed, so a blocked player does not tire.
        internal float Pace { get; private set; }
        internal bool Sprinting { get; private set; }
        // What a load leaves of the pace, and how far it has bent him by now.
        float ease=1, bent;
        float Stooped => .13f*bent*(1-stance);
        internal void ShowHelmet(bool exterior) => rig?.ShowHelmet(exterior);

        readonly MeshRenderer chest;
        static readonly int ChestEye=Shader.PropertyToID("_ChestEye");
        MaterialPropertyBlock collar;
        bool fitted;

        // The neck ring is hidden from its wearer. Fit the opening underneath
        // just below the view without moving the camera, arms or collision capsule.
        internal void FitCollar()
        {
            if(!chest) return;
            if(game.Outfit!=Outfit.None && !game.Exterior && suit.gameObject.activeInHierarchy)
            {
                var eye=game.eyes.transform;
                var bottom=eye.up+eye.forward*Mathf.Tan(game.eyes.fieldOfView*.5f*Mathf.Deg2Rad);
                // Distance from the spine to the inside of each collar, in metres.
                // The suit shader presses the rims to the height of the neck seal.
                float depth=game.Outfit switch { Outfit.Cold=>.165f, Outfit.Field=>.102f, Outfit.Clothes=>.085f, _=>.08f };
                // The collar of a jacket stands higher than the seal of a helmet.
                var lip=chest.transform.parent.TransformPoint(0,game.Outfit==Outfit.Clothes?.575f:.51f,depth);
                var p=eye.position;
                float down=Vector3.Dot(lip-p,bottom)+.015f;
                if(down>0)
                {
                    collar??=new MaterialPropertyBlock();
                    collar.SetVector(ChestEye,new Vector4(p.x,p.y,p.z,down));
                    chest.SetPropertyBlock(collar);
                    fitted=true;
                    return;
                }
            }
            if(fitted) chest.SetPropertyBlock(null);
            fitted=false;
        }

        public Vector3 Toe(bool leftFoot) => suit ? (leftFoot ? rig.Left : rig.Right).Forward : body.forward;

        public bool TryLeg(bool leftFoot, out Vector3 knee, out Vector3 sole)
        {
            if (!suit || !suit.gameObject.activeInHierarchy)
            {
                knee = sole = default;
                return false;
            }
            var leg = leftFoot ? rig.Left : rig.Right;
            knee = leg.Knee;
            sole = leg.Sole;
            return true;
        }

        bool parted;
        public bool GravityWalk => !AtWindow && (OverSill ? sky || boarding : game.steps.Overturned || game.Fall?.Afoot==true ||
            !game.Hovering && !game.InOrbit && !game.WaterSite && (game.steps.Steep(body.position) ||
            (game.Rotation*Vector3.up).y<.9999f && (game.Outside || AcrossSill())));

        // On a steep wreck, standing the capsule upright pushes the boots a few
        // centimetres back over the lip. Keep the same down until the heels clear it.
        bool AcrossSill()
        {
            if(!free || !placed || !game.Local.Embedded || !game.Model || OnRungs) return false;
            var heel=body.position-Vector3.ProjectOnPlane(LocalUp,Vector3.up)*motor.radius;
            return game.ObservedHull.Walls.Outside(heel);
        }

        internal Vector3 LocalUp => Quaternion.Inverse(game.Rotation)*Vector3.up;
        public Quaternion Facing(float yaw) => (GravityWalk ? GravityMotor.Level(LocalUp) : Quaternion.identity)
            * Quaternion.Euler(0,yaw,0);

        // Aboard, up is the deck's. Outside it is gravity's, and between the two a
        // tilted ship would swing the view round in one frame. The feet change over
        // at once. The suit and the eyes follow over the next steps: the gaze stays
        // where it is as far as that is no strain, and the horizon comes level under it.
        readonly Transform balance;
        Quaternion lean=Quaternion.identity, roll=Quaternion.identity;
        Vector3 slip; // Where the feet were set down anew, in ship axes
        float unsteady;
        Vector3 trod;
        bool free, placed;
        internal Quaternion Stance => balance.rotation;
        internal float Unsteady => unsteady;

        internal void Face(ref float yaw,ref float pitch)
        {
            // Whoever is put somewhere else looks where he is told to look.
            if((body.position-trod).sqrMagnitude>1) placed=false;
            trod=body.position;
            if(GravityWalk!=free && placed)
            {
                var seen=game.eyes.transform.rotation;
                var stood=balance.rotation;
                free=!free;
                // The way ahead stays the way ahead. Taken from a gaze at the sky it
                // could turn round, and the walker would go back and forth in the door.
                var ahead=Quaternion.Inverse(Facing(0))*body.forward;
                if(new Vector2(ahead.x,ahead.z).sqrMagnitude>.01f) yaw=Mathf.Atan2(ahead.x,ahead.z)*Mathf.Rad2Deg;
                var look=Quaternion.Inverse(Facing(yaw))*seen*Vector3.forward;
                // Keep looking at the roof opening on either side of it.
                bool roof=AtWindow || windowExit!=0 || game.Skylight?.Over(body.position)==true && !game.Crew.Visiting;
                pitch=Mathf.Clamp(-Mathf.Atan2(look.y,Mathf.Max(.01f,look.z))*Mathf.Rad2Deg,roof ? -84 : -30,roof ? 85 : 45);
                body.rotation=Facing(yaw);
                lean=Quaternion.Inverse(body.rotation)*stood;
                roll=Quaternion.Inverse(body.rotation)*seen*Quaternion.Inverse(Quaternion.Euler(pitch,0,0));
                slip*=Mathf.SmoothStep(0,1,unsteady);
                unsteady=1;
            }
            body.rotation=Facing(yaw);
            if(!placed) unsteady=0;
            free=GravityWalk;
            placed=true;
            Sway();
        }

        void Ease(Vector3 back)
        {
            float s=Mathf.SmoothStep(0,1,unsteady);
            if(s<.1f)
            {
                lean=roll=Quaternion.identity;
                slip=Vector3.zero;
                unsteady=s=1;
            }
            slip+=back/s;
            Sway();
        }

        void Sway()
        {
            if(climber?.Sway()==true) return;
            float s=Mathf.SmoothStep(0,1,unsteady);
            balance.SetPositionAndRotation(body.position+slip*s,body.rotation*Quaternion.Slerp(Quaternion.identity,lean,s));
        }

        // Of the head on that body.
        internal Quaternion Gaze(float pitch) => unsteady<=0 && !OnRungs ? Quaternion.Euler(pitch,0,0) :
            Quaternion.Inverse(balance.localRotation)*Quaternion.Slerp(Quaternion.identity,roll,Mathf.SmoothStep(0,1,unsteady))*Quaternion.Euler(pitch,0,0);

        // What the legs were doing when the deck ended.
        internal Vector3 Momentum => momentum+body.up*Mathf.Clamp(VerticalSpeed,-1.2f,1.2f);
        internal float Falling => Grounded ? 0 : airTime;

        // Air pouring out of an open door, as an acceleration. Boots hold
        // against some of it and a crouch holds much better.
        internal Vector3 Draught { get; set; }
        // A line that is taut lets nobody go any farther this way.
        internal void Check(Vector3 outward) => momentum-=outward*Mathf.Max(0,Vector3.Dot(momentum,outward));
        // Dragged along faster than boots can hold.
        internal bool Torn => sliding && momentum.sqrMagnitude>1.5f*1.5f;
        bool sliding;

        // Into the sea from a fall, with the way they had. The water takes it from here.
        internal void Plunge(Vector3 along,float rise)
        {
            Reset();
            momentum = along;
            VerticalSpeed = rise;
        }

        // The suit is adrift. Nothing here may think it still has a floor.
        internal void Leave()
        {
            climber?.Leave(true);
            Grounded=Climbing=sliding=false;
            Land();
            Resize(0);
            Pace=VerticalSpeed=gait=stride=compression=airTime=0;
            Rest();
            airborne=1;
        }

        void Rest()
        {
            placed=false;
            unsteady=0;
            slip=Vector3.zero;
            balance.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            direction=momentum=blocked=Heave=Vector3.zero;
            hold=stagger=Trail=0;
            driven=false;
            knees=default;
            heading=body.eulerAngles.y;
        }

        internal void Float(Vector3 pull,float cadence,float entering,float twist,float heel) =>
            rig?.Float(pull,cadence,entering,game.Visor.Lungs.Swell,twist,heel);

        internal void Lay(HullHands hull,LineHands line,Quaternion wear)
        {
            if(rig==null) return;
            if(line.Weight>0) line.Lay(rig,Vector3.zero,Quaternion.identity,wear);
            else hull.Lay(rig,Vector3.zero,Quaternion.identity,wear);
        }

        // Nothing floats any more, so the hands hang from the sleeves again.
        internal void Bare() => rig?.Bare();

        // Where a reel sits on the front of the belt, for a suit at this pose.
        internal Vector3 Buckle(Vector3 waist,Quaternion wear) => rig?.Buckle ?? waist+wear*SuitRig.Belt;

        // Furniture defines the aisle in deck coordinates. Find what actually
        // supports the boots there, including a dented plate or the headliner.
        internal bool TryStand(Vector3 at,out Vector3 feet) => TryStand(at,StandingHeight,out feet);

        bool TryStand(Vector3 at,float tall,out Vector3 feet)
        {
            bool roof=game.steps.Overturned;
            var up=roof ? LocalUp : Vector3.up;
            if(roof && Fleet.Active.Deck is ShipType.Layout deck) at.y=deck.Overhead;
            float radius=motor.radius+motor.skinWidth;
            const int Mask=Physics.DefaultRaycastLayers;
            const QueryTriggerInteraction Solid=QueryTriggerInteraction.Ignore;
            feet=at;
            if(!Physics.SphereCast(at+up*(radius+.75f),radius,-up,out var floor,1.6f,Mask,Solid) ||
                Vector3.Dot(floor.normal,up)<.7f) return false;
            feet=at+up*(.75f-floor.distance+.02f);
            if(Physics.CheckCapsule(feet+up*(radius+.01f),feet+up*(tall-radius),radius,Mask,Solid)) return false;
            return !Physics.Linecast(game.eyes.transform.position,feet+up*Mathf.Min(1.1f,tall-.1f),Mask,Solid);
        }

        // If the usual spot is obstructed, try nearby places in sight, standing
        // first. A buckled plate once held a pilot in the chair after a crash.
        internal Vector3 Somewhere(Vector3 near)
        {
            var up=game.steps.Overturned ? LocalUp : Vector3.up;
            var along=Vector3.ProjectOnPlane(Vector3.back,up).normalized;
            foreach(float tall in new[]{StandingHeight,1.15f})
            for(int ring=0;ring<6;ring++)
            for(int way=0;way<(ring==0?1:12);way++)
            {
                // Aft first, then to both sides.
                float turn=(way+1)/2*(way%2==0?30:-30);
                var at=near+Quaternion.AngleAxis(turn,up)*along*(.25f*ring);
                if(TryStand(at,tall,out var feet)) return feet;
            }
            return near;
        }

        public bool TryExit(bool starboard,out Vector3 feet)
        {
            if(game.steps.Overturned) return gravityMotor.CeilingExit(LocalUp,starboard,out feet);
            if(!Kestrel.Active) return game.Bay.TryExit(starboard,out feet);
            // Both chairs face forward. Share the centre aisle so the exit
            // never crosses the observer, a console or the berth headboard.
            feet=KestrelWalk.HelmExit;
            float radius=motor.radius+motor.skinWidth+.01f;
            var bottom=feet+Vector3.up*(radius+.02f);
            var top=feet+Vector3.up*(StandingHeight-radius);
            return !Physics.CheckCapsule(bottom,top,radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                && !Physics.CapsuleCast(bottom,top,radius,Vector3.back,(Fleet.Active.Deck??ShipType.Kestrel.Deck).Retreat,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        public Footing(Expedition game, CharacterController motor)
        {
            this.game = game;
            this.motor = motor;
            gravityMotor=new GravityMotor(motor,game);
            soil=new SoilMotor(motor);
            stepOffset = motor.stepOffset;
            StandingHeight = motor.height;
            standingCenter = motor.center;
            body = game.transform;
            suit = game.suit;
            balance = new GameObject("Balance").transform;
            balance.SetParent(body,false);
            game.eyes.transform.SetParent(balance,false);
            if (suit) suit.SetParent(balance,false);
            if (suit)
            {
                // CharacterController stops a skin width short of the floor.
                // Offset the rig so both soles rest on the support plane.
                SuitRest = suit.localPosition + Vector3.up * (motor.center.y - motor.height * .5f - motor.skinWidth);
                rig = new SuitRig(balance, suit, SuitRest);
                chest=suit.Find("Spine/Chest")?.GetComponent<MeshRenderer>();
                ShowHelmet(game.Exterior);
            }

            boots = new Footfalls(game);
        }

        public void Reset()
        {
            climber?.Leave(false);
            released=false;
            if(AtWindow) DropWindow();
            windowExit=0;
            Grounded = Climbing = false;
            Land();
            Resize(0);
            Pace = VerticalSpeed = gait = stride = airborne = compression = airTime = 0;
            trim = beaching = Water = 0;
            Swimming = atSea = false;
            surge.Still();
            Rest();
            phase = .5f;
            LastFootfall = null;
            boots.Reset();
            motor.stepOffset = stepOffset;
            if (suit) rig.Pose(phase,direction,stride,0,0,stance,airborne,Grounded,0);
        }

        internal void Wake(Quaternion trunk,float turn,float drop,float rise) =>
            rig?.Wake(trunk,turn,drop,rise);

        public void Recline()
        {
            Reset();
            if (!suit) return;
            suit.localPosition = SuitRest;
            rig.Left.RestArms(balance);
            rig.Right.RestArms(balance);
        }

        // Back to where they were, without the speed of a fall.
        internal void Stay(Vector3 place)
        {
            bool walks=motor.enabled;
            motor.enabled=false;
            body.position=place;
            motor.enabled=walks;
            VerticalSpeed=airTime=uphill=0;
            momentum=Vector3.zero;
        }

        // On their knees at once, where there may be no room to stand.
        internal void Kneel(bool low) => Resize(low ? 1 : 0);

        // Test the full rounded top of the capsule, including the skin margin.
        float Headroom(float height)
        {
            // From a little below, or a wall that leans over the head is missed by a
            // sphere that already touches it.
            float below = GravityWalk ? .12f : 0;
            Vector3 top = body.TransformPoint(motor.center) + body.up * (motor.height * .5f - motor.radius - below);
            float margin = motor.skinWidth + .025f + below;
            if (Physics.SphereCast(top, motor.radius - (GravityWalk ? .02f : 0), body.up, out var hit, height + margin,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return Mathf.Max(0, hit.distance - margin);
            return height;
        }

        void Resize(float amount)
        {
            if (stance == amount) return;
            stance = amount;
            float drop = CrouchDrop * Mathf.SmoothStep(0, 1, stance);
            // Move the capsule centre by half the change to keep the feet fixed.
            motor.height = StandingHeight - drop;
            motor.center = standingCenter - Vector3.up * (.5f * drop);
        }

        bool ClimbBerth(Vector3 travel)
        {
            if (game.Hull.Plan!=null || (Kestrel.Active ? -travel.x : travel.x) < .4f || !Physics.Raycast(body.position + Vector3.up * .49f, travel,
                out var hit, .95f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.collider.name != "Berth") return false;
            // Board at the foot of the mattress, clear of the lamp and pillow.
            var bounds = hit.collider.bounds;
            landing = Kestrel.Active
                ? new(bounds.max.x - motor.radius - .045f, bounds.max.y, Mathf.Clamp(hit.point.z, 6.11f, 7.02f))
                : new(bounds.min.x + motor.radius + .045f, bounds.max.y, Mathf.Clamp(hit.point.z, -.802f, -.492f));
            if ((landing - body.position).sqrMagnitude > 1.55f * 1.55f) return false;
            var lower = landing + Vector3.up * (motor.radius + .035f);
            var upper = landing + Vector3.up * (StandingHeight - CrouchDrop - motor.radius + .2f);
            return !Physics.CheckCapsule(lower, upper, motor.radius + .008f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        bool ClimbRamp(Vector3 travel)
        {
            // The inverted cutter still has a ledge above its recessed door.
            if (game.steps.Hoisted || game.steps.Laddered && !game.steps.Overturned) return false;
            if (game.steps.Overturned)
            {
                float approach=travel.sqrMagnitude>0 ? travel.x : body.forward.x;
                // Kestrel's outer lip is the roof of the recessed vestibule.
                // The seal is 1.67 m farther in, out of reach from the ground.
                var opening = Kestrel.Active ? new Vector3(3.93f,1.65f,KestrelWalk.Entrance)
                                             : new Vector3(1.92f,1.65f,-3.32f);
                var gap=body.position-opening;
                if ((!Kestrel.Active && game.seal.enabled) || approach>-.4f || gap.x<.26f || gap.x>1.5f ||
                    Mathf.Abs(gap.z)>(Kestrel.Active?.70f:.54f)) return false;
                if (!Physics.Raycast(opening,Vector3.up,out var lintel,.55f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    lintel.collider.name!=(Kestrel.Active?"Vestibule overhead":"Hatch lintel")) return false;
                landing=lintel.point;
                float rise=Vector3.Dot(landing-body.position,body.up);
                return rise>.04f && rise<RampReach+.35f;
            }
            if (!game.steps.Fallback || !game.steps.Ready || travel.x > -.4f) return false;
            var tip = game.steps.RampTip;
            var delta = body.position - tip;
            var outward=Vector3.ProjectOnPlane(Vector3.right,body.up).normalized;
            float reach=Vector3.Dot(delta,outward);
            float drop=-Vector3.Dot(delta,body.up);
            // On a ledge the end can hang beyond ordinary jump height. Grab
            // the lip from dry ground. Measure the gap along gravity even
            // when a collapsed leg has rolled the ship toward the player.
            if (reach < -.05f || reach > 1.05f || drop < .08f || drop > RampReach ||
                Mathf.Abs(Vector3.Dot(delta,Vector3.Cross(outward,body.up))) > (Kestrel.Active ? .68f : .5f)) return false;
            if (!Physics.Raycast(tip + new Vector3(-.38f, .65f, 0), Vector3.down,
                out var hit, .92f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.collider.name != "Toe board") return false;
            landing = hit.point;
            return true;
        }

        // Use the same collision sweep as a step but keep powered travel out
        // of the gait, footfall distance and takeoff impulse.
        public void Ride(SternGate ramp)
        {
            if (ramp==null || !ramp.RiderMotion(body.position,out var carry) || !Grounded || Climbing) return;
            Physics.SyncTransforms();
            var up=body.up;
            if (!motor.enabled)
                gravityMotor.Move(Vector3.ProjectOnPlane(carry,up),Vector3.Dot(carry,up)-.025f,stepOffset);
            else motor.Move(carry-up*.025f);
            Causes|=Motion.Deck;
        }

        [System.Flags]
        internal enum Motion { Input=1, Deck=2, Draught=4, Slide=8, Coast=16 }
        internal Motion Causes;

        Latch running, ducking;
        bool wasMoving;

        public void Walk(Hands k, float dt, bool control)
        {
            var input=control ? k.Walk : Vector3.zero;
            bool moving=input!=Vector3.zero, stopped=wasMoving && !moving, pad=k.OnPad;
            wasMoving=moving;
            // The controller's own buttons stay on after one press already.
            bool run=running.Read(!pad && k.Held(Act.Run),game.Settings.runToggle && !pad,stopped) || pad && k.Held(Act.Run);
            bool crouch=ducking.Read(!pad && k.Held(Act.Crouch),game.Settings.crouchToggle && !pad,false) || pad && k.Held(Act.Crouch);
            Walk(input,run,control && k.Down(Act.Jump),control && crouch,dt,control,control && k.Held(Act.Jump));
        }

        // The weather sample may predate a step through the hatch. Check
        // protection in the current deck frame before applying it.
        internal static Vector3 SuitWind(Vector3 load,Vector3 up,bool outside,float stance) =>
            outside ? Vector3.ProjectOnPlane(load,up)*Mathf.Lerp(1,.25f,stance) : Vector3.zero;

        // Planted boots resist crosswind. A headwind costs effort along
        // the chosen stride but cannot start a step or reverse its heading.
        internal static Vector3 AgainstWind(Vector3 stride,Vector3 wind)
        {
            float headwind=Mathf.Clamp01(-Vector3.Dot(stride.normalized,wind));
            return stride*(1-.12f*headwind);
        }

        // A bank too steep to wade is climbed as from a pool, hands first.
        // Find a dry or shallow shelf within reach ahead, with room to stand.
        internal bool Ashore(Vector3 travel,float depth,float pace)
        {
            var up=body.up;
            if (travel.sqrMagnitude < .1f) return false;
            var ahead = body.position + travel.normalized*(motor.radius+.34f);
            // A floating suit has about 1.61 m below the surface. A ray from
            // shoulder height starts inside even the low slabs. Include the
            // scaled cap, its tilt and the offset of its root from the river.
            bool rock = RiverShelf(ahead,depth,out var hit);
            if (!rock)
            {
                float lift=OceanWorld.World==PackIce.Rime ? Mathf.Clamp(depth+.35f,1.5f,2.4f) : 1.5f;
                if (!Physics.Raycast(ahead + up*lift,-up,out hit,lift-stepOffset,Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore) || Vector3.Dot(hit.normal,up) < .55f) return false;
            }
            float rise = Vector3.Dot(hit.point-body.position,up);
            if ((!rock && rise > depth+1) || Headroom(rise+.1f) < rise+.1f) return false;
            var low = hit.point + up*(motor.radius+.05f);
            if (Physics.CheckCapsule(low,low+up*(motor.height-2*motor.radius),motor.radius*.8f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            bank = hit.point + up*.03f;
            // Give the boots time to clear the lip and then cross it,
            // even when the pack slows both parts of the pull.
            bankPace = rock ? Mathf.Max(.2f,pace) : 1;
            beaching = rock ? ((rise+.03f)/1.15f + (motor.radius+.34f)/1.5f + .25f)/bankPace : 2.4f;
            return true;
        }

        bool RiverShelf(Vector3 ahead,float depth,out RaycastHit hit)
        {
            hit=default;
            if (depth>StandingHeight) return false;
            float lift=depth+2f;
            return Physics.Raycast(ahead+body.up*lift,-body.up,out hit,lift-stepOffset,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                hit.collider.name=="Fractured basalt" && Vector3.Dot(hit.normal,body.up)>=.74f;
        }

        // A floating ship drifts and rolls, and its frame with it. The sea does
        // not, nor its bed, nor anyone who has let go of the ship.
        void StayAtSea()
        {
            if (!atSea) return;
            atSea = false;
            if (!motor.enabled || !game.Afloat || (body.position-seaPlace).sqrMagnitude > 1e-6f) return;
            var there = new Vector3((float)(seaEast-game.Latitude*OceanWorld.Radius),seaLevel-game.Local.Position.y,
                (float)(seaNorth-game.SurfaceAngle*OceanWorld.Radius));
            var carry = Quaternion.Inverse(game.Rotation)*there-body.position;
            // The ship can also have been put somewhere else altogether.
            if (carry.sqrMagnitude > 9) return;
            motor.Move(carry-body.up*(Grounded ? .04f : 0));
            Causes|=Motion.Deck;
        }

        void LetGo()
        {
            bool pack=OceanWorld.World==PackIce.Rime && game.Afloat && game.Outside &&
                Physics.Raycast(body.position+body.up*.15f,-body.up,Grounded ? .30f : 4,1<<Sightlines.Sea,QueryTriggerInteraction.Ignore);
            atSea = pack || Water>.05f && game.Afloat && (!Grounded || TerrainGap(body.position,out float gap) && gap<.15f);
            if (!atSea) return;
            seaPlace = body.position;
            var p = game.Rotation*seaPlace;
            seaEast = game.Latitude*OceanWorld.Radius+p.x;
            seaNorth = game.SurfaceAngle*OceanWorld.Radius+p.z;
            seaLevel = game.Local.Position.y+p.y;
        }

        internal void Walk(Vector3 input,bool fast,bool jumpPressed,bool crouch,float dt,bool control,bool ascend=false)
        {
            if (dt <= 0) return;
            Sprinting=false;
            if(input!=Vector3.zero) Causes|=Motion.Input;
            // Whoever swims has his hands free for the load again, and for the way back.
            if(Grounded || Swimming) released=false;
            if(AtWindow && ClimbWindow(input.z,jumpPressed,control,dt)) return;
            // Finish the last pull on firm footing. A held key should not turn
            // into a stride straight back into the opening.
            if(windowExit*input.z>0) input.z=0;
            else windowExit=0;
            if (Rungs.Tick(input,fast,control && jumpPressed,control,dt)) return;
            if(Rungs.Braced) input.z=0;
            bool gravityWalk=GravityWalk;
            // Dug ground has a way of walking of its own, whichever way the ship lies.
            bool soft=SoftGround(), own=gravityWalk || soft;
            if (soft) motor.enabled=false;
            else soil.Forget();
            // Soil follows the height under the boots. Its disabled capsule can
            // already overlap the first stair, which a sweep from there misses.
            if (!soft && (gravityWalk && motor.enabled || OnSoil))
            {
                motor.enabled=false;
                var stood=body.position;
                if(Grounded) gravityMotor.Settle(OnSoil ? SoilMotor.Step : stepOffset);
                slip+=stood-body.position;
                if(unsteady>0) Sway();
            }
            if (!own && haul<0 && !OverSill && !motor.enabled) motor.enabled=true;
            OnSoil=soft && Grounded;
            if (gravityWalk && !Climbing)
            {
                // Somebody who has just let go of a ladder feels no shove from it.
                var stood=body.position;
                gravityMotor.PushOut();
                if(unsteady>0 && stood!=body.position) { slip+=stood-body.position; Sway(); }
            }
            // A crash drives the ground through the cabin, and a wreck that is pulled
            // out drags the cabin through it. Nobody aboard may ride up on it.
            bool passing=game.Local.Passing && !game.Outside;
            if (motor.enabled && (passing || parted)) game.weather.Part(motor,parted=passing);
            // A visiting pilot receives the host's ramp pose before walking.
            Ride(game.ObservedRamp);
            StayAtSea();
            var up=body.up;
            bool outside = game.Outside;
            bool old = Style == WalkStyle.Old;
            if (Hoist(body.TransformDirection(input),control,dt)) return;
            ref readonly var worn = ref Outfits.Of(game.Outfit);
            float walk = (outside ? 2.65f : 1.76f) * worn.Pace, sprint = fast ? (outside ? game.AttributeValue(PilotAttribute.Running) : DeckSprint) * worn.Pace : walk;
            if (game.damage.Surveying) walk = sprint = Mathf.Min(walk,1.2f);
            // 24 kg on one arm still walks. It does not sprint.
            if (fast && (game.Cells?.Held != null || game.Home?.Carried != null)) sprint *= .72f;
            // The earth mover opens the way no faster than this, and leans on whoever holds it.
            if (outside && game.Cutter is { Doing: GroundTool.Work.Bore } mover) walk = sprint = Mathf.Min(walk,mover.Pace);
            // With no key held this is what the legs could do. A current is measured against it.
            // Heat stroke or frost in the legs.
            walk *= game.Vigour;
            sprint *= game.Vigour;
            float speed = old || input==Vector3.zero ? sprint : Legs.Pace(input,walk,sprint);
            ease = game.Load.Pace;
            float groundPace = game.GroundPace();
            bent = Mathf.MoveTowards(bent,1-ease,dt/.8f);
            speed *= groundPace;
            walk *= groundPace;
            Vector3 travelDirection = body.TransformDirection(input);
            // In orbit the deck's own field reaches the treads outside the doors.
            float gravity = outside && !game.InOrbit ? Orbit.GravityAt(game.Altitude) : 9.81f;
            float scale = JumpScale(outside,gravity);
            var waters = game.Waters;
            float was = Water;
            Water = outside ? waters.Depth(body.position) : 0;
            var flow = Water>.05f ? waters.Flow(body.position+up*Mathf.Min(.5f*Water,1),ref surge,dt) : Vector3.zero;
            if (Water<=.05f) surge.Still();
            // Space blows gas into the suit and Ctrl lets it out again. On
            // the way ashore it vents by itself.
            float filled = trim;
            if (Water<.5f) trim = Mathf.MoveTowards(trim,0,dt/Wading.TrimSeconds);
            else if (Water>.9f && ascend != crouch) trim = Mathf.MoveTowards(trim,ascend?1:0,dt/Wading.TrimSeconds);
            // A swimmer in clothes treads water without spending the next suit's air.
            if (!Outfits.Suited(game.Outfit)) Vented=0;
            else if (trim>filled) Vented += (trim-filled)*Wading.TrimAir;
            else if (trim<filled) waters.Breathe(body.position+up*1.35f-body.forward*.2f,(filled-trim)*Wading.GasLitres/dt,dt);
            float load = Wading.Load(Water,StandingHeight,trim);
            Swimming = Water>.9f && (load<=0 || !Grounded);
            // Nobody ducks while swimming. The same key pushes them down.
            float push = (ascend?1:0)-(crouch?1:0);
            if (Swimming) crouch = false;
            if (!Grounded && airTime == 0 && VerticalSpeed == 0)
                Grounded = ((soft ? soil.Move(Vector3.zero,-.04f,true,0,dt) : gravityWalk ? gravityMotor.Move(Vector3.zero,-.04f,0) : motor.Move(-up*.04f))
                    & CollisionFlags.Below) != 0;
            bool supported = Grounded && load>0 && beaching<=0 && (own || glides || motor.isGrounded ||
                outside && TerrainGap(body.position,out float gap) && Mathf.Abs(gap)<.002f);
            if (PullsUp(travelDirection,control && jumpPressed,control && ascend,supported,control,dt)) return;
            bool jump = supported && jumpPressed;
            // Whoever wades, floats or stands on the treads in orbit pushes off as before.
            bool leaping = !old && Water<.35f && beaching<=0 && !game.Tethers && !Climbing;
            if (jump && (soft || Headroom(.18f) >= .18f))
            {
                hauling = false;
                Climbing = outside ? ClimbRamp(travelDirection) : !gravityWalk && ClimbBerth(travelDirection);
                if (outside && !Climbing && !game.Tethers)
                    Climbing = hauling = gravityMotor.Ledge(travelDirection.sqrMagnitude>0 ? travelDirection : body.forward,
                        HullReach,StandingHeight-CrouchDrop,out landing);
            }
            if (leaping && !Climbing) jump = Wind(jumpPressed && control,ascend,supported,dt);
            else if (wound>=0 || asked>0) (wound,asked) = (-1,0);
            bool low = Climbing || crouch || StoopsThrough(travelDirection,dt);
            float needed = StandingHeight - motor.height;
            if (!low && !old && !Swimming && needed<=Nod+.01f+(soft ? 1 : 0)) Duck(momentum,soft,speed,dt,ref speed);
            else
            {
                if (!low && needed > 0 && Headroom(needed) < needed) low = true;
                Resize(Mathf.MoveTowards(stance, low ? 1 : 0, dt / (Climbing ? .14f : .19f)));
                speed = Mathf.Lerp(speed, (outside ? 1.45f : 1.02f) * worn.Pace * groundPace, stance);
            }
            if (outside && supported && !soft && !old && !gravityWalk) speed *= Uphill(travelDirection,dt);
            else
            {
                uphill=0;
                if (soft && supported) speed *= soil.Pace(travelDirection);
            }
            if (Water>0) speed = supported ? Wading.Pace(speed,Water,StandingHeight,trim,gravity,fast) :
                Mathf.Min(speed,Wading.Swim(fast));
            var wind=SuitWind(game.Exposure.WindLoad,up,outside,stance);
            // Keep velocity in deck axes. Turning the camera must not turn a
            // jump, and releasing a key in flight supplies no braking impulse.
            var desired = travelDirection * speed;
            // Feed the pull through the legs and their normal wall sweep. Even
            // backing away with a short stick throw keeps at least 35% of it.
            if(!outside && supported && !Climbing && game.damage.LeakCount>0)
            {
                var draw=Vector3.ProjectOnPlane(game.LeakPull(body.position+up*(motor.height*.72f)),up);
                if(draw.sqrMagnitude>0)
                {
                    Causes|=Motion.Draught;
                    float drift=Vector3.Dot(desired,draw)<0 ? Mathf.Min(1,.65f*desired.magnitude) : 1;
                    desired+=draw*drift;
                }
            }
            // Under water a swimmer goes where they look.
            float dive = Swimming && Water>StandingHeight ? input.z*Vector3.Dot(game.eyes.transform.forward,up) : 0;
            if (Swimming) desired *= Mathf.Sqrt(1-dive*dive);
            // A strafe, a crouch or a short stick throw still asks for a walk.
            bool sprinting=fast && !low && desired.sqrMagnitude>walk*walk;
            var carried = momentum;
            Vector3 step = default;
            bool pushing = false;
            float torn=Draught.magnitude-Mathf.Lerp(3.4f,26,stance);
            if(torn>0) Causes|=Motion.Draught;
            if(sliding) Causes|=Motion.Slide;
            if (torn>0) { momentum+=Vector3.ProjectOnPlane(Draught,up).normalized*(torn*dt); sliding=true; }
            else if (sliding && supported)
            {
                momentum=Vector3.MoveTowards(momentum,desired,9*dt);
                sliding=momentum!=desired;
            }
            else if (Water>Wading.Shallow && (supported || Swimming))
            {
                float swept = supported ? Wading.Swept(flow.magnitude,Water,load,gravity) : 1;
                momentum=Vector3.Lerp(Vector3.ProjectOnPlane(momentum,up),desired+Wading.Carried(Vector3.ProjectOnPlane(flow,up)*swept,speed),
                    1-Mathf.Exp(-Wading.Ease(Water)*dt));
            }
            else if (old && supported && (!jump || momentum.sqrMagnitude<.01f)) momentum=AgainstWind(desired,wind);
            else if (!old && supported && !jump)
            {
                pushing=true;
                momentum=Vector3.ProjectOnPlane(momentum,up);
                // The deck's own field also holds the boots on the treads in orbit.
                bool deck = !outside || game.InOrbit;
                bool laden = game.Cells?.Held != null || game.Home?.Carried != null || game.Freight?.CarriedBy(game.FreightPeer) != null;
                var legs = Legs.For(deck,gravity,(laden ? .75f : 1)*(stagger>0 ? .6f : 1)*Mathf.Lerp(.45f,1,groundPace),Style,sprinting);
                bool wants = input!=Vector3.zero;
                if (wants) hold=0;
                else if (driven) hold=Brace(momentum);
                driven=wants;
                var wanted=AgainstWind(desired,wind);
                // Against a wall, braking across the input would brake the slide itself.
                // Drive along the face and keep pressing into it until contact ends.
                float into=Vector3.Dot(wanted,blocked);
                if(into>0)
                {
                    momentum=Vector3.ProjectOnPlane(momentum,blocked);
                    wanted-=blocked*into;
                }
                step=legs.Drive(ref momentum,wanted,dt,hold);
                if (!wants && momentum==Vector3.zero) uphill=0;
                if(into>0) step+=blocked*(into*dt);
            }
            else
            {
                momentum=Vector3.ProjectOnPlane(momentum,up);
                // Legs that leave the ground also push off to the side.
                if (!old && jump && input!=Vector3.zero)
                    momentum=Vector3.MoveTowards(momentum,Vector3.ClampMagnitude(desired,Mathf.Max(walk,momentum.magnitude)),2);
                if (input!=Vector3.zero)
                    momentum=Vector3.MoveTowards(momentum,desired,(leapt && outside ? 1.6f : Mathf.Min(3.2f,.30f*gravity))*dt);
                // A single missed contact on a stair is not free flight.
                // Integrate a light gust only during a sustained jump or fall.
                if(!supported && airTime>.08f) momentum+=wind*(.12f*dt);
            }
            stagger = Mathf.Max(0,stagger-dt);
            if (!pushing) step = momentum * dt;
            if (Climbing)
            {
                momentum=Vector3.zero;
                Vector3 toward = Vector3.ProjectOnPlane(landing-body.position,up);
                if (hauling || game.steps.Overturned)
                {
                    // Pull vertically until the boots clear the far side of
                    // the rim. Moving earlier catches the suit on the lintel.
                    if(Vector3.Dot(landing-body.position,up)>-.04f) toward=Vector3.zero;
                }
                else if (outside)
                {
                    // Pull up beside a suspended tread before moving over it.
                    // Otherwise the crouched capsule can slip underneath.
                    var lip = game.steps.RampTip-body.position;
                    if (Vector3.Dot(lip,up)>.12f)
                    {
                        var outward=Vector3.ProjectOnPlane(Vector3.right,up).normalized;
                        toward+=outward*(Vector3.Dot(lip-toward,outward)+motor.radius+.055f);
                    }
                }
                // The window above the lip shortens with the jump.
                step = Vector3.ClampMagnitude(toward, 3.65f * scale * dt);
            }
            // Back away from an undercut without waiting for the pull to expire.
            if (beaching>0 && Vector3.Dot(travelDirection,bank-body.position)<-.05f)
            {
                beaching=0;
                VerticalSpeed=0;
            }
            if (beaching>0)
            {
                beaching -= dt;
                momentum = Vector3.zero;
                var over = bank-body.position;
                float left = Vector3.Dot(over,up);
                step = left>.04f ? Vector3.zero : Vector3.ClampMagnitude(Vector3.ProjectOnPlane(over,up),1.5f*bankPace*dt);
                VerticalSpeed = left>.04f ? 1.15f*bankPace : 0;
                if (left<=.04f && Vector3.ProjectOnPlane(over,up).sqrMagnitude<.0025f) beaching = 0;
            }
            if(outside && supported && !Climbing && !jump && input!=Vector3.zero)
                step=gravityMotor.AlongSwift(step,desired);
            // A probe can veto a footstep over a ledge. Once the boots leave
            // the ramp, only a collision can stop the jump.
            // Off the ground the edge of the treads is where walking ends and floating or falling starts.
            if (outside && !soft && (!game.Aloft || game.Fall?.Afoot==true) && supported && !jump && !Climbing && step.sqrMagnitude > 0 &&
                !(fast && game.steps.OnSill(body.position)) && !CanStepOntoShore(step))
                step = momentum = Vector3.zero;
            // Nobody runs off the treads, a roof or down a hatch with the keys released.
            if (pushing && input == Vector3.zero && step.sqrMagnitude > 0 && Drops(body.position + step + momentum.normalized*.12f))
                step = momentum = Vector3.zero;
            if (jump)
            {
                float rise;
                if (Climbing)
                {
                    float edge=Vector3.Dot(landing-body.position,up);
                    if (outside && !hauling && !game.steps.Overturned)
                        edge=Mathf.Max(edge,Vector3.Dot(game.steps.RampTip-body.position,up)+.08f);
                    rise=edge+(hauling || game.steps.Overturned ? .14f : .15f);
                }
                else if (leaping) rise = 1;
                // Wading and the old walk use the same unloaded jump height.
                else rise = Headroom((outside ? Mathf.Min(1.008f*scale*scale/gravity,1.8f) : .21f) * worn.Jump * ease);
                if (rise > .045f)
                {
                    VerticalSpeed = leaping && !Climbing ? Spring(outside,soft,gravity,Mathf.Max(.02f,soft ? 1 : Headroom(outside ? Highest : .42f)),scale) :
                        Mathf.Sqrt(2 * gravity * rise);
                    supported = false;
                    Jumps++;
                }
            }
            if (!supported) PushOn(ascend,outside,dt,scale);
            // The cable of a power post ends. It holds whoever has its plug in hand.
            if (outside && !Climbing && beaching<=0 && game.Home?.Carried is HomeSite tied)
            {
                float climb = supported ? 0 : VerticalSpeed;
                if (game.Home.Restrain(tied,body.position,up,supported || Water>.05f,ref step,ref momentum,ref climb,dt)) stagger = .35f;
                if (!supported) VerticalSpeed = climb;
            }
            if (motor.slopeLimit != (outside ? 50 : 45)) motor.slopeLimit = outside ? 50 : 45;
            float offset = !supported ? 0 : game.steps.AtSill(body.position) ? BoardingSteps.SillStep : soil.Stoops && !low && stance>0 ? .04f : stepOffset;
            if (motor.stepOffset != offset) motor.stepOffset = offset;
            if (!supported && Water>.05f && beaching<=0)
            {
                if (Grounded && !jump) VerticalSpeed = 0;
                float stroke = Swimming ? Wading.Stroke*Mathf.Clamp(push+1.4f*dive,-1.2f,1.4f) : 0;
                VerticalSpeed = Wading.Rise(VerticalSpeed,Water,StandingHeight,trim,gravity,stroke,dt);
            }
            float dy = supported ? -Mathf.Max(.025f, step.magnitude * .7f) :
                beaching>0 || Water>.05f ? VerticalSpeed*dt : (VerticalSpeed - .5f * gravity * dt) * dt;
            var before = body.position;
            if(dy<0 && game.Skylight!=null && !game.Crew.Visiting)
                step=game.Skylight.ThroughFrame(before,step,motor.radius+motor.skinWidth);
            var flags = soft ? soil.Move(step,dy,supported,gravity,dt) : gravityWalk ? gravityMotor.Move(step,dy,offset) : motor.Move(step+up*dy);
            // A turning builder can enter the capsule between sweeps. Dug ground
            // also sweeps above a 60 cm step, almost the full height of the tracks.
            if(own && game.Home?.Near.Count>0) gravityMotor.PushOut(buildersOnly:true);
            // CharacterController climbs steps automatically but can launch
            // off the descending sill in low gravity. Follow walkable drops
            // only within its step height, leaving genuine falls ballistic.
            // A runner is over the next tread before he has come down from the last one,
            // so he glides on over a drop of two and stays on his feet.
            glides = false;
            if (!own && supported && (flags & CollisionFlags.Below) == 0 && step.sqrMagnitude > 0 &&
                Physics.Raycast(body.position + up * .04f, -up, out var surface, (old ? stepOffset : Glide) + .04f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && Vector3.Dot(surface.normal,up) > .71f)
            {
                if (old) flags |= motor.Move(-up*stepOffset);
                else
                {
                    // Already he comes down as steeply as a stair does. Faster than that,
                    // he would drop and wait on every tread.
                    float under = surface.distance-.05f;
                    motor.Move(-up*Mathf.Min(under,step.magnitude*.03f+(step.magnitude*.8f+1.2f*dt)*Mathf.InverseLerp(.21f,.42f,under)));
                    flags |= CollisionFlags.Below;
                    glides = true;
                }
            }
            // Both the capsule and the boot rays can miss a one-sided floor
            // once they start inside a bank. Check this step against the dug
            // floor, including under a roof. Only the capsule needs the extra
            // reach for ground pushed up over someone's head by a crash.
            if (outside && dy<=0 && (flags & CollisionFlags.Below)==0 && game.Outside &&
                Sunk(body.position,out float separation) &&
                -separation<=(!soft && ImpactField.Count>0 ? 12 :
                    (soft ? SoilMotor.Step : stepOffset)+Vector3.Distance(before,body.position)))
            {
                if (soft) soil.Forget();
                // The controller keeps its own place and would undo a longer lift.
                bool driven=motor.enabled;
                motor.enabled=false;
                body.position -= LocalUp*separation;
                motor.enabled=driven;
                // The boots are on the ground at once, the eyes come after.
                if(game.Local.Embedded && (!supported && separation<-.05f || -separation>stepOffset)) Ease(LocalUp*separation);
                flags |= CollisionFlags.Below;
            }
            VerticalSpeed = supported ? 0 : beaching>0 || Water>.05f ? VerticalSpeed : Mathf.Max(-42, VerticalSpeed - gravity * dt);
            if ((flags & CollisionFlags.Above) != 0)
            {
                beaching = 0;
                VerticalSpeed = Mathf.Min(VerticalSpeed, 0);
                Climbing = false;
            }
            Grounded = (flags & CollisionFlags.Below) != 0 && VerticalSpeed <= 0;
            if (gravityWalk && !soft && gravityMotor.Slipping) VerticalSpeed = Mathf.Max(VerticalSpeed,-GravityMotor.SlipSpeed);
            if(gravityWalk && gravityMotor.Slipping) Causes|=Motion.Slide;
            if(input==Vector3.zero && !sliding && step!=Vector3.zero) Causes|=Motion.Coast;
            if(!outside && step==Vector3.zero && Vector3.ProjectOnPlane(body.position-before,up)!=Vector3.zero)
                Causes|=Motion.Deck;
            blocked=Vector3.zero;
            if (soft) momentum=soil.Kept(momentum);
            else if ((flags & CollisionFlags.Sides)!=0)
            {
                if (Water>.35f && beaching<=0 && input.z>0 && (flags & CollisionFlags.Above)==0) Ashore(travelDirection,Water,ease);
                // Sliding along a wall can preserve tangential motion, but
                // the velocity into it is lost even after clearing the wall.
                // The edge of a step takes nothing from somebody it lifts, and
                // neither does a grade, which GravityMotor measures along the slope.
                var moved=body.position-before;
                float lift=Vector3.Dot(moved,up);
                var along=Vector3.ProjectOnPlane(moved,up);
                var lost=step-(gravityWalk && lift>0 ? along.normalized*moved.magnitude : along);
                var normal=lost.normalized;
                float into=Vector3.Dot(momentum,normal);
                bool wall=pushing ? lift<Mathf.Max(.5f*lost.magnitude,.7f*along.magnitude) : into>0 && !Hillside(normal);
                // In a corner neither component survives. There is no single face to follow.
                if (wall && pushing && along.sqrMagnitude<1e-8f) momentum=Vector3.zero;
                else if (wall)
                {
                    if (pushing) blocked=normal;
                    if (into>0) momentum-=normal*Mathf.Min(into,lost.magnitude/dt);
                }
            }
            if (leaping && outside && Catch(travelDirection,ascend,soft,scale)) supported = false;
            Limber(dt);
            float impact = 0;
            // Falling in throws up a crown. A wave that climbs the legs does not.
            if (was<=.02f && Water>.02f && VerticalSpeed<-.5f) waters.Splash(body.position,momentum,-VerticalSpeed,.26f);
            waters.Wade(body.position,up,(body.position-before)/dt-flow,dt);
            LetGo();
            var travel = body.InverseTransformDirection(body.position - before);
            travel.y = 0;
            float distance = Mathf.Min(travel.magnitude, step.magnitude);
            float actual = distance / dt;
            Pace = actual;
            Sprinting=sprinting && Grounded && !Swimming && actual>walk;
            if (leaping && outside) Mount(travelDirection,speed,supported && !jump,soft,crouch,dt);
            // The more she leans, the longer the head takes to come upright.
            float far=1+Quaternion.Angle(Quaternion.identity,lean)/90;
            float settle=game.Local.Embedded && !OnRungs ? .8f*far : 1.4f;
            unsteady = Mathf.Max(0, unsteady - dt/settle - distance/(3*far));
            compression *= Mathf.Exp(-14 * dt);
            float climbed = Vector3.Dot(body.position-before,up);
            // Never for a jump, a fall or a lift out of the ground.
            knees.Tick(!old && supported && Grounded && Mathf.Abs(climbed)<=stepOffset ? climbed : 0,dt);
            Lag(carried,dt);
            if(old || Swimming || Climbing || Hoisting) landingPose=default;
            float tuck=landingPose.Tick(Grounded,VerticalSpeed,dt);
            if (!Grounded) airTime += dt;
            else
            {
                Climbing = false;
                if (airTime > .12f && VerticalSpeed < -.6f)
                {
                    // Judge a landing by drop height so a jump never feels like a fall.
                    float hit = -VerticalSpeed/scale;
                    compression = Mathf.Clamp01(hit / 2);
                    phase = phase < 1 ? 1 : 0;
                    impact = .43f + .17f * compression;
                    if (!old) knees.Land(leapt ? 2.2f*hit : hit);
                    if (hit > 3)
                    {
                        stagger = .35f;
                        if (!Swimming) game.Hands.Bump(hit,landing:true);
                    }
                }
                else if (actual > .05f)
                {
                    // The first sideways step opens the stance on the leading
                    // side. Thereafter each integer marks a change of support.
                    var heading = travel.normalized;
                    if (gait == 0)
                    {
                        phase = heading.x < -.35f ? 1.5f : .5f;
                        direction = heading;
                    }
                    direction = Vector3.Lerp(direction, heading, 1 - Mathf.Exp(-13 * dt));
                    float length = old ? Legs.OldStride(actual,direction) :
                        Legs.Stride(actual,direction,outside && !game.InOrbit ? Legs.Lope(gravity) : 1)*(1-.28f*bent);
                    float last = gait == 0 ? length : stride;
                    stride = Mathf.Lerp(last,length,1 - Mathf.Exp(-12 * dt));
                    float next = Legs.Next(phase,distance,last,stride);
                    if ((int)next != (int)phase) impact = Mathf.Lerp(.31f,.47f,actual / GroundSprint);
                    phase = Mathf.Repeat(next,2);
                }
                VerticalSpeed = airTime = 0;
            }
            float drive = Grounded ? Legs.Drive(actual) : 0;
            // A swimmer's legs keep turning over slowly, faster under way.
            if (Swimming)
            {
                drive = .34f+.4f*Mathf.Clamp01(input.magnitude+(ascend?1:0));
                stride = .5f;
                direction = Vector3.Lerp(direction,Vector3.forward,1-Mathf.Exp(-3*dt));
                phase = Mathf.Repeat(phase+dt*(.35f+.75f*drive),2);
            }
            gait = Mathf.MoveTowards(gait,drive,dt / (drive > gait ? .155f : .36f));
            float weight = Mathf.SmoothStep(0,1,gait);
            // Legs that have pushed are straight at first and draw up on the way.
            airborne = Grounded ? 0 : Mathf.Lerp(airborne, 1, 1 - Mathf.Exp((leapt ? -2.6f : -15) * dt));
            // Extend the legs on approach so heel strike and landing sound
            // coincide even when stepping off a ledge onto a lower surface.
            if (VerticalSpeed < 0 && Physics.Raycast(body.position + up * .1f, -up,
                out var ground, .31f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                airborne = Mathf.Min(airborne, Mathf.SmoothStep(0, 1, (ground.distance - .11f) / .20f));
            float wave = Mathf.Cos(phase * Mathf.PI);
            float sway = SuitRig.Sway(phase,direction,weight);
            if (suit)
            {
                rig.Left.Sag = game.ObservedRamp?.Drop(rig.Left.Sole) ?? 0;
                rig.Right.Sag = game.ObservedRamp?.Drop(rig.Right.Sole) ?? 0;
                rig.Left.Foam = Foam(rig.Left);
                rig.Right.Foam = Foam(rig.Right);
                float Foam(SuitRig.Limb leg) => Grounded && leg.Floor.colliderEntityId != default ? game.Foam?.Depth(leg.Floor.point) ?? 0 : 0;
            }
            // Boots, hips and eye are one body. The slider only decides how much
            // of the sway and of a landing reaches the eye. Climbing a step in
            // one glide takes motion away, so that always stays.
            float felt = old ? Mathf.Min(1,2*game.Settings.Motion) : game.Settings.Motion;
            if (suit) rig.Pose(phase,direction,stride,weight,sway,stance,airborne,Grounded,
                old ? -.043f*compression : knees.Step-1.5f*knees.Bend-.13f*Dip,
                // A runner leans into the start, the turn and the stop.
                // Up a slope or a ledge he leans in, and down a little back.
                standingTime:Grounded && !sliding && !Swimming && weight==0 ? dt : 0,
                walking:!old && Grounded && !sliding && !Swimming && actual>.3f,
                brace:Grounded ? body.InverseTransformDirection(wind)+(old ? Vector3.zero : 2.5f*Heave)+
                    (soft ? body.InverseTransformDirection(Vector3.ClampMagnitude(soil.Grade,.8f))*-6 : Vector3.zero)+Vector3.back*(6*bent) : Vector3.zero, breath:game.Visor.Lungs.Swell, arms:28*Dip-34*thrown, tuck:tuck*(1-Dip),
                handsFree:!sliding && !Swimming && !Clinging && game.Tools?.HandsFree==true && game.Home?.Carried==null);
            if (impact > 0) Plant(impact,actual,outside);
            if (control) game.eyes.transform.localPosition = new Vector3(sway * (.42f + .3f * bent) * felt,
                1.62f - (StandingHeight - motor.height) - Stooped + .006f * (1 - 2 * wave * wave) * weight * felt
                + (old ? -.023f * compression * felt : knees.Step - (1.5f * knees.Bend + .085f * Dip) * felt), .11f + stance * .065f);
            if(control && soft) soil.ClearView(game.eyes);
            if(control && game.Local.Embedded) game.eyes.transform.position=game.ClearBank(game.eyes.transform.position);
        }

        bool Plant(float impact,float actual,bool outside,bool requireSupport=false)
        {
            bool leftFoot = phase < 1;
            var leg = leftFoot ? rig?.Left : rig?.Right;
            // The stance solver already found the triangle under this boot.
            // A suitless player still has a supported controller at the feet.
            RaycastHit floor;
            if (suit) floor = leg.Floor;
            else Physics.Raycast(body.position + body.up*.2f, -body.up, out floor, .4f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (requireSupport && !floor.collider) return false;
            Contacts++;
            LastFootfall = boots.Play(floor, leftFoot, impact * (1 - .48f * stance) * (1 + .3f * bent), Water, bent);
            if (Water is >.02f and <.7f && suit) game.Waters.Splash(leg.Sole,momentum,.45f+.42f*actual,.10f);
            if (outside && suit && Water<=.02f) game.Waters.Drip(leg.Sole,game.Visor.Soaked.Height);
            if (outside && suit) leg.Sink = Footprints.Stamp(game,leg.Sole,leg.Forward,leftFoot);
            return true;
        }

        // Somebody who lets go in front of a door, a panel or a wall brakes for it
        // and has two thirds of the way to it left, on the deck as in a home. The
        // farther off it stands, the softer the stop, down to the usual one.
        float Brace(Vector3 speed)
        {
            float pace=speed.magnitude;
            if (pace<.1f || !Physics.CapsuleCast(body.position+body.up*.45f,body.position+body.up*Mathf.Max(.5f,motor.height-.4f),.16f,
                speed/pace,out var wall,.9f*pace,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || Vector3.Dot(wall.normal,body.up)>.5f) return 0;
            return pace*pace/(2*Mathf.Max(.12f,.35f*wall.distance));
        }

        // In the air the controller also calls the slope under the boots a side. It takes
        // nothing from a jump, unless something steep stands on it that way.
        bool Hillside(Vector3 way)
        {
            var up=body.up;
            return Physics.Raycast(body.position+up*.3f,-up,out var ground,.8f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                Vector3.Dot(ground.normal,up)>.7f && Vector3.Dot(Vector3.ProjectOnPlane(ground.normal,up).normalized,way)<-.7f &&
                !(Physics.Raycast(body.position+up*(stepOffset+.1f),way,out var wall,motor.radius+.15f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                    Vector3.Dot(wall.normal,up)<=.7f);
        }

        bool Drops(Vector3 at) => !Physics.Raycast(at+body.up*.52f,-body.up,1.12f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
            !(game.Outside && TerrainGap(at,out float gap) && gap<.6f);

        void Lag(Vector3 was,float dt)
        {
            float follow=1-Mathf.Exp(-dt/.06f);
            var push=body.InverseTransformDirection(was-momentum)/(10*dt);
            Heave=Vector3.Lerp(Heave,Vector3.ClampMagnitude(new(push.x,0,push.z),1),follow);
            float yaw=body.eulerAngles.y;
            Trail=Mathf.Lerp(Trail,Mathf.Clamp(Mathf.DeltaAngle(heading,yaw)/(200*dt),-1,1),follow);
            heading=yaw;
        }

        bool TerrainGap(Vector3 point, out float gap)
        {
            gap = 0;
            if (game.InOrbit || game.Hovering && game.Fall?.Afoot!=true) return false;
            var ship = game.Underfoot;
            var local = ship.turn*point;
            // The bed carries on under the sea, with or without a collider yet.
            double east = ship.latitude*OceanWorld.Radius+local.x, north = ship.angle*OceanWorld.Radius+local.z;
            if (!OceanWorld.TryFloor(east,north,out var floor) && !OceanWorld.TryGround(east,north,out floor)) return false;
            gap = ship.height + local.y - floor + motor.center.y - motor.height*.5f - motor.skinWidth;
            return true;
        }

        // Whether the feet are in the ground, and how far below its surface. In
        // a tunnel that is the floor there and not the turf over the roof.
        bool Sunk(Vector3 point, out float gap)
        {
            if (!TerrainGap(point,out gap) || gap>0) return false;
            var p = game.Rotation*point;
            double east = game.Latitude*OceanWorld.Radius+p.x, north = game.SurfaceAngle*OceanWorld.Radius+p.z;
            float feet = game.Local.Position.y + p.y + motor.center.y - motor.height*.5f - motor.skinWidth;
            for (float rise = 0; rise < 2.5f && -gap > rise; rise += .1f)
            {
                if (GroundLedger.Gap(east,feet+rise,north) is not float air) return true;
                if (air < 0) continue;
                gap = -rise;
                return rise > 0;
            }
            return true;
        }

        bool CanStepOntoShore(Vector3 step)
        {
            var forward = step.normalized;
            var to = body.position + step + forward * .12f;
            // Walking into the open roof is a deliberate step down.
            if(game.Skylight!=null && !game.Crew.Visiting && game.Skylight.Over(to)) return true;
            // Water within a stride below catches whoever steps off an edge.
            if (game.Waters.Under(to-body.up*.5f)>0) return true;
            // A tilted capsule rides higher above the middle of the tread
            // than its contact point. Include the downhill probe offset.
            float depth = GravityWalk ? 1.48f : 1.12f;
            // One long step down from a sill that lies too low for its ladder.
            if (game.steps.OnSill(body.position)) depth = Mathf.Max(depth,1.2f);
            if (game.steps.Overturned && (Kestrel.Active || !game.seal.enabled) &&
                body.position.x<(Kestrel.Active?5.14f:3.2f) &&
                Mathf.Abs(body.position.z-(Kestrel.Active?KestrelWalk.Entrance:-3.32f))<.7f) depth=2.7f;
            if (game.steps.Fallback && game.steps.Ready && !game.steps.Laddered && step.x > 0)
            {
                var delta = to - game.steps.RampTip;
                if (Mathf.Abs(delta.z) < (Kestrel.Active ? .72f : .56f) && delta.x > -.12f && delta.x < 1.5f)
                    depth = Mathf.Max(depth, .52f + delta.y + RampReach);
            }
            if (!Physics.Raycast(to + body.up * .52f, -body.up, out var hit, depth,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (TerrainGap(to,out float gap) && gap>=-stepOffset) return true;
                // A single ray can pass through a seam between the ramp and
                // shore. Accept a walkable lip within the leading edge of the
                // capsule. A real drop still stops us before we lose support.
                var edge = body.position + step + forward * motor.radius;
                if (!Physics.Raycast(edge + body.up * stepOffset,-body.up,out hit,2 * stepOffset,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    !gravityMotor.WalkableFace(hit)) return false;
            }
            return true;
        }
    }

    // The local and remote views use the same bind points, boot placement,
    // arm swing and knee solver. A copied suit already has articulated pivots.
    internal sealed partial class SuitRig
    {
        internal const float NeckGive=.12f;
        readonly Transform body, suit, torso, helmet;
        readonly MeshRenderer shell;
        readonly Vector3 rest, helmetBind;
        readonly Quaternion helmetRotation;
        public readonly Limb Left, Right;
        // Where the trunk bends, in the body, when nothing moves it.
        internal Vector3 Hips => rest+Vector3.up*.875f;

        public SuitRig(Transform body, Transform suit, Vector3 rest)
        {
            this.body=body;
            this.suit=suit;
            this.rest=rest;
            torso=suit.Find("Spine");
            if(!torso)
            {
                torso=new GameObject("Spine").transform;
                torso.SetPositionAndRotation(suit.TransformPoint(Vector3.up*.875f),body.rotation);
                torso.SetParent(suit,true);
                suit.Find("Chest").SetParent(torso,true);
            }
            helmet=suit.Find("SuitHelmet");
            if(helmet)
            {
                shell=helmet.GetComponent<MeshRenderer>();
                helmetBind=torso.InverseTransformPoint(helmet.position);
                helmetRotation=Quaternion.Inverse(torso.rotation)*helmet.rotation;
            }
            Left=new Limb(suit,torso,-1);
            Right=new Limb(suit,torso,1);
        }

        internal void Wake(Quaternion trunk,float turn,float drop,float rise)
        {
            suit.localPosition=rest;
            torso.rotation=trunk;
            Left.Wake(body,trunk,turn,drop,rise);
            Right.Wake(body,trunk,turn,drop,rise);
        }

        public void ShowHelmet(bool exterior) => SetHelmetView(shell,exterior);

        // Keep the fitted helmet on its animated neck in both views. Only the
        // observer inside the dome should miss the colour and depth passes. The
        // ring goes with it. From in there it would only hide the chest.
        public static void SetHelmetView(MeshRenderer shell,bool exterior)
        {
            static void Draw(MeshRenderer part,bool visible)
            {
                var mode=visible ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
                if(part.shadowCastingMode!=mode) part.shadowCastingMode=mode;
            }
            if(!shell) return;
            Draw(shell,exterior);
            if(!shell.TryGetComponent<BubbleHelmet>(out var bubble)) return;
            Draw(bubble.Collar,exterior);
            Draw(bubble.Head,exterior);
        }

        public static float Sway(float phase, Vector3 direction, float weight) =>
            -(.014f + .009f*Mathf.Abs(direction.x)) * Mathf.Sin(phase*Mathf.PI) * weight;

        internal static readonly Vector3 Belt=new(-.055f,-.045f,.155f);
        internal Vector3 Buckle => torso.TransformPoint(new Vector3(Belt.x,.10f,Belt.z));

        // Weightless. The body takes the shape it takes at rest in water, limbs a
        // little behind whatever moves the trunk. Entering, the legs go in first.
        internal void Float(Vector3 pull,float cadence,float entering,float breath,float twist=0,float heel=0)
        {
            float ready=entering>0 ? 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.62f,.96f,entering)) : 1;
            float tuck=entering>0 ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.25f,entering))*ready : 0;
            suit.localPosition=rest;
            torso.rotation=body.rotation*Quaternion.Euler(ready*(7-2.5f*pull.z)-.4f*breath,twist,ready*2*pull.x+heel);
            if(helmet) helmet.SetPositionAndRotation(torso.TransformPoint(helmetBind),torso.rotation*helmetRotation);
            Left.Float(body,pull,cadence,ready,tuck,breath);
            Right.Float(body,pull,cadence,ready,tuck,breath);
        }

        internal Vector3 Haul(bool left,Vector3 fist,Vector3 along,float shut,float weight,out Vector3 shoulder,out Vector3 joint,out Vector3 cuff,bool bar=false) =>
            (left?Left:Right).Haul(torso.rotation,fist,along,shut,weight,out shoulder,out joint,out cuff,bar);
        internal void Bare() { Left.Bare(); Right.Bare(); }
        internal void Press(bool left,Vector3 at,Vector3 outward,Vector3 ahead,float weight) =>
            (left?Left:Right).Press(body,at,outward,ahead,weight);

        // Both gloves on the ground behind an edge. What the arms are short of, the
        // trunk sinks between them, and the knees draw up.
        internal void Hold(Vector3 centre,Vector3 outward,Vector3 ahead,float apart,float weight)
        {
            if(!(weight>0)) { Bare(); return; }
            var side=Vector3.Cross(outward,ahead).normalized*apart;
            Vector3 sunk=default;
            for(int i=0;i<4;i++) sunk+=Left.Short(centre-side-sunk,outward,ahead)+Right.Short(centre+side-sunk,outward,ahead);
            suit.position+=Vector3.ClampMagnitude(sunk,.54f)*weight;
            if(helmet) helmet.position=torso.TransformPoint(helmetBind);
            Left.Kneel(body,0);
            Right.Kneel(body,0);
            Left.Hold(body,centre-side,outward,ahead,weight);
            Right.Hold(body,centre+side,outward,ahead,weight);
        }

        Limb swinging;
        bool follow;
        float pivot, uphillPump;

        // Open the stance on the side of the turn, then bring the other boot
        // round even if the player has already stopped moving the mouse.
        void Pivot(Vector3 origin,float dt)
        {
            if(dt<=0)
            {
                swinging=null;
                return;
            }
            float left=Left.Twist(body,origin), right=Right.Twist(body,origin);
            float turn=Mathf.Abs(left)>Mathf.Abs(right) ? left : right;
            if(swinging==null)
            {
                if(Mathf.Abs(turn)<30) return;
                swinging=turn<0 ? Right : Left;
                follow=true;
                pivot=0;
            }
            pivot=Mathf.Min(1,pivot+dt/.16f);
        }

        public void Pose(float phase, Vector3 direction, float stride, float weight, float sway, float stance,
            float airborne, bool grounded, float lift, float pitch=0, Vector3 brace=default, float breath=0, float arms=0, bool walking=false, float lean=0, float standingTime=0, Vector3 bow=default, float turn=0, float tuck=0, bool handsFree=false)
        {
            float crouch = Mathf.SmoothStep(0, 1, stance);
            float wave = Mathf.Cos(phase * Mathf.PI);
            float forward = direction.z * weight;
            float side = direction.x * weight;
            // Keep sleeve clearance at the bulkheads while the hips transfer
            // weight onto the supporting leg. The eye follows only a fraction.
            Vector3 chest = body.position + body.up * (1.12f - .405f * crouch);
            float width = .37f + .045f * weight + .035f * airborne;
            float Room(Vector3 axis) => Physics.SphereCast(chest, .16f, axis, out var hit, width - .16f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? width - .16f - hit.distance : 0;
            float shift = Mathf.Clamp(Room(-body.right) - Room(body.right), -.1f, .1f);
            Vector3 origin = rest + Vector3.right * shift;
            // Let the boots keep their stride. The existing impact and crouch
            // already lower the hips, so only take up the missing depth.
            tuck*=1-crouch;
            if(tuck>0)
            {
                lift=Mathf.Min(lift,-.24f*tuck);
                bow.z-=.105f*tuck;
                lean+=23*tuck;
            }
            var hips = origin + new Vector3(sway,lift-.405f*crouch-.007f*weight,-.095f*crouch) + bow;
            Pivot(origin,standingTime);
            Left.Place(body,origin,phase,direction,stride,weight,airborne,grounded,walking,standingTime>0,swinging==Left ? pivot : 0);
            Right.Place(body,origin,Mathf.Repeat(phase+1,2),direction,stride,weight,airborne,grounded,walking,standingTime>0,swinging==Right ? pivot : 0);
            if(swinging!=null && pivot>=1)
            {
                swinging=follow ? (swinging==Left ? Right : Left) : null;
                follow=false;
                pivot=0;
            }
            // Both legs constrain the pelvis. Lower it just far enough for
            // the more extended leg to reach its sampled support on a grade.
            float reach = Left.OnStair || Right.OnStair ? .24f : .19f;
            hips.y -= Mathf.Min(reach,Mathf.Max(Left.Drop(hips),Right.Drop(hips)));
            suit.localPosition = hips;
            torso.rotation = body.rotation * Quaternion.Euler(27*crouch + lean + 3*forward - 2*brace.z - .4f*breath,
                7*side - 5*wave*forward + turn, -3*side + 58*sway + 2*brace.x);
            if (helmet)
            {
                helmet.SetPositionAndRotation(torso.TransformPoint(helmetBind), torso.rotation * helmetRotation);
                // The head turns inside the bubble. Only the soft neck gives a little.
                if (pitch!=0) helmet.RotateAround(helmet.position+torso.up*1.40f,torso.right,pitch*NeckGive);
            }
            // The suit was modelled reaching forward. The bare arms already hang
            // straight. Ease back to the braced pose when crouching or jumping.
            bool bare=PilotBody.IsBare(suit);
            float hang = bare ? 0 : (1-crouch)*(1-airborne);
            // Average the two boot probes so a single triangle cannot jerk a hand up.
            var normal = Left.Floor.normal + Right.Floor.normal;
            float rise = -Vector3.Dot(normal,body.TransformDirection(direction))/Mathf.Max(.1f,Vector3.Dot(normal,body.up));
            float uphill = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.22f,.55f,rise));
            uphillPump = handsFree && grounded ? Mathf.Lerp(uphillPump,uphill,1-Mathf.Exp(-12*Time.deltaTime)) : 0;
            float pump = uphillPump*Mathf.Max(0,forward)*(1-crouch)*(1-airborne);
            Left.Pose(body, origin, wave, forward, side, weight, airborne, crouch, breath, arms, hang, tuck, bare, pump);
            Right.Pose(body, origin, -wave, forward, side, weight, airborne, crouch, breath, arms, hang, tuck, bare, pump);
        }

        public sealed class Limb
        {
            readonly Transform arm, elbow, thigh, knee, ankle;
            readonly Vector3 upper, lower, armBind;
            readonly float side;
            Vector3 foot;
            Quaternion boot;
            public bool OnStair {get; private set;}
            // The depth of the print under this boot. It only applies on soil.
            internal float Sink { get; set; }
            // How much lower the drawn ramp is than the solid one.
            internal float Sag { get; set; }
            // Sealing foam on the floor under it. Rays go through foam.
            internal float Foam { get; set; }
            internal SuitGait.BootTurn RemoteTurn;
            bool onSoil;
            public RaycastHit Floor { get; private set; }
            public Vector3 Knee => knee.position;
            public Vector3 Forward => ankle.forward;
            public Vector3 Sole => ankle.position-ankle.up*.171f;
            public Transform Wrist { get; }

            public Limb(Transform suit, Transform torso, int side)
            {
                this.side = side;
                string prefix = side < 0 ? "Left" : "Right";
                Transform Joint(string name, float x, float y, float z, Transform parent)
                {
                    var existing = parent.Find(prefix + name + " pivot");
                    if (existing) return existing;
                    var mesh = suit.Find(prefix + name);
                    var pivot = new GameObject(prefix + name + " pivot").transform;
                    // The FBX root faces -Z. Give all pivots player-local axes.
                    pivot.SetPositionAndRotation(suit.TransformPoint(new Vector3(-side * x, y, -z)), suit.parent.rotation);
                    pivot.SetParent(parent, true);
                    if (mesh) mesh.SetParent(pivot, true);
                    return pivot;
                }

                arm = Joint("Arm", .224f, 1.343f, -.008f, torso);
                elbow = Joint("Forearm", .290f, 1.063f, .042f, arm);
                Wrist = Joint("Glove", .272f, .893f, .256f, elbow);
                thigh = Joint("Leg", .114f, .875f, 0, suit);
                knee = Joint("Shin", .139f, .486f, .031f, thigh);
                ankle = Joint("Boot", .156f, .171f, .012f, knee);
                upper = knee.localPosition;
                lower = ankle.localPosition;
                // A copied suit may have been caught halfway through a breath.
                armBind = new Vector3(side*.224f,.468f,-.008f);
            }

            // Straighten the forearm's built-in bend and let the glove rest
            // along the edge of the blanket, clear of the breathing hoses.
            public void RestArms(Transform body)
            {
                arm.rotation = body.rotation * Quaternion.Euler(22, 0, 0);
                elbow.localRotation = Quaternion.Euler(23 + side, 0, 0);
            }

            internal void Wake(Transform body,Quaternion trunk,float turn,float drop,float rise)
            {
                // The aisle leg goes first. Clear the wooden rim before
                // lowering the shins, then keep the soles still as we rise.
                float swing=Mathf.SmoothStep(0,1,Mathf.InverseLerp(side<0?.28f:.58f,1,turn));
                var facing=body.rotation;
                float fold=1-drop;
                thigh.rotation=facing*Quaternion.Euler(-90*fold-9*Mathf.Sin(swing*Mathf.PI),0,0);
                knee.rotation=facing*Quaternion.Euler(-90*(1-swing),0,0);
                ankle.rotation=knee.rotation;
                if(drop>0)
                {
                    var floor=body.position+facing*new Vector3(side*.156f,-.14f*(1-rise),.07f*(1-rise));
                    var target=Vector3.Lerp(Sole,floor,Mathf.SmoothStep(0,1,drop));
                    Tread(body,target,facing);
                    Kneel(body,.04f);
                }
                float reach=turn*(1-rise);
                arm.rotation=trunk*Quaternion.Euler(12-15*reach,0,side*(4+5*reach));
                elbow.localRotation=Quaternion.Euler(17-18*reach,0,0);
                Wrist.localRotation=Quaternion.identity;
            }

            // The highest thing a boot is set on rather than against.
            const float High = .24f;
            bool placed;
            float raised;
            readonly Vector2[] under = new Vector2[7];

            static float SoleSample(int i) => i == 0 ? -.095f : i == 1 ? .115f : .195f;

            // A sole is stiff. It lies on the two highest points under it, one before
            // the ankle and one behind, whatever the rest of it hangs over: a sill,
            // the edge of a step, a lump.
            void Rest(Transform body, Vector3 axis, float probe, float middle, bool standing, ref float correction, ref Vector3 normal)
            {
                int n = 0;
                under[n++] = new Vector2(.02f,probe-middle);
                float top = correction;
                bool flat = normal.y > .9999f, split = false;
                for (int i = 0; i < 3; i++)
                {
                    float along = SoleSample(i);
                    if (Physics.Raycast(body.TransformPoint(foot+axis*along)+body.up*probe,-body.up,out var hit,2*probe-.02f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && Vector3.Dot(hit.normal,body.up) > .5f && hit.distance > .01f)
                    {
                        under[n++] = new Vector2(along,probe-hit.distance);
                        if (onSoil)
                        {
                            split |= Mathf.Abs(middle-hit.distance) > .55f*Mathf.Abs(along);
                            if (probe-hit.distance > top)
                            {
                                top = probe-hit.distance;
                                flat = Vector3.Dot(hit.normal,body.up) > .9999f && GroundBed.Terrain(hit.collider);
                            }
                        }
                        // On a raised tread the sole meets the near lip before the
                        // probe. Trace just under the top, parallel to its surface.
                        if (middle-hit.distance <= .005f) continue;
                        var span = body.TransformDirection(axis*along);
                        span -= body.up*(Vector3.Dot(span,hit.normal)/Vector3.Dot(body.up,hit.normal));
                        var start = hit.point-span-body.up*.002f;
                        if (hit.collider.Raycast(new Ray(start,span),out var nearLip,span.magnitude))
                        {
                            float fraction = nearLip.distance/span.magnitude;
                            under[n++] = new Vector2(along*fraction,probe-hit.distance-Vector3.Dot(span,body.up)*(1-fraction));
                        }
                    }
                }
                // A flat rim still carries the sole when the lower floor
                // enters ray range but is too far down for the ankle to follow.
                if (split && flat)
                {
                    correction = top;
                    normal = Vector3.up;
                    return;
                }
                if (n < 2) return;
                float best = float.NegativeInfinity, slope = 0;
                const float ankle = .02f;
                for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    if (under[i].x > ankle || under[j].x <= ankle) continue;
                    float rise = Mathf.Clamp((under[j].y-under[i].y)/(under[j].x-under[i].x),-.55f,.55f);
                    // A slope too steep for the ankle leaves the lower end in the air.
                    float at = Mathf.Max(under[i].y+rise*(ankle-under[i].x),under[j].y+rise*(ankle-under[j].x));
                    // Over a lip under the ankle several lines are equally high. The
                    // steeper ones run through the floor before the toe.
                    if (at > best+1e-5f || at > best-1e-5f && rise > slope) (best,slope) = (at,rise);
                }
                if (float.IsNegativeInfinity(best)) return;
                // The middle ray is at the pivot. If the flat tread continues past
                // the load point, dropping the toes would cut through its lip.
                bool level = standing && slope < 0 && normal.y > .9999f;
                for (int i = 1; level && i < n; i++) level = under[i].y <= under[0].y+.001f;
                if (level &&
                    Physics.Raycast(body.TransformPoint(foot+axis*ankle)+body.up*probe,-body.up,out var lip,2*probe-.02f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && Mathf.Abs(lip.distance-middle) < .001f)
                    slope = 0;
                correction = best-slope*ankle;
                // Across the boot the floor under its middle decides.
                var across = Vector3.Cross(Vector3.up,axis);
                normal = (Vector3.up-axis*slope+across*Mathf.Clamp(Vector3.Dot(normal,across)/Mathf.Max(.5f,normal.y),-.45f,.45f)).normalized;
            }

            // The ankle can be over a pit while the heel or toe still bears
            // weight. Keep the highest walkable patch under the remaining sole.
            bool Rim(Transform body, Vector3 axis, float probe, out RaycastHit floor)
            {
                floor = default;
                bool found = false;
                for (int i = 0; i < 3; i++)
                {
                    float along = SoleSample(i);
                    var start = body.TransformPoint(foot+axis*along)+body.up*probe;
                    if (!Physics.Raycast(start,-body.up,out var hit,2*probe-.02f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                        Vector3.Dot(hit.normal,body.up) <= .72f || !GroundBed.Terrain(hit.collider) ||
                        found && hit.distance >= floor.distance) continue;
                    floor = hit;
                    found = true;
                }
                return found;
            }

            void ClearBoot(Transform body, Vector3 end)
            {
                var edge = foot + end;
                edge.y = 0;
                float reach = edge.magnitude;
                if (reach < .16f || !Physics.SphereCast(body.position + body.up*.118f,.088f,
                    body.TransformDirection(edge/reach),out var wall,reach,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return;
                var normal = body.InverseTransformDirection(wall.normal);
                if (Mathf.Abs(normal.y) > .32f) return;
                // Preserve tangential travel along a bulkhead.
                normal.y = 0;
                normal.Normalize();
                foot -= normal * (Vector3.Dot(edge,normal) * (reach-wall.distance)/reach);
            }

            Transform support;
            Vector3 planted, pointing, offset;
            float turn, previous;

            bool plantedAtRest;

            void RelativeToFloor(Transform body,Vector3 home,float yaw)
            {
                var at=body.InverseTransformPoint(support.TransformPoint(planted));
                var ahead=body.InverseTransformDirection(support.TransformDirection(pointing));
                offset=at-home;
                offset.y=0;
                turn=Mathf.DeltaAngle(yaw,Mathf.Atan2(ahead.x,ahead.z)*Mathf.Rad2Deg);
            }

            internal float Twist(Transform body,Vector3 origin)
            {
                if(!plantedAtRest || !support) return 0;
                var home=origin+new Vector3(side*.156f,0,.012f);
                RelativeToFloor(body,home,0);
                // Allow the loaded leg a little extra reach while its mate
                // swings. A flick or teleport must never leave it across the body.
                if((home.x+offset.x)*side<.075f || offset.sqrMagnitude>.15f*.15f || Mathf.Abs(turn)>55)
                {
                    support=null;
                    return 0;
                }
                return turn;
            }

            // The stride curve cancels forward travel, but it cannot cancel a change
            // in heading. Keep the loaded sole in the coordinates of its support.
            // Once the heel leaves, blend out the last correction as the foot swings.
            void Hold(Transform body,bool walking,float phase,float stand,ref float twist)
            {
                if(!walking || phase<previous) support=null;
                previous=phase;
                if(!support) return;
                if(phase<stand)
                {
                    RelativeToFloor(body,foot,twist);
                    // Give up the foothold on a pivot or teleport, before the boots
                    // cross or the ankle twists beyond its range.
                    if((foot.x+offset.x)*side<.088f || offset.sqrMagnitude>.12f*.12f || Mathf.Abs(turn)>30)
                    {
                        support=null;
                        return;
                    }
                }
                float hold=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(stand,stand+.4f,phase));
                foot+=hold*offset;
                twist+=hold*turn;
                if(hold==0) support=null;
            }

            public void Place(Transform body, Vector3 rest, float phase, Vector3 travel, float stride,
                float weight, float airborne, bool grounded, bool walking, bool pivoting, float step)
            {
                float lateral = Mathf.Abs(travel.x);
                bool standing = weight == 0;
                weight = Legs.Settle(weight,phase);
                float width = .156f + .083f * lateral * weight;
                float stand = Legs.Contact(travel,stride), reach = stride*Legs.Stroke(phase,stand);
                float twist = RemoteTurn.Yaw + (12*travel.x + side*(3+9*lateral))*weight;
                foot = RemoteTurn.Around(rest + new Vector3(side*width + travel.x*reach*weight, 0, .012f + travel.z*reach*weight + airborne*side*.072f));
                walking &= weight>=.99f;
                if(pivoting!=plantedAtRest) support=null;
                plantedAtRest=pivoting;
                if(!pivoting) Hold(body,walking,phase,stand,ref twist);
                else if(step>=1) support=null;
                else if(support)
                {
                    float held=1-Mathf.SmoothStep(0,1,step);
                    foot+=held*offset;
                    twist+=held*turn;
                }
                var toe = Quaternion.Euler(0,twist,0);

                // Even in a backward step the outside toe can turn into a
                // side wall. Test both ends of the last independently.
                Vector3 axis = toe * Vector3.forward;
                ClearBoot(body,axis * -.04f);
                ClearBoot(body,axis * .176f);

                var normal = Vector3.up;
                // The heel and toe can differ in height by more than a step
                // on the flight. Keep the short floor probe beside furniture.
                var position = body.position;
                bool ramp = Kestrel.Active && position.x is > 3.2f and < 8.2f &&
                    Mathf.Abs(position.z-KestrelWalk.Entrance) < 1.3f;
                bool steep = BoardingSteps.OnFlight(Fleet.Active, position);
                float probe = ramp || steep ? .46f : .25f;
                RaycastHit floor = default;
                bool middle = grounded && Physics.Raycast(body.TransformPoint(foot) + body.up*probe, -body.up,
                    out floor, 2*probe-.02f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && Vector3.Dot(floor.normal,body.up) > (steep ? .5f : ramp ? .7f : .72f);
                if (middle || grounded && !steep && !ramp && Rim(body,axis,probe,out floor))
                {
                    if (floor.colliderEntityId != Floor.colliderEntityId)
                    {
                        OnStair = Kestrel.Active && floor.collider is BoxCollider && floor.collider.name == "Steps";
                        onSoil = GroundBed.Terrain(floor.collider);
                        if (!onSoil) Sink = 0;
                    }
                    if(support && floor.colliderEntityId!=Floor.colliderEntityId) support=null;
                    if(!support && (pivoting || walking && phase<stand && !steep && !ramp && !OnStair))
                    {
                        support=floor.transform;
                        // Lock the pivot, even when the contact is at the heel.
                        planted=support.InverseTransformPoint(middle ? floor.point : body.TransformPoint(foot));
                        pointing=support.InverseTransformDirection(body.TransformDirection(axis));
                        offset=Vector3.zero;
                        turn=0;
                    }
                    Floor = floor;
                    normal = body.InverseTransformDirection(floor.normal);
                    float correction = probe-floor.distance;
                    if (OnStair)
                    {
                        // A boot spans a complete tread. Keep the sole tangent to
                        // the nosings, shortening downhill reach before solving IK.
                        var grade = new Vector3(normal.x,0,normal.z)/normal.y;
                        var downhill = grade.normalized;
                        float distance = Vector3.Dot(foot-rest,downhill);
                        var adjust = downhill*(Mathf.Clamp(distance,-.203f,.098f)-distance);
                        foot += adjust;
                        foot.y += correction-Vector3.Dot(adjust,grade);
                    }
                    else
                    {
                        if (middle) Rest(body,axis,probe,floor.distance,standing,ref correction,ref normal);
                        else correction = Vector3.Dot(normal,body.InverseTransformPoint(floor.point)-foot)/normal.y;
                        correction += Foam;
                        // Follow the ground under load immediately. Easing up from
                        // the previous swing can bury a landed boot for several frames.
                        float target = Mathf.Clamp(correction,-.18f,High);
                        bool loaded = onSoil && (standing || phase < stand);
                        raised = placed && !loaded ? Mathf.MoveTowards(raised,target,4*Time.deltaTime) : target;
                        placed = true;
                        foot.y += raised;
                    }
                }
                else
                {
                    placed = false;
                    support=null;
                    Floor = default;
                    OnStair = onSoil = false;
                }
                // A longer step releases sooner. Backpedalling reverses the
                // ankle roll and raises the heel less than a forward stride.
                float swing = Mathf.InverseLerp(Mathf.Min(.96f,stand),2,phase);
                float lift = Legs.Lift(Mathf.Sin(Mathf.PI*swing),stand)*weight;
                foot.y += RemoteTurn.Lift;
                float roll = 15*travel.z*Mathf.Sin(2*Mathf.PI*swing)*lift;
                boot = Quaternion.FromToRotation(Vector3.up,normal)*toe*Quaternion.Euler(roll,0,0);
                float height = .116f + .035f*Mathf.InverseLerp(.72f,1.12f,stride) - .029f*lateral;
                foot.y -= onSoil ? Sink : Sag;
                foot += .171f*(boot*Vector3.up) + Vector3.up*(height*lift + .055f*Mathf.Sin(Mathf.PI*step) + Legs.Home(weight,reach) + airborne*(.086f+side*.025f));
            }

            internal void Float(Transform body,Vector3 pull,float cadence,float ready,float tuck,float breath)
            {
                OnStair=onSoil=false;
                support=null;
                Floor=default;
                float idle=Time.time*.42f+side*1.9f;
                float trail=8*pull.z, kick=cadence>0 ? 5*Mathf.Sin(2*Mathf.PI*cadence+side*1.57f) : 0;
                float hip=ready*(-21-5*side*.6f+trail+2.4f*Mathf.Sin(idle)+kick)-26*tuck;
                float bend=ready*(39+7*side*.6f+3*Mathf.Sin(idle*1.3f+1)+6*Mathf.Abs(pull.y))-14*tuck;
                var facing=body.rotation;
                thigh.rotation=facing*Quaternion.Euler(hip,0,side*(1+4*ready)-3*pull.x*ready);
                knee.rotation=facing*Quaternion.Euler(hip+bend,0,side*(1+3*ready)-4*pull.x*ready);
                ankle.rotation=facing*Quaternion.Euler(ready*(hip+bend+16),side*3*ready,0);
                arm.localPosition=armBind+new Vector3(0,.0045f,-.001f)*breath;
                arm.rotation=facing*Quaternion.Euler(ready*(-27+trail*.7f+3*Mathf.Sin(idle*.9f+2)),0,side*(2+13*ready)-3*pull.x*ready);
                elbow.localRotation=Quaternion.Euler(ready*(-34+4*Mathf.Sin(idle*1.1f)),0,0);
                Wrist.localRotation=Quaternion.identity;
                if(tuck==0) return;
                // The deck has the arms before it has the boots. They hang beside the
                // hips, however far the trunk leans, instead of reaching at nothing.
                var hang=Quaternion.FromToRotation(facing*Vector3.up,Vector3.up)*facing;
                arm.rotation=Quaternion.Slerp(arm.rotation,hang*Quaternion.Euler(6,0,side*9),tuck);
                elbow.localRotation=Quaternion.Slerp(elbow.localRotation,Quaternion.Euler(4,0,0),tuck);
            }

            // The arm to a rope or bar, and how far the glove stays short of it.
            LineHands.Arm Reach(Quaternion trunk,Vector3 fist,Vector3 along,bool bar,out float missing)
            {
                var grip=Glove.Grip(bar ? Glove.Shape.Handle : Glove.Shape.Rope);
                // A round bar sits 3 mm farther along the fingers than the
                // rectangular tool handle, with room for the thumb to pass.
                if(bar) grip.position+=new Vector3(-.001f,0,.003f);
                // What the rope makes with the thumb is what it leaves to the fingers.
                float slant=Mathf.Asin((grip.rotation*Vector3.up).z)*Mathf.Rad2Deg;
                float upper=elbow.localPosition.magnitude, lower=Wrist.localPosition.magnitude+Glove.Wrist.z;
                var hold=grip.position-Glove.Wrist;
                var reach=LineHands.Solve(arm.position,trunk,side,fist,along,hold,slant,upper,lower);
                hold.x*=side;
                missing=Mathf.Max(0,(fist-reach.Palm*hold-arm.position).magnitude-(upper+lower-.002f));
                return reach;
            }
            internal float Missing(Quaternion trunk,Vector3 fist,Vector3 along)
            {
                Reach(trunk,fist,along,true,out float missing);
                return missing;
            }

            // Fingers round a rope that leads away to the thumb's side. Returns the way
            // straight out of the back of the hand, and where the arm has ended up.
            internal Vector3 Haul(Quaternion trunk,Vector3 fist,Vector3 along,float shut,float weight,out Vector3 shoulder,out Vector3 joint,out Vector3 cuff,bool bar)
            {
                shoulder=arm.position;
                var reach=Reach(trunk,fist,along,bar,out _);
                Bend(trunk,reach.Elbow,reach.Wrist,weight);
                if(bar) Wear(reach.Palm,Glove.Shape.Spread,Glove.Shape.Handle,shut,weight);
                else Wear(reach.Palm,Glove.Shape.Reach,Glove.Shape.Rope,shut,weight);
                joint=elbow.position;
                cuff=Wrist.position+(Wrist.position-joint).normalized*Glove.Wrist.z;
                return reach.Palm*(Vector3.right*side);
            }

            // From the shoulder to the joint of the glove, with the arm all but straight.
            internal float Span => elbow.localPosition.magnitude+Wrist.localPosition.magnitude+Glove.Wrist.z-.004f;
            // Where that joint is while the pads touch, a little below the middle of the palm.
            internal static Vector3 Joint(Vector3 at,Vector3 outward,Vector3 ahead) => at+outward*.022f-ahead*.050f;

            // Lay the open glove flat on a surface, fingers ahead.
            internal void Press(Transform body,Vector3 at,Vector3 outward,Vector3 ahead,float weight)
            {
                if(!(weight>0)) { Bare(); return; }
                ahead=Vector3.ProjectOnPlane(ahead,outward).normalized;
                var palm=Quaternion.LookRotation(ahead,Vector3.Cross(ahead,outward*side));
                Point(body,Joint(at,outward,ahead),weight);
                Wear(palm,Glove.Shape.Flat,Glove.Shape.Flat,0,weight);
            }

            // Half of what the arm lacks to a palm there, since both arms ask.
            internal Vector3 Short(Vector3 at,Vector3 outward,Vector3 ahead)
            {
                var to=Joint(at,outward,Vector3.ProjectOnPlane(ahead,outward).normalized)-arm.position;
                return to.normalized*(.5f*Mathf.Max(0,to.magnitude-Span+.005f));
            }

            // Up in front of the edge first and then over it, so that no finger goes
            // through the corner. Letting go takes the same way back.
            internal void Hold(Transform body,Vector3 at,Vector3 outward,Vector3 ahead,float weight)
            {
                ahead=Vector3.ProjectOnPlane(ahead,outward).normalized;
                var from=Wrist.position+(Wrist.position-elbow.position).normalized*Glove.Wrist.z;
                var way=Joint(at,outward,ahead)-from;
                var rise=Vector3.Project(way,outward);
                float over=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.4f,1,weight));
                Point(body,from+rise*Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.6f,weight))+(way-rise)*over+
                    outward*(.14f*Mathf.Sin(Mathf.PI*weight)),Mathf.Min(1,4*weight));
                Wear(Quaternion.LookRotation(ahead,Vector3.Cross(ahead,outward*side)),Glove.Shape.Flat,Glove.Shape.Flat,0,over);
            }

            // The joint of the glove to a point, the elbow out and down.
            void Point(Transform body,Vector3 joint,float weight)
            {
                float upperArm=elbow.localPosition.magnitude, lowerArm=Wrist.localPosition.magnitude+Glove.Wrist.z;
                var to=joint-arm.position;
                float reach=Mathf.Clamp(to.magnitude,.16f,Span);
                var axis=to.normalized;
                var pole=Vector3.ProjectOnPlane(body.right*(side*.8f)-body.up-body.forward*.2f,axis).normalized;
                float along=(upperArm*upperArm-lowerArm*lowerArm+reach*reach)/(2*reach);
                Bend(body.rotation,arm.position+axis*along+pole*Mathf.Sqrt(Mathf.Max(0,upperArm*upperArm-along*along)),arm.position+axis*reach,weight);
            }

            void Bend(Quaternion trunk,Vector3 joint,Vector3 wrist,float weight)
            {
                Quaternion shoulder=arm.rotation, fore=elbow.rotation;
                Vector3 upperArm=elbow.localPosition, lowerArm=Wrist.localPosition;
                arm.rotation=Quaternion.Slerp(shoulder,Quaternion.FromToRotation(trunk*upperArm,joint-arm.position)*trunk,weight);
                elbow.rotation=Quaternion.Slerp(fore,Quaternion.FromToRotation(trunk*lowerArm,wrist-joint)*trunk,weight);
            }

            Glove.Hand hand;
            internal Glove.Hand Working => hand;

            // The wrist is where the sleeve ends, whatever the hand was meant to reach.
            void Wear(Quaternion palm,Glove.Shape open,Glove.Shape shut,float t,float weight)
            {
                hand??=new Glove.Hand(Wrist,side<0);
                var fore=(Wrist.position-elbow.position).normalized;
                var hang=Wrist.rotation*Glove.Rest(side<0);
                bool rising=weight<1 && t==0;
                hand.Show(Wrist.position+fore*Glove.Wrist.z,Quaternion.Slerp(hang,palm,weight),fore,
                    rising?Glove.Shape.Relaxed:open,rising?open:shut,rising?weight:t);
            }

            internal void Bare() => hand?.Hide();

            public float Drop(Vector3 hips)
            {
                var delta = foot - hips - new Vector3(.114f*side,.875f,0);
                float reach = upper.magnitude + lower.magnitude - .002f;
                float vertical = Mathf.Sqrt(Mathf.Max(0,reach*reach-delta.x*delta.x-delta.z*delta.z));
                return Mathf.Max(0,-delta.y-vertical);
            }

            public void Pose(Transform body, Vector3 rest, float wave, float forward, float lateral,
                float weight, float airborne, float crouch, float breath, float arms, float hang, float tuck, bool bare, float pump)
            {
                var facing = body.rotation;
                // Each breath lifts the shoulder from its bind point and eases
                // the arm away from the ribs, walking or standing.
                arm.localPosition = armBind + new Vector3(0,.0045f,-.001f)*breath;
                var palm = body.TransformPoint(new Vector3(rest.x + side * .25f, 1 - .405f * crouch, 0));
                float free = Physics.SphereCast(palm, .08f, body.forward, out var obstacle, .38f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    ? Mathf.InverseLerp(.18f, .38f, obstacle.distance) : 1;
                float swing = wave*(18*forward+4*Mathf.Abs(lateral)) - 6*airborne + 9*crouch + arms;
                // The upper arm starts 10 degrees forward and the forearm 51.
                // Keep the elbow just behind the ribs and the glove clear of the thigh.
                // The hand opposite the leading boot rises to chest height.
                // Bare forearms start nearly straight, sleeves already bent by 41 degrees.
                pump *= free;
                float upperPitch = Mathf.Lerp(16*hang+Mathf.Max(swing,swing*free), 3+16*hang+29*wave, pump);
                float bend = Mathf.Lerp(19*hang+(-11*weight - 19*airborne - 30*crouch)*free,
                    -54+25*hang+19*wave, pump);
                arm.rotation = facing * Quaternion.Euler(upperPitch-.6f*breath,
                    5*lateral,side*(3*hang+3*weight+7*airborne+.9f*breath) - 4*lateral*wave);
                elbow.localRotation = Quaternion.Euler(bend,0,0);
                if(tuck>0)
                {
                    // Bare arms hang straight in bind pose, sleeves reach forward.
                    var close=facing*Quaternion.Euler(bare ? 12 : 28,0,side*4);
                    arm.rotation=Quaternion.Slerp(arm.rotation,close,tuck);
                    elbow.localRotation=Quaternion.Slerp(elbow.localRotation,
                        Quaternion.Euler(bare ? -104 : -78,0,0),tuck*free);
                }
                Wrist.localRotation = Quaternion.identity;
                Stand(body, OnStair ? .21f : .55f - .37f * crouch - Mathf.Max(0,raised-.08f), boot*Vector3.forward);
            }

            // On a rung or a step above the other boot, wherever the sole is told to be.
            internal void Tread(Transform body, Vector3 sole, Quaternion toe)
            {
                OnStair = onSoil = false;
                support=null;
                Floor = default;
                boot = Quaternion.Inverse(body.rotation)*toe;
                foot = body.InverseTransformPoint(sole) + .171f*(boot*Vector3.up);
            }

            internal void Kneel(Transform body, float apart) => Stand(body, .2f, boot*new Vector3(side*apart,0,1));

            void Stand(Transform body, float least, Vector3 ahead)
            {
                var facing = body.rotation;
                var target = foot - body.InverseTransformPoint(thigh.position);
                float length = Mathf.Clamp(target.magnitude, least, upper.magnitude + lower.magnitude);
                Vector3 axis = target.normalized;
                float along = (upper.sqrMagnitude - lower.sqrMagnitude + length * length) / (2 * length);
                Vector3 bend = Vector3.ProjectOnPlane(ahead,axis).normalized;
                Vector3 joint = axis * along + bend * Mathf.Sqrt(Mathf.Max(0, upper.sqrMagnitude - along * along));
                thigh.rotation = facing * Quaternion.FromToRotation(upper, joint);
                knee.rotation = facing * Quaternion.FromToRotation(lower, axis * length - joint);
                ankle.rotation = facing * boot;
            }
        }
    }
}
