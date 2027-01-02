using UnityEngine;

namespace Heliopause
{
    // Off the ground. Where the ground falls away faster than gravity pulls a
    // vehicle after it, or a ramp has thrown it up, nothing holds it but its own
    // momentum: gravity, the air and the turn it left with. Root is then a plane
    // through the four tyres at full droop, fixed to the frame, so nothing that is
    // drawn moves when the wheels leave or meet the ground.
    public abstract partial class Vehicle
    {
        internal bool InAir { get; private set; }
        // Metres a second at the tread. In the air the motors turn nothing but the wheels.
        internal float Spin => InAir ? whirl : speed;
        // Less daylight than this over the next half second is a bump, which the springs take.
        const float Hop=.12f;
        // Closing speeds in m/s: what the springs swallow, and how much more a frame stands
        // before it is thrown about like any other wreck.
        const float Soft=4, Crash=5;
        static readonly float[] soon={.06f,.14f,.24f,.36f,.52f};
        // Hub motors and the flywheel take up a slow turn in the air, until they are full.
        // On a world that lets go for twenty seconds nobody would land on the wheels without.
        const float Steadying=.25f, Steadied=.8f; // rad/s2, rad/s
        float whirl,yawing,snag,lean,landing,taken;
        bool floating; // Every tyre is off the road, though not yet far enough to call it a flight.

        // How it flies, for a save, and the same flight taken up again.
        internal Vector3 Flight => velocity;
        void Throw(Vector3 way)
        {
            velocity=way;
            whirl=snag=lean=taken=0;
            InAir=true;
        }

        // The first thing of any kind under a point, looked for from above it.
        bool Under(Vector3 p,Vector3 up,float above,float below,out RaycastHit ground)
        {
            ground=default;
            int n=Physics.RaycastNonAlloc(p+up*above,-up,hits,above+below,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float nearest=float.PositiveInfinity;
            for(int i=0;i<n;i++)
            {
                if(hits[i].distance>=nearest || hits[i].collider==chassis || hits[i].transform==game.transform) continue;
                nearest=hits[i].distance;
                ground=hits[i];
            }
            return nearest<float.PositiveInfinity;
        }

        // How the frame moves over the planet. The springs know what it does up and down.
        Vector3 Motion(Vector3 vertical) =>
            Vector3.ProjectOnPlane(Root.forward*speed+skid,vertical)+vertical*Frame.Springs.heaveRate;

        // Whether a point of the frame, left to gravity alone, would come clear of the ground ahead.
        bool Clears(float z,Vector3 vertical,float gravity)
        {
            var springs=Frame.Springs;
            var from=Root.position+Root.rotation*new Vector3(0,0,z)+Root.up*(springs.Heave+springs.Pitch*z-springs[0].rest);
            var way=Motion(vertical)+vertical*(springs.pitchRate*z);
            float most=0;
            foreach(float t in soon)
            {
                var p=from+way*t-vertical*(.5f*gravity*t*t);
                float light=Under(p,vertical,2.5f,4,out var ground)?Vector3.Dot(p-ground.point,vertical):4;
                if(light<-.03f) return false;
                most=Mathf.Max(most,light);
            }
            return most>Hop;
        }

        // After every step on the ground. The leading wheels go over an edge first.
        // From then on nothing but the weight may pull them after it.
        bool Leaves(Vector3 vertical,float gravity,float step)
        {
            var springs=Frame.Springs;
            float weight=springs.mass*gravity, ahead=0, all=0;
            var pair=speed<0?Spec.Tail:Spec.Nose;
            for(int i=0;i<Spec.Wheels.Length;i++)
            {
                all+=springs[i].Load;
                if(i==pair.a || i==pair.b) ahead+=springs[i].Load;
            }
            landing=Mathf.Max(0,landing-step);
            bool down=true,clear=true;
            for(int i=0;i<Spec.Wheels.Length;i++)
            {
                down&=springs[i].Load>0;
                // Daylight even under a wheel that hangs as far down as it goes.
                clear&=springs.Heave+springs.Pitch*Spec.Wheels[i].Z+springs.Roll*Spec.Wheels[i].X-springs[i].rest-springs[i].rut>.02f;
            }
            if(down) landing=0;
            floating=all<=0;
            bool quick=!Aloft && gravity>.05f && Mathf.Abs(speed)>1.5f;
            springs.Free=landing>0 || quick && ahead<.15f*weight && Clears(speed<0?-Spec.HalfBase:Spec.HalfBase,vertical,gravity);
            return floating && clear && quick && Clears(0,vertical,gravity);
        }

        // A lip can leave a whole axle unsupported while the other is
        // still rolling on the ramp. Only the tyres still on it carry load.
        // Never bridge a step up, or let a ship in flight lose its cargo.
        bool Edge(Vector3 next,Quaternion yaw,Vector3 vertical,out bool clear,out Vector4 bed)
        {
            bed=default;
            clear=true;
            if(Aloft) return false;
            bool missing=false;
            for(int i=0;i<Spec.Wheels.Length;i++)
            {
                var w=Spec.Wheels[i];
                var at=next+yaw*new Vector3(w.X,0,w.Z);
                if(Support(at,vertical,.38f,out var point,true))
                {
                    bed[i]=Vector3.Dot(point-at,yaw*Vector3.up);
                    clear=false;
                }
                else
                {
                    if(Under(at,vertical,2.5f,.02f,out _)) return false;
                    bed[i]=-1;
                    missing=true;
                }
            }
            return missing && (clear || Mathf.Abs(speed)>1.5f);
        }

        (Vector3 at,Quaternion turn) Chassis()
        {
            var springs=Frame.Springs;
            return (Root.position+Root.up*springs.Heave,Root.rotation*Quaternion.Euler(-springs.Pitch*Mathf.Rad2Deg,0,springs.Roll*Mathf.Rad2Deg));
        }

        void TakeOff(Vector3 vertical)
        {
            var springs=Frame.Springs;
            var way=Vector3.ProjectOnPlane(Root.forward*speed+skid,vertical);
            var (at,turn)=Chassis();
            Vector3 ahead=Root.forward,right=Root.right,over=Root.up;
            var (climb,nose,side)=springs.Leave();
            spin=ahead*side-right*nose+over*yawing;
            Root.SetPositionAndRotation(at-turn*Vector3.up*springs.Heave,turn);
            seat.Bridge(Vector3.Slerp(over,turn*Vector3.up,.5f*game.Settings.ride*.01f),turn*Vector3.up);
            velocity=way+vertical*climb+Vector3.Cross(spin,turn*new Vector3(0,springs.height-springs.Heave,springs.balance));
            whirl=speed;
            snag=lean=taken=0;
            InAir=true;
            blocked=false;
            contact.Reset();
        }

        void Fly(float power,float turn,bool brake,float dt)
        {
            if(Aloft) { Land(); return; }
            var pace=Spec.Drive;
            var springs=Frame.Springs;
            springs.Burden(Kilograms,Riding,bed.Load);
            float gravity=Weight(out var vertical)*Buoyed, mass=Mass;
            steer=Mathf.MoveTowards(steer,turn*pace.FastBar,pace.Turning*dt);
            // Bare wheels reach their speed at once and coast for a long time.
            float asked=power*(power<0?pace.Reverse:pace.Top)*1.25f;
            whirl=brake?Mathf.MoveTowards(whirl,0,45*dt):power!=0 && !Pushed?Mathf.MoveTowards(whirl,asked,16*dt):Mathf.MoveTowards(whirl,0,dt);
            if(flora) flora.Toll();
            // Over ground that is not laid out yet it waits.
            if(!Under(Root.position,vertical,60,400,out var below)) return;
            if(below.distance<58 && Earth(below.collider) && !Under(Root.position,vertical,1.5f,400,out _)) { lay=vertical; if(Stand(vertical)) { Land(); return; } }
            Physics.SyncTransforms();
            var centre=new Vector3(0,springs.height,springs.balance);
            var inertia=new Vector3(springs.pitchInertia,.8f*springs.pitchInertia+.3f*springs.rollInertia,springs.rollInertia+.02f*mass);
            float air=Spec==VehicleSpec.Trike?.75f:1.05f; // Square metres times drag, rider and all.
            float thick=.5f*1.225f*Squall.DensityAt(game.Altitude)*air/mass;
            var wind=Quaternion.Inverse(game.Rotation)*game.weather.LocalAir.Wind;
            float wet=Wading.TrikeDrag(Depth,mass,Spec);
            blocked=false;
            for(float left=Mathf.Min(.2f,dt);left>.00001f;)
            {
                float h=Mathf.Min(left,Mathf.Min(.008f,.07f/Mathf.Max(5,velocity.magnitude)));
                left-=h;
                springs.Coast(h);
                velocity-=vertical*(gravity*h);
                var through=velocity-wind;
                velocity-=through*Mathf.Min(1,(thick*through.magnitude)*h);
                velocity-=velocity*Mathf.Min(1,wet*velocity.magnitude*h);
                var rotation=Root.rotation;
                var com=Root.position+rotation*centre;
                // No torque from outside: what turns is the momentum and not the rate.
                var own=Quaternion.Inverse(rotation)*spin;
                own-=Divide(Vector3.Cross(own,Vector3.Scale(inertia,own)),inertia)*h;
                spin=Vector3.ClampMagnitude(rotation*own,9);
                // A slow trim toward wheels down, with the same finite torque
                // and momentum budget as arresting the launch spin. On short
                // jumps there is little time to trim. A fast roll overwhelms it.
                lean=Mathf.MoveTowards(lean,(brake?-1:power)*.12f,.22f*h);
                var trim=Quaternion.AngleAxis(-lean*Mathf.Rad2Deg,rotation*Vector3.right)*vertical;
                var target=Vector3.ClampMagnitude(.25f*Vector3.Cross(rotation*Vector3.up,trim),.08f);
                var correction=Vector3.ClampMagnitude(target-spin,Mathf.Min(Steadying*h,Mathf.Max(0,Steadied-taken)));
                spin+=correction;
                taken+=correction.magnitude;
                float rate=spin.magnitude;
                if(rate>1e-5f) rotation=(Quaternion.AngleAxis(rate*h*Mathf.Rad2Deg,spin/rate)*rotation).normalized;
                com+=velocity*h;
                var next=com-rotation*centre;
                if(Meets(next,rotation,vertical,out var normal))
                {
                    blocked=true;
                    snag+=h;
                    if(CrewBlocked)
                    {
                        // Straight down beside whoever is standing there.
                        velocity=vertical*Mathf.Min(0,Vector3.Dot(velocity,vertical));
                        int near=people;
                        people=0;
                        bool free=!Meets(next=Root.position+velocity*h,rotation=Root.rotation,vertical,out _);
                        people=near;
                        if(!free) continue;
                    }
                    else
                    {
                        velocity=Deflect(velocity,normal,Loaded,out float closing);
                        Impact=Mathf.Max(Impact,closing);
                        // On top of a rock or a hull it does not stand. It falls off.
                        if(snag>.25f || Vector3.Dot(normal,vertical)>.6f) { Spill(); return; }
                        continue;
                    }
                }
                else snag=0;
                Root.SetPositionAndRotation(next,rotation);
                if(!Touches(vertical,out bool steep)) continue;
                if(steep || !TouchDown(vertical,gravity)) { Spill(); return; }
                if(Riding) { if(left>.0005f) Drive(power,turn,brake,left); }
                else { speed=0; skid=Vector3.zero; }
                return;
            }
            // Over the ground, whatever the nose does.
            var heading=Vector3.ProjectOnPlane(Root.forward,vertical).normalized;
            speed=Vector3.Dot(velocity,heading);
            skid=velocity-heading*speed;
            Frame.Drive(steer,whirl*dt,whirl);
        }

        static Vector3 Divide(Vector3 a,Vector3 b) => new(a.x/b.x,a.y/b.y,a.z/b.z);

        // Whatever is solid and no road, and ground too steep for wheels right ahead.
        bool Meets(Vector3 at,Quaternion attitude,Vector3 vertical,out Vector3 normal)
        {
            speed=Vector3.Dot(velocity,attitude*Vector3.forward);
            skid=velocity-attitude*Vector3.forward*speed;
            float before=speed;
            bool hit=Obstructed(at,attitude,out normal);
            // A trunk that broke has taken its share.
            if(speed!=before && before!=0) velocity*=Mathf.Clamp01(speed/before);
            float fast=velocity.magnitude;
            if(hit)
            {
                if(normal==Vector3.zero) normal=fast>.01f?-velocity/fast:vertical;
                return true;
            }
            if(fast<.5f) return false;
            var way=velocity/fast;
            var half=Spec.Shape.Half;
            float reach=Mathf.Abs(Vector3.Dot(way,attitude*Vector3.forward))*half.z+Mathf.Abs(Vector3.Dot(way,attitude*Vector3.right))*half.x+.05f;
            if(!Physics.Raycast(at+attitude*Vector3.up*Spec.Shape.Lift,way,out var wall,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                !Earth(wall.collider) || Bears(wall.normal,vertical,true)) return false;
            normal=wall.normal;
            return true;
        }

        // Any tyre on anything. The four places under them make the plane it comes down on.
        bool Touches(Vector3 vertical,out bool steep)
        {
            steep=false;
            bool any=false;
            for(int i=0;i<Spec.Wheels.Length;i++)
            {
                var w=Spec.Wheels[i];
                var p=Root.TransformPoint(w.X,0,w.Z);
                if(!Under(p,vertical,.6f,.01f,out var ground)) continue;
                // A tyre leaving the back face of a bank has not landed on it.
                var arm=Root.rotation*new Vector3(w.X,-Frame.Springs.height,w.Z-Frame.Springs.balance);
                if(Vector3.Dot(velocity+Vector3.Cross(spin,arm),ground.normal)>0) continue;
                any=true;
                steep|=!Bears(ground.normal,vertical,Earth(ground.collider));
            }
            // A roll bar or a bumper that comes first.
            if(!any && Root.up is var up && Vector3.Dot(up,vertical)<.75f)
            {
                Shape();
                for(int i=0;i<12 && !any;i++) any=steep=Under(Root.TransformPoint(corners[i]),vertical,.4f,Skin,out _);
            }
            return any;
        }

        // The springs take what comes down, with the attitude it has. False where the
        // wheels are not the part that lands, or it is more than a frame stands.
        bool TouchDown(Vector3 vertical,float gravity)
        {
            var springs=Frame.Springs;
            var (at,turn)=Chassis();
            var origin=velocity-Vector3.Cross(spin,turn*new Vector3(0,springs.height,springs.balance));
            var flat=Vector3.ProjectOnPlane(turn*Vector3.forward,vertical);
            if(flat.sqrMagnitude<.1f) return false;
            // A first look at the lie of the land. Where a corner hangs over nothing it is level there.
            var yaw=Quaternion.LookRotation(flat,vertical);
            Vector3 centre=default,normal=default;
            int found=0;
            foreach(var w in Spec.Wheels)
            {
                if(!Under(Root.position+yaw*new Vector3(w.X,0,w.Z),vertical,1.2f,1.6f,out var ground)) continue;
                centre+=vertical*Vector3.Dot(ground.point-Root.position,vertical);
                normal+=ground.normal;
                found++;
            }
            if(found<3) return false;
            normal.Normalize();
            contact.Reset();
            if(!SeatWheels(Root.position+centre/found,Quaternion.FromToRotation(vertical,normal)*yaw,Slice,out var seated,out var rotation) ||
                Obstructed(seated,rotation,out _)) return false;
            Vector3 over=rotation*Vector3.up,ahead=rotation*Vector3.forward,right=rotation*Vector3.right;
            var tilt=Quaternion.Inverse(rotation)*turn;
            float nose=Mathf.Asin(Mathf.Clamp((tilt*Vector3.forward).y,-1,1)), side=Mathf.Asin(Mathf.Clamp((tilt*Vector3.right).y/Mathf.Max(.2f,Mathf.Cos(nose)),-1,1));
            float closing=Mathf.Max(0,-Vector3.Dot(velocity,over)), hard=Mathf.Max(0,closing-Soft);
            if(Vector3.Dot(turn*Vector3.up,over)<.6f || nose is < -.55f or > .65f || Mathf.Abs(side)>.5f || hard>Crash) return false;
            float height=Vector3.Dot(at-seated,over);
            // Iron on the ground drags, and a nose that comes first digs in.
            var along=Vector3.ProjectOnPlane(origin,over);
            float into=Mathf.Max(0,closing-1)*Mathf.InverseLerp(.10f,.5f,-nose)*.7f, fast=along.magnitude;
            float lost=Mathf.Min(fast,.35f*hard+into);
            if(fast>.01f) along*=1-lost/fast;
            float pitching=-Vector3.Dot(spin,right)-Mathf.Min(1.5f,.4f*Mathf.Min(into,fast)*springs.mass*springs.height/springs.pitchInertia);
            Impact=Mathf.Max(Impact,closing);
            float sink=Vector3.Dot(along,vertical)+Vector3.Dot(origin,over)*Vector3.Dot(over,vertical);
            var wasUp=turn*Vector3.up;
            Root.SetPositionAndRotation(at-over*height,rotation);
            seat.Bridge(wasUp,Vector3.Slerp(over,wasUp,.5f*game.Settings.ride*.01f));
            contact.Commit();
            speed=Vector3.Dot(along,ahead);
            skid=Vector3.Dot(along,right)*right;
            springs.Touch(Root.localPosition,Root.localRotation,vertical,gravity,Soil(Hold,Spec,Root.localPosition,Root.localRotation,Toe),contact.Bed,
                height,nose,side,sink,pitching,Vector3.Dot(spin,ahead),speed);
            springs.Free=true;
            if(Riding && hard>0) game.Hands.Bump(closing);
            landing=1.5f;
            InAir=floating=false;
            snag=0;
            if(OceanWorld.HasAir(OceanWorld.World) || !GroundBed.Terrain(footing) || closing<.6f) return true;
            // Where there is no air the grains fly out from under each tyre.
            foreach(var w in Spec.Wheels)
                game.weather.exhaust.Regolith.Kick(game.Rotation*Root.TransformPoint(w.X,.03f,w.Z),game.Rotation*(along*.35f+vertical*(.25f*Mathf.Min(6,closing))),
                    Mathf.RoundToInt(10*Mathf.Min(6,closing)),.5f*Mathf.Min(6,closing));
            return true;
        }

        // Over to the loose body of VehicleTumble, whose place is the frame itself.
        void Spill()
        {
            var (at,turn)=Chassis();
            Shape();
            Root.SetPositionAndRotation(at,turn);
            Land();
            Loose=true;
            still=upright=heaving=helped=dug=0;
            Throttle=0;
            adrift=false;
        }

        void Land()
        {
            InAir=false;
            snag=landing=lean=0;
            floating=false;
            speed=0;
            skid=Vector3.zero;
            Frame.Springs.Free=false;
        }
    }
}
