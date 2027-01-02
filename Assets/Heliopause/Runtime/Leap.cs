using UnityEngine;

namespace Heliopause
{
    // Nearby friends have foot velocity but no jump button or impact event.
    // Count the descent so ordinary steps and the top of a jump stay quiet.
    internal struct LandingPose
    {
        float drop, remaining;

        internal float Tick(bool grounded,float rise,float dt)
        {
            if(!grounded)
            {
                drop=rise<0 ? drop-rise*dt : 0;
                remaining=0;
                return 0;
            }
            if(drop>.16f) remaining=.31f;
            drop=0;
            remaining=Mathf.Max(0,remaining-dt);
            return Mathf.SmoothStep(0,1,Mathf.Min((.31f-remaining)/.08f,remaining/.23f));
        }
    }

    // A jump as a body does it: the knees bend, the legs push, the arms go along,
    // and the boots land in bent knees. An edge that a jump reaches is caught and
    // climbed in the same motion.
    public sealed partial class Footing
    {
        // Seconds the knees take, how long before a landing Space already counts,
        // and how long after an edge it still does.
        const float Bend=.09f, Early=.18f, Late=.12f;
        // Worlds supplies the switch through Orbit.GravityAt. Keep the same
        // heights in stronger surface gravity by scaling speed and inverse
        // duration together. Leave decks, orbit and lighter worlds alone.
        const float OriginalPull=1.8f;
        float JumpScale(bool outside,float gravity) =>
            outside && !game.InOrbit && OceanWorld.World==0 && gravity>OriginalPull+.01f
                ? Mathf.Sqrt(gravity/OriginalPull) : 1;

        // Push of the legs in m/s: a tap, a jump, and what holding on adds to it. On
        // Vesper that lifts the boots by 0.45, 0.6 and 0.9 m, and more where less pulls.
        const float Tap=1.28f, Push=1.42f, More=.38f, Rising=.2f, Highest=2.4f;
        const float Reachable=1.32f, Lowest=.38f, Nod=.26f;
        float asked, wound=-1, thrust, left, dip, thrown;
        LandingPose landingPose;
        bool leapt, tapped;
        Vector3 takeoff;
        // An edge under way, from where, for how long and how far on.
        Ledge edgeAhead;
        Vector3 hung, stayed;
        // Between the gloves on the ground behind the edge, and which way is out of it.
        Vector3 grasped, face;
        float haul=-1, hauled, clasp, stoop;
        // A low edge takes a long step and no hands. How long he has leaned against one.
        bool low;
        float leaning, carrying, treadStart;
        bool trodden;
        // Hands on an edge outside, for whoever wants to show it.
        internal bool Hoisting => haul>=0;
        // Both gloves are on it or on their way, and a tool has to wait.
        internal bool Clinging => haul>=0 && haul<Letting && !low;
        // Whether the boots feel for dug ground.
        internal bool OnSoil { get; private set; }
        readonly SoilMotor soil;

        void Land()
        {
            asked=thrust=left=dip=thrown=stoop=leaning=uphill=0;
            wound=haul=-1;
            leapt=tapped=false;
            landingPose=default;
            if(clasp>0) rig?.Bare();
            clasp=0;
            soil?.Forget();
        }

        bool SoftGround()
        {
            if(Style==WalkStyle.Old || !game.Outside || game.InOrbit || game.Hovering || game.Afloat || game.WaterSite || game.steps.Overturned ||
                game.Fall?.Afoot==true || Water>.05f || Climbing) return false;
            // Between Swift's flared stern and a boulder the controller can
            // step into a pinch it cannot reverse out of. Use the same wall
            // sweeps and headroom checks as on dug ground around the cowl.
            var at=body.position;
            if(game.ObservedHull==ShipType.Swift && at.z < -2.5f && at.z > -6.5f && Mathf.Abs(at.x)<3.5f && at.y<0)
                return soil.On();
            var p=game.Rotation*at;
            return GroundLedger.Worked(game.Latitude*OceanWorld.Radius+p.x,game.Local.Position.y+p.y+.5f,game.SurfaceAngle*OceanWorld.Radius+p.z) && soil.On();
        }

        // Says when the boots leave the ground. Space may come a little early or late.
        bool Wind(bool pressed,bool holding,bool supported,float dt)
        {
            asked=pressed ? Early : Mathf.Max(0,asked-dt);
            left=supported ? 0 : left+dt;
            if(supported && thrust<=0) leapt=false;
            if(wound<0)
            {
                if(asked<=0 || leapt || !(supported || left<Late && VerticalSpeed<=0)) return false;
                asked=wound=0;
                tapped=false;
            }
            tapped|=!holding;
            wound+=dt;
            if(wound<Bend) return false;
            wound=-1;
            leapt=true;
            return true;
        }

        // Metres a second off the ground. Uphill the boots leave along the slope.
        float Spring(bool outside,bool soft,float gravity,float headroom,float scale)
        {
            takeoff=body.position;
            float speed=tapped ? Tap : Push;
            if(outside)
            {
                speed+=.12f*Mathf.Clamp01(momentum.magnitude/GroundSprint);
                speed=Mathf.Min(speed*scale,Mathf.Sqrt(2*gravity*Highest));
                if(!soft) speed=Mathf.Min(speed,Mathf.Sqrt(2*gravity*headroom));
            }
            // Aboard ship the jump stays short under the ceiling.
            else speed=Mathf.Min(speed*1.75f,Mathf.Sqrt(2*gravity*headroom));
            thrust=tapped ? 0 : Rising;
            thrown=1;
            var rise=soft ? soil.Grade : Vector3.zero;
            if(!soft && outside && Physics.Raycast(body.position+body.up*.3f,-body.up,out var ground,.7f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            {
                float up=Vector3.Dot(ground.normal,body.up);
                if(up>.6f) rise=-Vector3.ProjectOnPlane(ground.normal,body.up)/up;
            }
            // A jump with a load is lower by as much as a walk with it is slower.
            return speed*Mathf.Sqrt(ease)+Mathf.Clamp(Vector3.Dot(momentum,rise),0,3);
        }

        // The legs go on thrust for as long as Space is held, for a moment.
        void PushOn(bool holding,bool outside,float dt,float scale)
        {
            if(thrust<=0) return;
            if(!holding || VerticalSpeed<=0)
            {
                thrust=0;
                return;
            }
            float t=Mathf.Min(dt*scale,thrust);
            thrust-=t;
            VerticalSpeed+=(outside ? More*scale : .3f)*ease*t/Rising;
        }

        // Under a low roof he stoops as far as it takes and no farther. He looks for it
        // a step ahead, and gets up again without haste.
        void Duck(Vector3 way,bool soft,float pace,float dt,ref float speed)
        {
            // On the way up he draws in his legs before the roof is there.
            // Under a lintel or a pipe he only bows his head. Lower places take the key.
            float room=soil.Room(way,StandingHeight,soft,soft ? SoilMotor.Lowest : StandingHeight-Nod);
            float fit=room<StandingHeight ? Mathf.Clamp01((StandingHeight-room+.07f*Mathf.Max(0,VerticalSpeed))/CrouchDrop) : 0;
            float wanted=.5f-Mathf.Sin(Mathf.Asin(1-2*fit)/3);
            // A damped spring. Only the way up into a roof is in a hurry.
            Bow(wanted,wanted<stance ? 6 : VerticalSpeed>0 ? 26 : soft ? 13 : 16,dt);
            speed=Mathf.Lerp(pace,Mathf.Min(pace,2.4f),Mathf.SmoothStep(0,1,Mathf.InverseLerp(.4f,1,stance)));
        }

        void Bow(float wanted,float stiff,float dt)
        {
            int n=Mathf.Max(1,Mathf.CeilToInt(dt*120-.01f));
            float next=stance, h=dt/n;
            for(int i=0;i<n;i++)
            {
                stoop+=(stiff*stiff*(wanted-next)-2*stiff*stoop)*h;
                next+=stoop*h;
            }
            if(Mathf.Abs(next-wanted)<.002f && Mathf.Abs(stoop)<.05f) (next,stoop)=(wanted,0);
            // A slanted wall may graze the rising head even when the narrow roof
            // probe misses. A sweep that starts inside it would let the pilot through.
            if(next<stance && GravityWalk && !OnSoil)
            {
                float rise=StandingHeight-motor.height-CrouchDrop*Mathf.SmoothStep(0,1,next);
                var top=body.position+body.up*(motor.height-motor.radius);
                if(rise>0 && Physics.SphereCast(top,motor.radius,body.up,out _,rise+GravityMotor.Skin,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                {
                    stoop=0;
                    return;
                }
            }
            Resize(Mathf.Clamp01(next));
        }

        void Limber(float dt)
        {
            dip=wound>=0 ? Mathf.MoveTowards(dip,1,dt/Bend) : Mathf.MoveTowards(dip,0,dt/.17f);
            thrown*=Mathf.Exp(-dt/.4f);
        }
        float Dip => Mathf.SmoothStep(0,1,dip);

        // In the air, with a wall ahead and its edge in reach of the hands.
        bool Catch(Vector3 travel,bool holding,bool soft,float scale)
        {
            if(haul>=0 || !leapt || Grounded || airTime<.03f || !(travel.sqrMagnitude>.04f || holding)) return false;
            var way=travel.sqrMagnitude>.04f ? travel : body.forward;
            // A short hop in a dug pit can still catch a rim two metres above
            // takeoff. Stretch only the hands, and only while pushing into it.
            float reach=Reachable;
            // On the shorter arc allow the sample just past the apex too.
            if(soft && !holding && (VerticalSpeed>0 || scale>1 && Vector3.Dot(body.position-takeoff,body.up)>0))
            {
                float lifted=Vector3.Dot(body.position-takeoff,body.up);
                reach=Mathf.Clamp(2.05f-lifted,Reachable,1.62f);
            }
            if(!Ledge.Find(body.position,body.up,way,Lowest,reach,motor.radius,StandingHeight-CrouchDrop,out var found)) return false;
            if(gravityMotor.Hull(found.Shape)) return false;
            Reach(found);
            return true;
        }

        void Reach(in Ledge found)
        {
            float rise=Vector3.Dot(found.Stand-body.position,body.up);
            edgeAhead=found;
            (grasped,face)=Palms(found);
            hung=stayed=body.position;
            haul=0;
            low=rise<Stride && Grounded;
            hauled=(low ? .16f+.5f*rise : .5f+.36f*rise)/Mathf.Max(.2f,ease);
            thrust=leaning=0;
            wound=-1;
            if(!low) game.sounds.Scrape(.3f);
        }

        // Outside whoever keeps walking against an edge goes up it, without a key. A
        // step he takes at once. Where it takes hands he leans on it for a moment.
        // Of what people have built only the threshold of a home counts, from outside.
        const float Stride=.62f, Lean=.24f;
        void Mount(Vector3 travel,float pace,bool supported,bool soft,bool crouch,float dt)
        {
            if(haul>=0 || !supported || !Grounded || Climbing || Water>.35f || beaching>0 || crouch || game.InOrbit || game.steps.Overturned ||
                travel.sqrMagnitude<.3f || Pace>.45f*pace) { leaning=Mathf.Max(0,leaning-4*dt); return; }
            leaning+=dt;
            if(leaning<.05f || game.Cutter is { Doing: not GroundTool.Work.None }) return;
            float least=soft ? SoilMotor.Step-.06f : stepOffset+.02f;
            if(!Ledge.Find(body.position,body.up,travel,least,Reachable,motor.radius,StandingHeight-CrouchDrop,out var found)) return;
            float rise=Vector3.Dot(found.Stand-body.position,body.up);
            if(rise>=Stride && leaning<Lean) return;
            if(!GroundBed.Terrain(found.Shape) && (rise>=Stride || found.Shape.name!="Home shell" ||
                !Physics.Raycast(body.position+body.up*.3f,-body.up,out var under,.6f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !GroundBed.Terrain(under.collider))) return;
            carrying=pace;
            Reach(found);
        }

        // Right at the edge the gloves lie below the sight of whoever climbs. They go
        // as far in as he can see them, where heels and fingers find even ground.
        internal const float Apart=.22f;
        const float Letting=.66f;
        static (Vector3 grasped,Vector3 face) Palms(in Ledge edge)
        {
            var up=edge.Up;
            var ahead=edge.Ahead;
            var side=Vector3.Cross(up,ahead)*Apart;
            bool Touch(Vector3 at,out Vector3 point)
            {
                bool lies=Physics.Raycast(at+up*.3f,-up,out var ground,.45f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                    Vector3.Dot(ground.normal,up)>.74f && !Ledge.Moves(ground.collider);
                point=ground.point;
                return lies;
            }
            for(float far=.28f;far>.08f;far-=.05f)
            {
                var at=edge.Lip+ahead*far;
                if(!Touch(at-side-ahead*.06f,out var a) || !Touch(at+side-ahead*.06f,out var b) ||
                    !Touch(at-side+ahead*.09f,out var c) || !Touch(at+side+ahead*.09f,out var d)) continue;
                var along=c+d-a-b;
                var across=b+d-a-c;
                var centre=.3f*(a+b)+.2f*(c+d);
                var face=Vector3.Cross(along,across).normalized;
                // Over a bump the gloves lie on its top.
                float bump=Mathf.Abs(Vector3.Dot(a-centre,face));
                // The thumb lies 11 mm lower than the pads.
                if(bump<.03f) return (centre+face*(bump+.012f),face);
            }
            return (edge.Lip+ahead*.05f,edge.Out);
        }

        // One motion: up in front of the edge, then over it, knees first. Whatever
        // has moved into the way meanwhile lets him go.
        bool Hoist(Vector3 travel,bool control,float dt)
        {
            if(haul<0) return false;
            if((body.position-stayed).sqrMagnitude>.01f || !game.Outside || game.steps.Overturned) { Land(); return false; }
            if(motor.enabled) motor.enabled=false;
            var up=body.up;
            // Mount can still finish an ordinary stride on the approach frame.
            if(low && haul==0) { treadStart=phase; trodden=false; }
            haul=Mathf.Min(1,haul+dt/hauled);
            if(low) return Tread(travel,control,dt);
            float rise=Vector3.Dot(edgeAhead.Stand-hung,up);
            var level=Vector3.ProjectOnPlane(edgeAhead.Stand-hung,up);
            // The boots clear the edge by a hand before they go over it. Out of a jump
            // he is on his way up already, and from the ground he has to start.
            float pull=Mathf.Min(1,haul/.85f);
            float high=rise*(leapt ? Mathf.Sin(pull*Mathf.PI*.5f) : Mathf.SmoothStep(0,1,pull))+.06f*Mathf.Sin(Mathf.PI*Mathf.Clamp01((haul-.3f)/.7f));
            var to=hung+up*high+level*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.5f,1,haul));
            body.position=to;
            stayed=to;
            Climbing=true;
            Grounded=false;
            VerticalSpeed=Pace=0;
            airTime=0;
            momentum=Vector3.zero;
            Bow(haul<Letting ? .85f : .3f,haul<Letting ? 15 : 11,dt);
            // Hand the motor a capsule that fits below the roof. Starting the
            // sweep inside the shell can hide a wall on that same mesh.
            if(haul>=1 && edgeAhead.Shape!=null && edgeAhead.Shape.name=="Home shell" &&
                Physics.SphereCast(to+up*(StandingHeight-CrouchDrop-motor.radius),motor.radius,up,out var roof,
                    CrouchDrop,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            {
                float fit=Mathf.Clamp01(1-(roof.distance-.05f)/CrouchDrop);
                Resize(Mathf.Max(stance,.5f-Mathf.Sin(Mathf.Asin(1-2*fit)/3)));
                stoop=0;
            }
            gait=Mathf.MoveTowards(gait,0,dt/.2f);
            airborne=Mathf.Lerp(airborne,haul<.7f ? 1 : 0,1-Mathf.Exp(-12*dt));
            Limber(dt);
            knees.Tick(0,dt);
            float felt=game.Settings.Motion;
            if(suit) rig.Pose(phase,direction,stride,Mathf.SmoothStep(0,1,gait),0,stance,airborne,false,knees.Step-1.5f*knees.Bend,breath:game.Visor.Lungs.Swell);
            clasp=Mathf.MoveTowards(clasp,haul<Letting ? 1 : 0,dt/(haul<Letting ? .09f : .12f));
            float grip=Mathf.SmoothStep(0,1,clasp);
            rig?.Hold(grasped,face,edgeAhead.Ahead,Apart,grip);
            if(control) Eyes(felt,grip);
            if(haul<1) return true;
            // Up, and on at the pace of somebody who gets to his feet.
            haul=-1;
            leapt=false;
            Climbing=false;
            Grounded=true;
            soil.Forget();
            if(rig!=null) rig.Bare();
            clasp=0;
            momentum=Vector3.ClampMagnitude(travel,1)*1.1f;
            driven=travel!=Vector3.zero;
            return true;
        }

        // One foot up and the body after it, along the line through the edge.
        bool Tread(Vector3 travel,bool control,float dt)
        {
            var up=body.up;
            float rise=Vector3.Dot(edgeAhead.Stand-hung,up);
            var level=Vector3.ProjectOnPlane(edgeAhead.Stand-hung,up);
            var before=body.position;
            const float plant=1/1.15f;
            body.position=stayed=hung+up*(rise*Mathf.SmoothStep(0,1,Mathf.Min(1,haul/plant)))+level*(haul*(.55f+.45f*haul));
            Climbing=Grounded=true;
            VerticalSpeed=airTime=0;
            airborne=0;
            Pace=Vector3.ProjectOnPlane(body.position-before,up).magnitude/dt;
            Limber(dt);
            // Finish the swing as the body clears the lip. Keep the rest of
            // this stride for walking on, even if we arrived just shy of a beat.
            float beat=Mathf.Floor(treadStart)+1;
            phase=haul<plant ? Mathf.Lerp(treadStart,beat,haul/plant) :
                Mathf.Repeat(beat,2)+(haul-plant);
            gait=Mathf.MoveTowards(gait,1,dt/.2f);
            knees.Tick(Vector3.Dot(body.position-before,up),dt);
            if(suit) rig.Pose(phase,Vector3.forward,Mathf.Max(stride,.5f),Mathf.SmoothStep(0,1,gait),0,stance,0,true,knees.Step-1.5f*knees.Bend,
                walking:haul>=plant,brace:Vector3.back*(4*Mathf.Sin(Mathf.PI*haul)),breath:game.Visor.Lungs.Swell);
            if(haul>=plant && !trodden)
                trodden=Plant(Mathf.Lerp(.31f,.47f,Pace/GroundSprint),Pace,true,requireSupport:true);
            if(control) Eyes(game.Settings.Motion);
            if(haul<1) return true;
            haul=-1;
            Climbing=false;
            soil.Forget();
            momentum=Vector3.ClampMagnitude(travel,1)*(.7f*carrying);
            driven=travel!=Vector3.zero;
            return true;
        }

        // What a natural slope leaves of the pace. Dug ground measures its own.
        internal float Uphill(Vector3 way,float dt)
        {
            if(way==Vector3.zero || !Physics.Raycast(body.position+body.up*.3f,-body.up,out var ground,.8f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !GroundBed.Terrain(ground.collider)) uphill=Mathf.MoveTowards(uphill,0,6*dt);
            else
            {
                float flat=Vector3.Dot(ground.normal,body.up);
                float rise=flat>.4f ? -Vector3.Dot(ground.normal,way.normalized)/flat : 0;
                // At 60 Hz each step retained 88 percent of the previous grade.
                uphill=Mathf.Lerp(uphill,rise,1-Mathf.Pow(.88f,60*dt));
            }
            return SoilMotor.Pace(uphill);
        }
        float uphill;

        // Where the eyes are over the boots.
        void Eyes(float felt,float grip=0)
        {
            var eye=new Vector3(0,1.62f-(StandingHeight-motor.height)-Stooped+knees.Step-
                (1.5f*knees.Bend+.085f*Dip)*felt,.11f+stance*.065f);
            if(grip>0 && suit)
            {
                // The chest leans and slides towards the palms after the capsule
                // crouches. Keep the eyes ahead of it without turning the view.
                var offset=new Vector3(0,1.62f,.11f)-rig.Hips;
                var head=balance.InverseTransformPoint(rig.Spine.position+rig.Spine.rotation*offset);
                eye.y=Mathf.Lerp(eye.y,Mathf.Max(eye.y,head.y),grip);
                eye.z=Mathf.Lerp(eye.z,Mathf.Max(eye.z,head.z),grip);
            }
            game.eyes.transform.localPosition=eye;
        }
    }
}
